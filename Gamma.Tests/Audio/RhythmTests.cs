using Gamma.Audio.Analysis;
using Gamma.Audio.Input;
using Gamma.Audio.Scheduling;
using Gamma.Audio.Synthesis;
using Gamma.Core.Training;

namespace Gamma.Tests.Audio;

public sealed class RhythmTests
{
    [Fact]
    public void FinalBarCountsStrayHitsUntilTheEndOfTheExercise()
    {
        var plan = new RhythmPlan(4, 60, RhythmPattern.Quarters, PickStyle.Pattern, RhythmSound.LowE, true);
        var judge = new RhythmJudge(plan);
        for (int i = 0; i < 16; i++) judge.Add(i);
        judge.Add(15.8);
        judge.Add(16.1);
        while (judge.TryEvaluate(15.9, out _)) Assert.Null(judge.CompletedRound);
        Assert.True(judge.TryEvaluate(16, out _));
        Assert.True(judge.CompletedRound is { OnTime: 16, Total: 16, Extra: 1 });
        Assert.False(judge.TryEvaluate(17, out _));
    }

    [Fact]
    public void ProgramsCoverEveryPatternAndStopBeforeTheFifthDownbeat()
    {
        var covered = new HashSet<RhythmPattern>();
        foreach (var program in TrainingProgram.RhythmPrograms)
        {
            Assert.True(program.IsRhythm && !program.CanChangeRoot);
            int previous = 0;
            List<RhythmRound> history = [];
            foreach (var step in program.Steps)
            {
                Assert.True(step.Bpm > previous);
                previous = step.Bpm;
                var plan = new RhythmPlan(step.Beats, step.Bpm, step.Pattern!.Value, PickStyle.Pattern, RhythmSound.Muted, true);
                covered.Add(plan.Pattern);
                var scheduler = new RhythmScheduler(plan, true, true, 0, null);
                var judge = new RhythmJudge(plan);
                List<RhythmEvent> events = [];
                scheduler.Collect(90, events);
                Assert.Equal(step.Beats * 5, events.Count(e => e.Click));
                Assert.All(events, e => Assert.True(e.Tick < plan.EndTick));
                foreach (var hit in events.Where(e => e.Hit.Length != 0)) judge.Add(hit.Time - scheduler.Origin);
                while (judge.TryEvaluate(90, out var result))
                {
                    Assert.Equal(RhythmGrade.OnTime, result.Grade);
                    if (judge.CompletedRound is { } round) history.Add(round with { ProgramStep = program.StepId(history.Count) });
                }
                Assert.Equal(events.Count(e => e.Hit.Length != 0), judge.Total);
            }
            Assert.Equal(program.Steps.Count, history.Count);
            Assert.All(program.RhythmProgress(history, RhythmMode.Checked), s => Assert.Equal(new StageProgress(true, 3), s));
            Assert.True(MusicianProgress.Calculate([], history).Badges.Single(b => b.Title == "До финала").Earned);
        }
        Assert.True(covered.SetEquals(Enum.GetValues<RhythmPattern>()));
    }

    private static RhythmPlan Plan(RhythmPattern pattern, int beats = 4, int bpm = 120) =>
        new(beats, bpm, pattern, PickStyle.Pattern, RhythmSound.LowE);

    [Theory]
    [InlineData(RhythmPattern.Quarters, "D...D...D...D...")]
    [InlineData(RhythmPattern.Eighths, "D.U.D.U.D.U.D.U.")]
    [InlineData(RhythmPattern.Sixteenths, "DUDUDUDUDUDUDUDU")]
    [InlineData(RhythmPattern.Gallop, "D.DUD.DUD.DUD.DU")]
    [InlineData(RhythmPattern.ReverseGallop, "DUD.DUD.DUD.DUD.")]
    [InlineData(RhythmPattern.Strum, "D...D.U...U.D.U.")]
    public void DurationsAndStrokesFitBar(RhythmPattern pattern, string strokes)
    {
        var plan = Plan(pattern);
        for (int i = 0; i < 32; i++)
        {
            var hit = plan.At(i);
            Assert.Equal(strokes[i % 16], hit.Length == 0 ? '.' : hit.Up ? 'U' : 'D');
            if (hit.Length > 0) Assert.Equal(hit.Length, plan.PreviousLength(i + hit.Length));
        }
    }

    [Fact]
    public void AlternationAndChangesCrossBarLines()
    {
        var plan = new RhythmPlan(3, 80, RhythmPattern.Changes, PickStyle.Alternate, RhythmSound.Riff);
        Assert.True(plan.At(12).Up);
        Assert.Equal(2, plan.At(12).Length);
        Assert.Equal(5, plan.At(8).Fret);
        Assert.Equal(RhythmPattern.Gallop, plan.PatternAt(24));
        Assert.Equal(RhythmPattern.ReverseGallop, plan.PatternAt(36));
        Assert.Equal(RhythmPattern.Quarters, plan.PatternAt(48));
        Assert.Throws<ArgumentOutOfRangeException>(() => Plan(RhythmPattern.Strum, 3));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void CountInClicksAndGallopUseOneClock(int beats)
    {
        var plan = Plan(RhythmPattern.Gallop, beats);
        var scheduler = new RhythmScheduler(plan, true, true, 0, null);
        List<RhythmEvent> batch = [];
        scheduler.Collect(scheduler.Origin + beats * .5 - TabScheduler.LookaheadSeconds, batch);
        Assert.Equal(beats * 2, batch.Count(e => e.Click));
        Assert.Equal(beats * 3, batch.Count(e => e.Hit.Length != 0));
        Assert.Equal([-beats * 4L, 0L], batch.Where(e => e.Accent).Select(e => e.Tick));
        Assert.All(batch.Where(e => e.Tick < 0), e => Assert.Equal(0, e.Hit.Length));
        Assert.Equal(.25, batch[beats + 1].Time - batch[beats].Time, 6);
        Assert.Equal(.125, batch[beats + 2].Time - batch[beats + 1].Time, 6);
        var resumed = new RhythmScheduler(plan, true, true, 10, .25);
        batch.Clear();
        resumed.Collect(10.2, batch);
        Assert.Equal(3, batch[0].Tick);
        Assert.Equal(10 + TabScheduler.LeadInSeconds + .125, batch[0].Time, 6);
    }

    [Fact]
    public void TripletsCrossBarsWithoutLosingAStrokeOrClick()
    {
        foreach (var beats in new[] { 2, 3, 4 })
        foreach (var bpm in new[] { 48, 110, 120, 137, 160 })
        foreach (var (pattern, ticks) in new[] { (RhythmPattern.QuarterTriplets, 4),
            (RhythmPattern.EighthTriplets, 2), (RhythmPattern.SixteenthTriplets, 1) })
        {
            var plan = Plan(pattern, beats, bpm);
            Assert.Equal(6, plan.TicksPerBeat);
            Assert.Equal(3 * ticks, plan.TripletGroupTicks(0));
            double beat = 60d / bpm;
            var scheduler = new RhythmScheduler(plan, true, true, 0, null);
            var events = new List<RhythmEvent>();
            scheduler.Collect(scheduler.Origin + 4 * beats * beat - TabScheduler.LookaheadSeconds - .001, events);
            var clicks = events.Where(e => e.Click).ToArray();
            var strikes = events.Where(e => e.Hit.Length != 0).ToArray();
            Assert.Equal(beats * 5, clicks.Length);
            Assert.Equal(5, clicks.Count(e => e.Accent));
            for (int i = 0; i < clicks.Length; i++)
                Assert.Equal(scheduler.Origin + (i - beats) * beat, clicks[i].Time, 9);
            Assert.Equal(4 * beats * 6 / ticks, strikes.Length);
            var judge = new RhythmJudge(plan);
            for (int i = 0; i < strikes.Length; i++)
            {
                var hit = strikes[i];
                Assert.Equal(scheduler.Origin + i * beat * ticks / 6, hit.Time, 9);
                Assert.Equal(i % 2 == 1, hit.Hit.Up);
                Assert.Equal(ticks, hit.Hit.Length);
                Assert.Equal(ticks, plan.PreviousLength(hit.Tick));
                judge.Add(hit.Time - scheduler.Origin);
            }
            var rounds = new List<RhythmRound>();
            while (judge.TryEvaluate(4 * beats * beat, out _))
                if (judge.CompletedRound != null) rounds.Add(judge.CompletedRound);
            var round = Assert.Single(rounds);
            Assert.Equal(strikes.Length, round.OnTime);
            Assert.Equal(100, judge.Accuracy);
            var resumed = new RhythmScheduler(plan, true, true, 10, beat * ticks / 6);
            events.Clear();
            resumed.Collect(12, events);
            Assert.Equal(2L * ticks, events.First(e => e.Hit.Length > 0).Tick);
        }
    }

    [Fact]
    public void ShuffleAndStraightTripletChangesUseTheSameBeat()
    {
        var shuffle = Plan(RhythmPattern.Shuffle, 3);
        Assert.Equal(new RhythmHit(4, false, 0), shuffle.At(0));
        Assert.Equal(new RhythmHit(2, true, 0), shuffle.At(4));
        Assert.Equal(1d / 3, 4 * shuffle.TickSeconds, 8);
        var mixed = new RhythmPlan(3, 120, RhythmPattern.EighthsAndTriplets, PickStyle.Down, RhythmSound.Riff);
        Assert.Equal(RhythmPattern.Eighths, mixed.PatternAt(0));
        Assert.Equal(RhythmPattern.EighthTriplets, mixed.PatternAt(18));
        Assert.Equal(RhythmPattern.Eighths, mixed.PatternAt(36));
        Assert.Equal(3, mixed.At(15).Length);
        Assert.Equal(2, mixed.At(18).Length);
        Assert.Equal(3, mixed.PreviousLength(18));
        Assert.Equal(2, mixed.PreviousLength(36));
        Assert.Equal(5, mixed.At(34).Fret);
        Assert.All(Enumerable.Range(0, 72), i => Assert.False(mixed.At(i).Up));
        var judge = new RhythmJudge(mixed);
        foreach (var t in new[] { -.5, -1.0 }) judge.Add(t);
        Assert.True(judge.CountInAudible);
    }

    [Fact]
    public void CheckedRhythmSeparatesFourBarScoresAndPenalizesExtraHits()
    {
        var plan = Plan(RhythmPattern.EighthTriplets);
        var judge = new RhythmJudge(plan);
        for (int i = 0; i < 96; i++)
        {
            if (i == 0) continue;
            judge.Add(i / 6d);
            if (i == 1) judge.Add(i / 6d + .02);
        }
        var rounds = new List<RhythmRound>();
        while (judge.TryEvaluate(16, out _))
            if (judge.CompletedRound != null) rounds.Add(judge.CompletedRound);
        Assert.Equal(2, rounds.Count);
        Assert.Equal(47, rounds[0].OnTime);
        Assert.Equal(1, rounds[0].Extra);
        Assert.Equal(95, PracticeRating.For(rounds[0]).Percent);
        Assert.Equal(58, PracticeRating.For(rounds[1]).Xp);
        Assert.Equal(0, PracticeRating.For(rounds[1] with { OnTime = 37 }).Xp);
    }

    [Fact]
    public void JudgeTracksDriftMissingExtraAndBarBoundaryOnce()
    {
        var judge = new RhythmJudge(Plan(RhythmPattern.Gallop));
        foreach (double time in new[] { -1d, .01, .05, .205, .42, .75, .875, 1, 1.25, 1.375, 1.5, 1.75, 1.875, 1.99 })
            judge.Add(time);
        List<RhythmResult> results = [];
        while (judge.TryEvaluate(2.15, out var r)) results.Add(r);
        Assert.Equal(13, results.Count);
        Assert.Equal(RhythmGrade.OnTime, results[0].Grade);
        Assert.Equal(1, results[0].Extras);
        Assert.Equal(RhythmGrade.Early, results[1].Grade);
        Assert.Equal(RhythmGrade.Late, results[2].Grade);
        Assert.Equal(RhythmGrade.Missed, results[3].Grade);
        Assert.Equal(-10, results[12].DeltaMs!.Value, 5);
        Assert.Equal(10, judge.OnTime);
        Assert.Equal(1000d / 14, judge.Accuracy, 6);
    }

    [Fact]
    public void CountInDetectsClickLeakAndIgnoresSilence()
    {
        var detector = new RhythmDetector();
        var judge = new RhythmJudge(Plan(RhythmPattern.Quarters));
        var mixer = new LiveMixer();
        for (int i = 0; i < 4; i++)
            foreach (var click in VoiceFactory.Clicks(["click"], .04 + i * .5, i == 0, 48000))
                mixer.Enqueue(click);
        var samples = mixer.RenderSeconds(2);
        for (int i = 0; i < samples.Length; i += 480)
            if (detector.Process(samples.AsSpan(i, 480), i / 48000d - 2) is double time)
                judge.Add(time);
        Assert.True(judge.CountInAudible);
        Assert.Equal(0, judge.Total);

        var quiet = new float[480];
        for (int i = 0; i < 100; i++) Assert.Null(detector.Process(quiet, i * .01));
    }

    [Fact]
    public void OnlyClicksDuringCheckedExerciseAndNoDriftAfterAnHour()
    {
        var plan = Plan(RhythmPattern.Changes, 3, 137);
        var scheduler = new RhythmScheduler(plan, false, true, 0, null);
        var events = new List<RhythmEvent>();
        for (int i = 0; i <= 3600; i++) scheduler.Collect(i, events);
        Assert.All(events, e =>
        {
            Assert.True(e.Click);
            Assert.Equal(0, e.Hit.Length);
            Assert.Equal(scheduler.Origin + e.Tick * 15d / 137, e.Time, 9);
        });
        Assert.Equal(events.Count, events.Select(e => e.Tick).Distinct().Count());
    }

    [Theory]
    [InlineData(0, .125f)]
    [InlineData(1, .5f)]
    [InlineData(2, -.25f)]
    public void SystemInputStillSelectsStereoChannel(int channel, float expected)
    {
        var buffer = new CaptureBuffer(48000);
        var stereo = new float[960];
        for (int i = 0; i < stereo.Length; i += 2)
        {
            stereo[i] = .5f;
            stereo[i + 1] = -.25f;
        }
        Assert.True(buffer.Write(stereo, .01, channel));
        var mono = new float[480];
        Assert.True(buffer.TryRead(mono, out double time));
        Assert.Equal(0d, time);
        Assert.All(mono, sample => Assert.Equal(expected, sample));
    }

    [Theory]
    [InlineData(44100, 64)]
    [InlineData(48000, 128)]
    [InlineData(88200, 256)]
    [InlineData(96000, 512)]
    [InlineData(192000, 1024)]
    public void NativeBuffersPreservePitchAndTime(int rate, int frames)
    {
        var buffer = new CaptureBuffer(rate);
        var input = new float[frames];
        var output = new float[480];
        var detector = new NoteDetector();
        int blocks = 0;
        List<int?> midi = [];
        for (int start = 0; start < rate; start += frames)
        {
            int length = Math.Min(frames, rate - start);
            for (int i = 0; i < length; i++)
                input[i] = (float)(.25 * Math.Sin((start + i) * 2 * Math.PI * 110 / rate));
            Assert.True(buffer.Write(input.AsSpan(0, length), 12 + (start + length) / (double)rate));
            while (buffer.TryRead(output, out var stamp))
            {
                Assert.Equal(12 + .01 * blocks++, stamp, 6);
                if (detector.Process(output, stamp) is { } hit) midi.Add(hit.Midi);
            }
        }
        Assert.Equal(100, blocks);
        Assert.Equal([45], midi);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(160)]
    public void RepeatedChordsAndMutedStrokes(int bpm)
    {
        var plan = Plan(RhythmPattern.Gallop, 4, bpm);
        var mixer = new LiveMixer();
        var expected = new List<double>();
        var random = new Random(32);
        var muted = new float[(int)Math.Ceiling(48000 * 16 * plan.TickSeconds)];
        var chords = new float[muted.Length];
        for (int i = 0; i < 16; i++)
        {
            var hit = plan.At(i);
            if (hit.Length == 0) continue;
            double start = i * plan.TickSeconds;
            expected.Add(start);
            int offset = (int)Math.Round(start * 48000);
            for (int j = 0; j < 1400; j++)
                muted[offset + j] = (float)((random.NextDouble() - .5) * .3 * Math.Exp(-j / 600d));
            foreach (int note in new[] { 40, 47, 52, 55, 59, 64 })
                mixer.Enqueue(VoiceFactory.Guitar(note, start + (note - 40) * .0008, .26, 48000));
            // Queue only one strum at a time, as during playback. LiveMixer caps simultaneous voices.
            int end = (int)Math.Round((i + hit.Length) * plan.TickSeconds * 48000);
            mixer.Render(chords.AsSpan(offset, end - offset), 1);
        }
        foreach (var signal in new[] { muted, chords })
        {
            var detector = new RhythmDetector();
            List<double> actual = [];
            for (int i = 0; i + 480 <= signal.Length; i += 480)
                if (detector.Process(signal.AsSpan(i, 480), i / 48000d) is double hit) actual.Add(hit);
            Assert.Equal(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
                Assert.InRange(Math.Abs(actual[i] - expected[i]), 0, .020);
        }
    }
}
