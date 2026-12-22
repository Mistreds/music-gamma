using Gamma.Audio.Analysis;
using Gamma.Audio.Input;
using Gamma.Audio.Scheduling;
using Gamma.Audio.Synthesis;
using Gamma.Core.Training;

namespace Gamma.Tests.Audio;

public sealed class RhythmTests
{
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
