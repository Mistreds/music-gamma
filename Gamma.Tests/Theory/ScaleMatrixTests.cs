using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Tests.Theory;

public sealed class ScaleMatrixTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    private static readonly Dictionary<string, string> Formulas = new()
    {
        ["minor-pentatonic"] = "1 b3 4 5 b7",
        ["major-pentatonic"] = "1 2 3 5 6",
        ["egyptian"] = "1 2 4 5 b7",
        ["man-gong"] = "1 b3 4 b6 b7",
        ["ritusen"] = "1 2 4 5 6",
        ["blues-minor"] = "1 b3 4 b5 5 b7",
        ["blues-major"] = "1 2 b3 3 5 6",
        ["ionian"] = "1 2 3 4 5 6 7",
        ["dorian"] = "1 2 b3 4 5 6 b7",
        ["phrygian"] = "1 b2 b3 4 5 b6 b7",
        ["lydian"] = "1 2 3 #4 5 6 7",
        ["mixolydian"] = "1 2 3 4 5 6 b7",
        ["aeolian"] = "1 2 b3 4 5 b6 b7",
        ["locrian"] = "1 b2 b3 4 b5 b6 b7",
        ["natural-minor"] = "1 2 b3 4 5 b6 b7",
        ["harmonic-minor"] = "1 2 b3 4 5 b6 7",
        ["melodic-minor"] = "1 2 b3 4 5 6 7",
        ["whole-tone"] = "1 2 3 #4 #5 b7",
        ["diminished-wh"] = "1 2 b3 4 b5 b6 6 7",
        ["diminished-hw"] = "1 b2 b3 3 #4 5 6 b7",
    };

    [Fact]
    public async Task FormerGapsAndEveryOtherNumberedPositionAreComplete()
    {
        var repo = database.Session.Repository;
        var tuning = await repo.GetDefaultTuningAsync();
        var calculator = database.Session.Calculator;
        foreach (var scale in await repo.GetScalesAsync())
        foreach (var key in new[] { "1", "2", "3", "4", "5" })
        {
            var box = await calculator.LoadShapeAsync(scale.Id, key);
            foreach (var root in RootCatalog.All)
            {
                var cells = TheoryCalculator.CalculateCells(scale, root.PitchClass, key, tuning, box, []);
                var run = TheoryCalculator.BuildRun(scale, root.PitchClass, root.UseFlats, RunDirection.Up, cells, tuning);
                var actual = run.Select(n => n.Midi).ToArray();
                var expected = Enumerable.Range(actual.First(), actual.Last() - actual.First() + 1)
                    .Where(m => scale.Steps.Any(s => (m - root.PitchClass.Value) % 12 == s.SemitoneOffset));
                Assert.Equal(expected, actual);
                if (root.Id == "E" && scale.Id == "ionian" && key == "1")
                {
                    Assert.Contains(new FretCell(4, 4), cells);
                    Assert.Contains(new FretCell(3, 4), cells);
                }
            }
        }
    }

    [Fact]
    public async Task NamesRespectDegreeAndWrittenOctave()
    {
        Assert.Equal("B#3", NoteSpelling.WithOctave(NoteSpelling.Spell(1, false, 11, "7"), 60));
        Assert.Equal("Cb4", NoteSpelling.WithOctave(NoteSpelling.Spell(6, true, 5, "4"), 59));
        Assert.Equal("F##", NoteSpelling.Spell(1, false, 6, "#4"));
        var repo = database.Session.Repository;
        Assert.Equal("ув2", Harmony.Intervals(await repo.GetScaleAsync("harmonic-minor"),
            new Dictionary<int, string>())[5]);
        Assert.Equal("1  3  #5  b7", Harmony.Skeleton(await repo.GetScaleAsync("whole-tone")));
    }

    [Fact]
    public async Task AllCatalogDegreesAndPositions()
    {
        int upper = 0, pairs = 0, spellings = 0, forms = 0, gaps = 0, incomplete = 0, simplified = 0;
        var repo = database.Session.Repository;
        var calculator = database.Session.Calculator;
        var tuning = await repo.GetDefaultTuningAsync();
        int[] open = [64, 59, 55, 50, 45, 40];
        int[] natural = [0, 2, 4, 5, 7, 9, 11];
        const string letters = "CDEFGAB";
        foreach (var scale in await repo.GetScalesAsync())
        {
            var labels = Formulas[scale.Id].Split(' ');
            Assert.Equal(labels, scale.Steps.Select(s => s.DegreeLabel));
            var offsets = labels.Select(label => natural[label[^1] - '1'] +
                (label[0] == 'b' ? -1 : label[0] == '#' ? 1 : 0)).ToArray();
            Assert.Equal(offsets, scale.Steps.Select(s => s.SemitoneOffset));
            var keys = (scale.Steps.Count == 7
                ? PositionCatalog.All.Where(p => p.Id.StartsWith("caged-") || p.Id.StartsWith("3nps-"))
                : PositionCatalog.All.Where(p => p.BoxIndex != null))
                .Where(p => p.Id == PositionCatalog.BaseId(p.Id)).Select(p => p.Id).ToArray();
            var boxes = new Dictionary<string, IReadOnlyList<PositionBoxCellEntity>>();
            foreach (var key in keys)
                boxes[key] = await calculator.LoadShapeAsync(scale.Id, key);
            foreach (var root in await repo.GetRootsAsync())
            {
                var pc = root.PitchClass.Value;
                foreach (var step in scale.Steps)
                {
                    var pitch = (pc + step.SemitoneOffset) % 12;
                    var letter = letters[(letters.IndexOf(root.Id[0]) + step.DegreeLabel[^1] - '1') % 7];
                    if (NoteSpelling.Name(pitch, root.UseFlats)[0] != letter)
                        simplified++;
                    var name = Harmony.NoteAt(root.PitchClass, root.UseFlats, scale, pitch);
                    Assert.Equal(letter, name[0]);
                    Assert.Equal(pitch, (natural[letters.IndexOf(letter)] + 12 +
                        name.Count(c => c == '#') - name.Count(c => c == 'b')) % 12);
                    spellings++;
                }

                var neck = TheoryCalculator.CalculateCells(scale, root.PitchClass, "neck", tuning, [], []);
                Assert.Equal(Enumerable.Range(0, 6).Sum(s => Enumerable.Range(0, 25)
                    .Count(f => offsets.Contains((open[s] + f - pc) % 12))), neck.Count);
                var covered = new HashSet<(int, int)>();
                var caged = new HashSet<(int, int)>();
                foreach (var key in keys)
                {
                    var cells = TheoryCalculator.CalculateCells(scale, root.PitchClass, key, tuning, boxes[key], []);
                    Assert.NotEmpty(cells);
                    foreach (var c in cells)
                    {
                        Assert.InRange(c.Fret, 0, 24);
                        Assert.Contains(c, neck);
                        covered.Add((c.StringIndex, c.Fret % 12));
                        if (key.StartsWith("caged-")) caged.Add((c.StringIndex, c.Fret % 12));
                    }
                    var second = TheoryCalculator.CalculateCells(scale, root.PitchClass, key + "@12", tuning, boxes[key], []);
                    if (second.Count > 0) Assert.Equal(cells.Select(c => c with { Fret = c.Fret + 12 }), second);
                    if (key.StartsWith("3nps-"))
                    {
                        Assert.Equal(18, cells.Count);
                        Assert.All(cells.GroupBy(c => c.StringIndex), g => Assert.Equal(3, g.Count()));
                        if (second.Count > 0) upper++;
                        if (cells.Count(c => (open[c.StringIndex] + c.Fret) % 12 == pc) == 3) pairs++;
                    }
                    if (key.StartsWith("caged-"))
                    {
                        Assert.All(cells.GroupBy(c => c.StringIndex), g => Assert.InRange(g.Count(), 2, 3));
                        int[] anchors = key[^1] switch
                        {
                            'c' => [4, 1], 'a' => [4, 2], 'g' => [5, 2, 0], 'e' => [5, 3, 0], _ => [3, 1]
                        };
                        foreach (var s in anchors)
                            Assert.True(cells.Any(c => c.StringIndex == s && (open[s] + c.Fret) % 12 == pc),
                                $"{root.Id} {scale.Id} {key} {s}");
                    }
                    if (scale.Steps.Count == 5) Assert.Equal(12, cells.Count);
                    var notes = cells.Select(c => open[c.StringIndex] + c.Fret).Distinct().Order().ToArray();
                    var expected = Enumerable.Range(notes.First(), notes.Last() - notes.First() + 1)
                        .Where(midi => offsets.Contains((midi - pc) % 12)).ToArray();
                    Assert.Empty(notes.Except(expected));
                    var missing = expected.Except(notes).Count();
                    var run = TheoryCalculator.BuildRun(scale, root.PitchClass, root.UseFlats, RunDirection.Up, cells, tuning);
                    Assert.Equal(expected, run.Select(n => n.Midi));
                    if (key.StartsWith("3nps-"))
                    {
                        foreach (var route in new[] { run.ToArray(), run.Reverse().ToArray() })
                        {
                            var hints = FingeringPlanner.Plan(route.Select(n => (n.StringIndex, n.Fret, (int?)null)).ToArray());
                            for (int i = 1; i < route.Length; i++)
                            {
                                if (route[i].StringIndex != route[i - 1].StringIndex ||
                                    route[i].Fret == 0 || route[i - 1].Fret == 0) continue;
                                Assert.True((route[i].Fret - route[i - 1].Fret) * (hints[i].Finger - hints[i - 1].Finger) > 0,
                                    $"{scale.Id} {root.Id} {key} {route[i - 1].Fret}–{route[i].Fret}");
                            }
                        }
                    }
                    gaps += missing;
                    if (missing > 0) incomplete++;
                    forms++;
                }
                if (scale.Steps.Count == 7) Assert.True(caged.Count == 42, $"{scale.Id} {root.Id}: {caged.Count}");
                Assert.True(covered.Count == 6 * offsets.Length, $"{scale.Id} {root.Id}: {covered.Count}");
            }
        }
        Assert.Equal(637, upper);
        Assert.Equal(560, pairs);
        Assert.Equal((1806, 258, 2380, 0, 0), (spellings, simplified, forms, incomplete, gaps));
    }
}
