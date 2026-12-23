using System.Text.Json;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Core.Training;
using Gamma.Data;

namespace Gamma.Tests.Theory;

public sealed class TrainingProgramTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public void RhythmProgressIsSeparateByModeAndIncludesOlderFreePractice()
    {
        var program = TrainingProgram.RhythmPrograms[0];
        var old = JsonSerializer.Deserialize<RhythmRound>("""{"Pattern":0,"Beats":4,"Bpm":60,"OnTime":13,"Total":16,"Extra":0}""")!;
        Assert.Equal(RhythmMode.Checked, old.Mode);
        Assert.False(program.Passed(0, old));
        var success = old with { ProgramStep = program.StepId(0) };
        Assert.True(program.Passed(0, success));
        Assert.False(program.Passed(0, success with { Extra = 1 }));
        Assert.False(program.Passed(0, success with { Beats = 3 }));
        Assert.False(program.Passed(0, success with { Pattern = RhythmPattern.Strum }));
        Assert.False(program.Passed(0, success with { Bpm = 90 }));
        var example = success with { Mode = RhythmMode.Example, Total = 0, OnTime = 0 };
        Assert.False(program.RhythmProgress([example], RhythmMode.Checked)[0].Done);
        Assert.False(program.RhythmProgress([example], RhythmMode.Metronome)[0].Done);
        Assert.Equal(new StageProgress(true, 0), program.RhythmProgress([example], RhythmMode.Example)[0]);
        Assert.Equal(0, MusicianProgress.Calculate([], [example]).Checked);
        Assert.Equal(0, PracticeRating.For(example).Xp);
        var stats = SkillProgress.CalculateRhythm([example, success with { OnTime = 16 }, old with { Bpm = 90, Extra = 2 }, old]);
        Assert.Equal(new SkillProgress(4, 3, 3, 60, null, 84, 100, 19), stats);
        Assert.Null(SkillProgress.CalculateRhythm([]).Latest);
    }

    [Fact]
    public async Task EveryStageHasAPlayableRouteAndTempoIncreases()
    {
        var session = database.Session;
        var tuning = await session.Repository.GetDefaultTuningAsync();
        var roots = await session.Repository.GetRootsAsync();
        var programs = TrainingProgram.All;
        Assert.Equal(5, programs.Select(p => p.Id).Distinct().Count());
        var drills = new HashSet<string>();
        foreach (var program in programs)
        {
            Assert.Equal(9, program.Steps.Count);
            int previous = 48;
            foreach (var step in program.Steps)
            {
                Assert.InRange(step.Bpm, previous, 160);
                previous = step.Bpm;
                if (step.Drill is { } d)
                {
                    drills.Add(d.Id);
                    var drill = TechniqueDrill.All.Single(x => x.Id == d.Id);
                    Assert.True(drill.Build(tuning, d.StartFret).Count >= 4);
                }
                else
                {
                    var root = roots.Single(x => x.Id == step.Root);
                    var notes = await session.Calculator.BuildRunAsync(step.Scale, root.PitchClass, root.UseFlats,
                        step.Position, step.Direction, step.Root);
                    Assert.True(notes.Count >= 4, step.Scale + " / " + step.Position);
                    Assert.All(notes, n => Assert.InRange(n.Fret, 0, tuning.FretCount));
                }
            }
            Assert.True(previous > program.Steps[0].Bpm);
        }
        Assert.Equal(TechniqueDrill.All.Count, drills.Count);
    }

    private static PracticeEntry Entry(int hits, PracticeMode mode = PracticeMode.Timed, int index = 0)
    {
        var program = TrainingProgram.All[0];
        var step = program.Steps[index];
        var key = new ExerciseKey(step.Scale, step.Root, step.Position, step.Direction.ToString(), 0, 0, 20, "v1", false, step.Drill);
        var notes = Enumerable.Range(0, 20).Select(i => new StepResult(i, 60, i < hits ? 60 : 59, 0, true)).ToArray();
        return new(DateTimeOffset.UtcNow, key, "Тест", new(mode, step.Bpm, 12, true,
            mode == PracticeMode.Independent ? [] : notes), 0, new(program.Id, index));
    }

    [Theory]
    [InlineData(15, PracticeMode.Timed, 0, 0)]
    [InlineData(16, PracticeMode.Timed, 1, 10)]
    [InlineData(19, PracticeMode.Timed, 2, 25)]
    [InlineData(20, PracticeMode.Timed, 3, 35)]
    [InlineData(20, PracticeMode.Study, 2, 35)]
    [InlineData(20, PracticeMode.Independent, 0, 0)]
    public void RatingsRespectModeAndThresholds(int hits, PracticeMode mode, int stars, int xp)
    {
        var result = PracticeRating.For(Entry(hits, mode));
        Assert.Equal(stars, result.Stars);
        Assert.Equal(xp, result.Xp);
    }

    [Fact]
    public void TempoAndAccuracyBothIncreaseExperienceButDoNotBypassThePassMark()
    {
        static PracticeRating Grade(int hits, int bpm)
        {
            var entry = Entry(hits);
            return PracticeRating.For(entry with { Result = entry.Result with { Bpm = bpm } });
        }

        Assert.Equal(0, Grade(15, 160).Xp);
        Assert.Equal(35, Grade(20, 48).Xp);
        Assert.Equal(45, Grade(20, 80).Xp);
        Assert.Equal(58, Grade(20, 120).Xp);
        Assert.Equal(70, Grade(20, 160).Xp);
        for (int bpm = 48; bpm <= 160; bpm++)
        for (int hits = 16; hits <= 20; hits++)
        {
            var grade = Grade(hits, bpm);
            Assert.True(grade.Xp > Grade(hits - 1, bpm).Xp);
            Assert.True(grade.Xp >= Grade(hits, bpm - 1).Xp);
            Assert.Equal(grade.Xp, PracticeRating.For(new RhythmRound(RhythmPattern.EighthTriplets, 4, bpm, hits, 20, 0)).Xp);
        }
    }

    [Fact]
    public void StudyUsesActualNotesPerSecondAndCapsItsBonus()
    {
        var entry = Entry(20, PracticeMode.Study);
        PracticeRating Grade(double seconds, int slider) => PracticeRating.For(entry with
        {
            Result = entry.Result with { Seconds = seconds, Bpm = slider }
        });
        Assert.Equal(Grade(12, 48), Grade(12, 160));
        Assert.True(Grade(6, 48).Xp > Grade(12, 160).Xp);
        Assert.Equal(0, Grade(0, 160).TempoXp);
        Assert.Equal(45, Grade(.01, 48).Xp);
        Assert.Equal(30, Grade(12, 48).AccuracyXp);
    }

    [Fact]
    public void TimingCorrectionsUnknownAndExtraNotesReduceScore()
    {
        var entry = Entry(20);
        var steps = entry.Result.Steps;
        steps[0] = steps[0] with { Unrated = true };
        steps[1] = steps[1] with { OnBeat = false };
        steps[2] = steps[2] with { Extras = 2 };
        steps[3] = steps[3] with { Corrections = 1 };
        Assert.Equal(new PracticeRating(77, 0), PracticeRating.For(entry));
        var stats = SkillProgress.Calculate([entry]);
        Assert.Equal(90, stats.Pitch);
        Assert.Equal(90, stats.Rhythm);
        Assert.Equal(0, stats.BestBpm);
    }

    [Fact]
    public void FragmentsIncompleteAndShortcutsDoNotEarnStars()
    {
        var e = Entry(20);
        PracticeEntry[] shortcuts =
        [
            e with { Exercise = e.Exercise with { Fragment = true } },
            e with { Exercise = e.Exercise with { Range = 1 } },
            e with { Result = e.Result with { Complete = false } },
            e with { Exercise = e.Exercise with { Length = 2 }, Result = e.Result with { Steps = e.Result.Steps[..2] } },
            e with { Result = e.Result with { Steps = e.Result.Steps[..18] } }
        ];
        Assert.All(shortcuts, s => Assert.Equal(0, PracticeRating.For(s).Xp));
        var profile = MusicianProgress.Calculate(shortcuts);
        Assert.Equal(0, profile.Xp);
        Assert.Equal(0, profile.Checked);
        Assert.Equal(0, SkillProgress.Calculate(shortcuts).BestBpm);
        Assert.DoesNotContain(profile.Badges, b => b.Earned);
    }

    [Fact]
    public void ProgressIsSpecificToModeProgramAndStage()
    {
        var program = TrainingProgram.All[0];
        var ok = Entry(20);
        PracticeEntry[] history =
        [
            ok, ok, Entry(15, index: 1), Entry(16, index: 2), Entry(20, PracticeMode.Study, 3),
            Entry(20, PracticeMode.Independent, 4), ok with { ProgramStep = new(program.Id, 5) },
            Entry(20, index: 6) with { ProgramStep = null },
            Entry(20, index: 7) with { ProgramStep = new("other", 7) },
            Entry(20, index: 8) with { Result = ok.Result with { Bpm = 48 } }
        ];
        var timed = program.Progress(history.Append(Entry(16)), PracticeMode.Timed);
        Assert.Equal([true, false, true, false, false, false, false, false, false], timed.Select(s => s.Done));
        Assert.Equal(3, timed[0].BestStars);
        Assert.Equal(1, timed[2].BestStars);
        Assert.Equal(new StageProgress(true, 2), program.Progress(history, PracticeMode.Study)[3]);
        Assert.Equal(new StageProgress(true, 0), program.Progress(history, PracticeMode.Independent)[4]);
    }

    [Fact]
    public void AwardsAndTrendUseWholeCheckedRoundsAndComparableAttempts()
    {
        var full = Enumerable.Range(0, 9).Select(i => Entry(20, index: i)).ToArray();
        var profile = MusicianProgress.Calculate(full);
        Assert.Equal(1, profile.Level);
        Assert.Equal(338, profile.Xp);
        Assert.Contains(profile.Badges, b => b.Title == "До финала" && b.Earned);
        Assert.DoesNotContain(profile.Badges, b => b.Title == "Весь гриф" && b.Earned);
        var now = DateTimeOffset.UtcNow;
        var trend = SkillProgress.Calculate([Entry(14) with { Date = now.AddMinutes(-3) },
            Entry(11, index: 2) with { Date = now.AddMinutes(-2) }, Entry(20, PracticeMode.Study) with { Date = now.AddMinutes(-1) },
            Entry(18) with { Date = now }]);
        Assert.Equal(20, trend.Change);
        Assert.Equal(90, trend.Latest);
    }

    [Fact]
    public async Task ModesAndPentatonicsPlayInEveryCatalogKey()
    {
        var session = database.Session;
        var roots = await session.Repository.GetRootsAsync();
        var scales = (await session.Repository.GetScalesAsync()).ToDictionary(s => s.Id);
        var tuning = await session.Repository.GetDefaultTuningAsync();
        Assert.Equal(12, roots.Select(r => r.PitchClass).Distinct().Count());
        Assert.Equal(scales.Values.Where(s => s.CategoryId == "pentatonic").Select(s => s.Id).Order(),
            TrainingProgram.Pentatonics.Order());
        var modes = TrainingProgram.All.Single(p => p.Id == "modes");
        var boxes = TrainingProgram.All.Single(p => p.Id == "boxes");
        foreach (var root in roots)
        {
            var modal = modes.InKey(root.Id);
            Assert.Equal(7, modal.Steps.Select(s => s.Scale).Distinct().Count());
            Assert.All(modal.Steps, step => Assert.Equal(root.Id, step.Root));
            await CheckNotes(modal);
            foreach (var scale in TrainingProgram.Pentatonics)
            {
                var variant = boxes.InKey(root.Id, scale);
                var positions = variant.Steps.Skip(2).Take(5).ToArray();
                Assert.Equal(["1", "2", "3", "4", "5"], positions.Select(s => s.Position));
                Assert.All(positions, s => Assert.True(s.Scale == scale && s.Root == root.Id));
                Assert.Equal(Pitches(positions[0]), Pitches(variant.Steps[7]));
                Assert.Equal(NoteSpelling.Wrap(root.PitchClass.Value - 2),
                    roots.Single(r => r.Id == variant.Steps[^1].Root).PitchClass.Value);
                await CheckNotes(variant);
            }
        }

        int[] Pitches(TrainingStep s)
        {
            var root = roots.Single(r => r.Id == s.Root);
            return scales[s.Scale].Steps.Select(step => NoteSpelling.Wrap(root.PitchClass.Value + step.SemitoneOffset))
                .Order().ToArray();
        }

        async Task CheckNotes(TrainingProgram program)
        {
            foreach (var step in program.Steps)
            {
                if (step.Drill is { } d)
                {
                    Assert.NotEmpty(TechniqueDrill.All.Single(t => t.Id == d.Id).Build(tuning, d.StartFret));
                    continue;
                }
                var key = roots.Single(r => r.Id == step.Root);
                var notes = await session.Calculator.BuildRunAsync(step.Scale, key.PitchClass, key.UseFlats,
                    step.Position, step.Direction, step.Root);
                Assert.Equal(Pitches(step), notes.Select(n => n.PitchClass.Value).Distinct().Order());
                Assert.All(notes, note =>
                {
                    Assert.InRange(note.Fret, 0, tuning.FretCount);
                    Assert.Equal(tuning.Strings.Single(s => s.StringIndex == note.StringIndex).Midi + note.Fret, note.Midi);
                    Assert.Equal(scales[step.Scale].Steps.Single(s =>
                        s.SemitoneOffset == NoteSpelling.Wrap(note.Midi - key.PitchClass.Value)).DegreeLabel, note.Degree);
                });
            }
        }
    }

    [Fact]
    public void KeyAndScaleSeparateProgressEvenForIdenticalDrillsAndFinales()
    {
        var a = TrainingProgram.All[0];
        var db = a.InKey("Db", "major-pentatonic");
        var cs = db.InKey("C#");
        Assert.Equal("major-pentatonic", cs.Steps[2].Scale);
        var oldId = JsonSerializer.Deserialize<ProgramStepId>("""{"ProgramId":"foundation","Index":0}""");
        Assert.Equal(a.StepId(0), oldId);
        var earlier = Entry(20) with { ProgramStep = oldId };
        Assert.True(a.Passed(0, earlier));
        Assert.False(db.Passed(0, earlier));

        PracticeEntry Play(TrainingProgram p, int i)
        {
            var entry = Entry(20, index: i);
            var s = p.Steps[i];
            return entry with { ProgramStep = p.StepId(i), Exercise = entry.Exercise with { Root = s.Root, Scale = s.Scale } };
        }
        var history = Enumerable.Range(0, 8).Select(i => Play(db, i)).ToList();
        history.Add(Play(cs, 8));
        history.Add(Play(db.InKey("Db", "egyptian"), 8));
        Assert.Equal(8, db.Progress(history, PracticeMode.Timed).Count(r => r.Done));
        Assert.DoesNotContain(MusicianProgress.Calculate(history).Badges, b => b.Title == "До финала" && b.Earned);
        history.Add(Play(db, 8));
        Assert.Contains(MusicianProgress.Calculate(history).Badges, b => b.Title == "До финала" && b.Earned);
        var boxes = TrainingProgram.All.Single(p => p.Id == "boxes");
        Assert.Equal(("C", "G"), (boxes.Steps[7].Root, boxes.Steps[8].Root));
        var other = boxes.InKey("Bb", "ritusen");
        var restored = TrainingProgram.Restore(other.StepId(8))!;
        Assert.Equal("Bb", restored.Root);
        Assert.Equal(other.Steps.ToArray(), restored.Steps.ToArray());
    }

    [Fact]
    public void ScaleMilestonesNeedDistinctModesAndAllFiveBoxesInOneKey()
    {
        var full = Entry(20, index: 2);
        PracticeEntry Scale(string id, string root, string position) => full with
        {
            ProgramStep = null,
            Exercise = full.Exercise with { Scale = id, Root = root, Position = position }
        };
        var history = Enumerable.Range(1, 4).Select(n => Scale("minor-pentatonic", "A", n.ToString())).ToList();
        history.Add(Scale("minor-pentatonic", "G", "5"));
        history.Add(Scale("major-pentatonic", "A", "5"));
        history.AddRange(TrainingProgram.All.Single(p => p.Id == "modes").Steps
            .Where(s => s.Scale != "locrian").Select(s => Scale(s.Scale, s.Root, s.Position)));
        var partial = MusicianProgress.Calculate(history);
        Assert.Equal(4, partial.Badges.Single(b => b.Title == "Весь гриф").Value);
        Assert.Equal(6, partial.Badges.Single(b => b.Title == "Семь красок").Value);

        history.Add(Scale("minor-pentatonic", "A", "5"));
        history.Add(Scale("locrian", "A", "caged-e"));
        var complete = MusicianProgress.Calculate(history);
        Assert.Contains(complete.Badges, b => b.Title == "Весь гриф" && b.Earned);
        Assert.Contains(complete.Badges, b => b.Title == "Семь красок" && b.Earned);
        Assert.DoesNotContain(complete.Badges, b => b.Title == "До финала" && b.Earned);
    }

    [Fact]
    public void OlderHistoryEarnsCreditForSkillsWithoutCompletingProgramStages()
    {
        var e = Entry(20);
        string payload = JsonSerializer.Serialize(new { e.Date, e.Exercise, e.Title, e.Result, e.ToleranceMs });
        var restored = JsonSerializer.Deserialize<PracticeEntry>(payload)!;
        Assert.Null(restored.ProgramStep);
        Assert.Equal(3, SkillProgress.Calculate([restored]).BestStars);
        Assert.Equal(35, MusicianProgress.Calculate([restored]).Xp);
        Assert.DoesNotContain(TrainingProgram.All[0].Progress([restored], PracticeMode.Timed), s => s.Done);
    }

    [Fact]
    public async Task ProgramMetadataSurvivesStorageAlongsideFreePractice()
    {
        await using var memory = await TheorySession.OpenMemoryAsync();
        var entry = Entry(19);
        await memory.Practice.AppendAsync(entry);
        await memory.Practice.AppendAsync(Entry(20) with { ProgramStep = null });
        var history = await memory.Practice.ReadAsync();
        Assert.Null(history[0].ProgramStep);
        Assert.Equal(entry.ProgramStep, history[1].ProgramStep);
        Assert.True(TrainingProgram.All[0].Progress(history, PracticeMode.Timed)[0].Done);
        Assert.Equal(60, MusicianProgress.Calculate(history).Xp);
    }
}
