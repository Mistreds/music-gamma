using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public static class PositionBuilder
{
    private static readonly int[] Shift = [0, 3, 5, 7, 10];

    public static int Rotation(string scaleId) => scaleId switch
    {
        "major-pentatonic" or "blues-major" => 1,
        "egyptian" => 2,
        "man-gong" => 3,
        "ritusen" => 4,
        _ => 0
    };

    internal static int PentatonicOffset(string scaleId) => Shift[Rotation(scaleId)];

    public static bool IsSeven(ScaleEntity scale) => scale.Steps.Count == 7 &&
        scale.Steps[0].SemitoneOffset == 0 &&
        scale.Steps.Select(s => NoteSpelling.DegreeIndex(s.DegreeLabel)).SequenceEqual(Enumerable.Range(0, 7));

    internal static List<FretCell> Build(ScaleEntity scale, PitchClass root, string position, TuningEntity tuning,
        IReadOnlyList<PositionBoxCellEntity> box)
    {
        var key = PositionCatalog.BaseId(position);
        int[] open = tuning.Strings.OrderBy(s => s.StringIndex).Select(s => s.Midi).ToArray();
        int anchor = NoteSpelling.Wrap(root.Value - open[5]);
        var degrees = scale.Steps.Select(s => s.SemitoneOffset).ToArray();
        var pitches = Harmony.PitchClassSet(root, degrees);
        bool Included(int note) => pitches.Contains(NoteSpelling.Wrap(note));
        List<FretCell> cells = [];
        if (key.StartsWith("3nps-", StringComparison.Ordinal) && IsSeven(scale))
        {
            var first = key[^1] - '1';
            int fret = NoteSpelling.Wrap(anchor + degrees[first]);
            for (int i = 0; i < 18; i++)
            {
                int index = first + i;
                int midi = open[5] + fret + degrees[index % 7] + 12 * (index / 7) - degrees[first];
                int str = Fretboard.LowStringToTabIndex[i / 3];
                cells.Add(new(str, midi - open[str]));
            }
        }
        else if (key.StartsWith("caged-", StringComparison.Ordinal) && IsSeven(scale))
        {
            var (offset, roots) = key[^1] switch
            {
                'e' => (-1, new[] { 5, 3, 0 }),
                'd' => (1, [3, 1]),
                'c' => (4, [4, 1]),
                'a' => (6, [4, 2]),
                'g' => (8, [5, 2, 0]),
                _ => throw new ArgumentOutOfRangeException(nameof(position))
            };
            var start = anchor + offset;
            if (start < 0) start = 0;
            cells = Caged(open, start, roots, root.Value, Included);
        }
        else if (box.Count > 0)
        {
            var rotation = Rotation(scale.Id);
            var expected = Shift.Select(v => NoteSpelling.Wrap(v - Shift[rotation])).Order().ToArray();
            bool pent = expected.SequenceEqual(degrees);
            bool blues = scale.Id is "blues-major" or "blues-minor" &&
                expected.Append(rotation == 0 ? 6 : 3).Order().SequenceEqual(degrees);
            var first = anchor - Shift[rotation];
            if (pent || blues)
            {
                foreach (var b in box)
                    cells.Add(new(Fretboard.LowStringToTabIndex[b.LowStringIndex], first + b.FretOffset));
                if (blues)
                {
                    int blue = NoteSpelling.Wrap(root.Value + (rotation == 0 ? 6 : 3));
                    int left = cells.Min(c => c.Fret), right = cells.Max(c => c.Fret);
                    for (int str = 0; str < 6; str++)
                    for (int f = left; f <= right; f++)
                        if (NoteSpelling.Wrap(open[str] + f) == blue)
                            cells.Add(new(str, f));
                }
            }
            else
            {
                // Older numbered positions and edited formulas keep the original string anchors.
                foreach (var group in box.GroupBy(b => b.StringIndex))
                {
                    int left = first + group.Min(b => b.FretOffset) - 1;
                    int right = first + group.Max(b => b.FretOffset) + 1;
                    for (int f = left; f <= right; f++)
                        if (Included(open[group.Key] + f))
                            cells.Add(new(group.Key, f));
                }
                if (anchor == 0 && key == "1")
                    cells.RemoveAll(c => c.Fret < 0);
            }

            // Fill internal gaps before applying the player's explicit exclusions.
            if (cells.Count > 0)
            {
                int Midi(FretCell c) => open[c.StringIndex] + c.Fret;
                var played = cells.Select(Midi).ToHashSet();
                int center = cells.Min(c => c.Fret) + cells.Max(c => c.Fret);
                int ceiling = played.Max();
                for (int midi = played.Min(); midi < ceiling; midi++)
                {
                    if (!Included(midi) || played.Contains(midi)) continue;
                    cells.Add(Enumerable.Range(0, 6).Select(s => new FretCell(s, midi - open[s]))
                        .Where(c => cells.Min(x => x.Fret) < 0 || c.Fret >= 0)
                        .MinBy(c => Math.Abs(c.Fret * 2 - center)));
                }
            }
        }
        else if (key.StartsWith("3nps-") || key.StartsWith("caged-"))
        {
            // A draft may have changed arity while the editor is still open.
            for (int str = 0; str < 6; str++)
            for (int f = 0; f <= tuning.FretCount; f++)
                if (Included(open[str] + f)) cells.Add(new(str, f));
            return cells;
        }
        else throw new ArgumentException("Неизвестная позиция.", nameof(position));

        if (cells.Count == 0) return [];
        int min = cells.Min(c => c.Fret);
        int shift = NoteSpelling.Wrap(min) - min + (position == key ? 0 : 12);
        if (cells.Max(c => c.Fret) + shift > tuning.FretCount) return [];
        return cells.Select(c => c with { Fret = c.Fret + shift }).Distinct().ToList();
    }

    // Enumerate the 2/3-note partitions of a continuous scale, anchoring each chord shape.
    private static List<FretCell> Caged(int[] open, int left, int[] roots, int root, Func<int, bool> included)
    {
        var notes = Enumerable.Range(open[5] + left - 3, 50).Where(included).ToArray();
        int best = int.MaxValue;
        List<FretCell> result = [];
        Span<FretCell> path = stackalloc FretCell[18];
        for (int first = 0; first < notes.Length && notes[first] <= open[5] + left + 3; first++)
        for (int mask = 0; mask < 64; mask++)
        {
            int cost = 0, index = 0;
            for (int s = 5; s >= 0; s--)
            {
                int count = 2 + ((mask >> s) & 1);
                int start = notes[first + index] - open[s];
                bool tonic = false;
                for (int j = 0; j < count; j++, index++)
                {
                    int midi = notes[first + index], fret = midi - open[s];
                    if (fret < 0) cost += 10000;
                    tonic |= midi % 12 == root;
                    int distance = fret - left - 2;
                    cost += distance * distance - 5;
                    path[index] = new(s, fret);
                }
                if (roots.Contains(s) && !tonic) cost += 1000;
                cost += 4 * Math.Max(0, path[index - 1].Fret - start - 3);
            }
            if (cost >= best) continue;
            best = cost;
            result = [.. path[..index]];
        }
        return result;
    }
}
