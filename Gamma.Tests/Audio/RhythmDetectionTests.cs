using Gamma.Audio.Analysis;
using Gamma.Core.Training;

namespace Gamma.Tests.Audio;

public sealed class RhythmDetectionTests
{
    private const int Rate = 48000;

    // Ringing bass strings persist through the softer upstrokes on the top three strings.
    private static float[] Strums(IEnumerable<double> times, double duration, double spread, double gain, bool single)
    {
        double[] notes = [82.407, 123.471, 164.814, 195.998, 246.942, 329.628];
        var random = new Random(74);
        var audio = new float[(int)Math.Ceiling(duration * Rate)];
        for (int i = 0; i < audio.Length; i++)
            audio[i] = (float)(.00035 * (random.NextDouble() - .5) + .0007 * Math.Sin(2 * Math.PI * 50 * i / Rate));
        int stroke = 0;
        foreach (var time in times)
        {
            bool up = stroke++ % 2 == 1;
            for (int s = 0; s < (single ? 1 : up ? 3 : 6); s++)
            {
                double frequency = notes[single ? 0 : up ? 5 - s : s];
                int start = (int)Math.Round((time + s * spread / 5) * Rate);
                double amplitude = gain * (up ? .32 : 1) * (.8 + .4 * random.NextDouble());
                double phase = random.NextDouble() * 2 * Math.PI;
                for (int i = start; i < Math.Min(audio.Length, start + Rate); i++)
                {
                    double t = (i - start) / (double)Rate;
                    double angle = 2 * Math.PI * frequency * t + phase;
                    double body = Math.Sin(angle) + .4 * Math.Sin(2 * angle) + .2 * Math.Sin(3 * angle);
                    double pick = (random.NextDouble() - .5) * .7 * Math.Exp(-t * 270);
                    double decay = Math.Exp(-t * 4) * Math.Min(1, (1 - t) * 50);
                    audio[i] += (float)(amplitude * (pick + body * decay * Math.Min(1, t * 850)));
                }
            }
        }
        return audio;
    }

    private static List<double> Detect(float[] audio)
    {
        var detector = new RhythmDetector();
        List<double> hits = [];
        for (int i = 0; i + 480 <= audio.Length; i += 480)
            if (detector.Process(audio.AsSpan(i, 480), i / (double)Rate) is double time)
                hits.Add(time);
        return hits;
    }

    [Theory]
    [InlineData(80, .048, .04, false)]
    [InlineData(120, .032, .04, false)]
    [InlineData(160, .022, .04, false)]
    [InlineData(160, .022, .009, false)]
    [InlineData(160, 0, .04, true)]
    public void SixteenthsWithSoftUpstrokes(int bpm, double spread, double gain, bool single)
    {
        var plan = new RhythmPlan(4, bpm, RhythmPattern.Sixteenths, PickStyle.Alternate,
            single ? RhythmSound.LowE : RhythmSound.Em);
        double[] expected = Enumerable.Range(0, 32).Select(i => .213 + i * plan.TickSeconds).ToArray();
        var hits = Detect(Strums(expected, expected[^1] + .7, spread, gain, single));
        var judge = new RhythmJudge(plan);
        foreach (var hit in hits) judge.Add(hit - expected[0]);
        while (judge.TryEvaluate(31.5 * plan.TickSeconds + .001, out _)) { }
        Assert.True(hits.Count == 32 && judge.OnTime == 32,
            $"hits {hits.Count}, on time {judge.OnTime}, missed {judge.Missed}, extras {judge.Extra}, early {judge.Early}, late {judge.Late}");
        for (int i = 0; i < expected.Length; i++)
            Assert.InRange(Math.Abs(hits[i] - expected[i]), 0, .015);
    }

    [Theory]
    [InlineData(110)]
    [InlineData(160)]
    public void RepeatedMutedTriplets(int bpm)
    {
        var times = Enumerable.Range(0, 24).Select(i => .213 + i * 10d / bpm).ToArray();
        var audio = new float[(int)((times[^1] + .2) * Rate)];
        var random = new Random(32);
        foreach (double time in times)
        {
            int offset = (int)Math.Round(time * Rate);
            for (int j = 0; j < 1400; j++)
                audio[offset + j] = (float)((random.NextDouble() - .5) * .3 * Math.Exp(-j / 600d));
        }
        var hits = Detect(audio);
        Assert.Equal(times.Length, hits.Count);
        for (int i = 0; i < times.Length; i++) Assert.InRange(Math.Abs(hits[i] - times[i]), 0, .015);
    }

    [Theory]
    [InlineData(120)]
    [InlineData(160)]
    public void SingleStringSixteenthTriplets(int bpm)
    {
        var times = Enumerable.Range(0, 24).Select(i => .213 + i * 10d / bpm).ToArray();
        var hits = Detect(Strums(times, times[^1] + .4, 0, .04, true));
        Assert.Equal(times.Length, hits.Count);
        for (int i = 0; i < times.Length; i++) Assert.InRange(Math.Abs(hits[i] - times[i]), 0, .015);
    }

    [Theory]
    [InlineData(.0003)]
    [InlineData(.002)]
    [InlineData(.006)]
    public void SteadyBackgroundDoesNotBecomeASequence(double noise)
    {
        var random = new Random(100);
        float[] audio = new float[Rate * 3];
        for (int i = 0; i < audio.Length; i++)
            audio[i] = (float)(.009 * Math.Sin(2 * Math.PI * 50 * i / Rate)
                + noise * (random.NextDouble() - .5));
        var hits = Detect(audio);
        Assert.DoesNotContain(hits, t => t > .05);
        double[] starts = [.5, .61, .72, .83, 1.33, 1.93];
        var guitar = Strums(starts, 3, .025, .04, false);
        for (int i = 0; i < audio.Length; i++) audio[i] += guitar[i];
        var attacks = Detect(audio).Where(t => t > .05).ToArray();
        Assert.True(attacks.Length == starts.Length, $"hits {string.Join(" ", attacks)}");
        for (int i = 0; i < attacks.Length; i++)
            Assert.InRange(Math.Abs(attacks[i] - starts[i]), 0, .020);
    }

    [Fact]
    public void SlowStrumCountsOnceAndRingingChordDoesNotRetrigger()
    {
        double[] starts = [.203, 1.33, 2.163];
        var hits = Detect(Strums(starts, 3.2, .070, .05, false));
        Assert.Equal(3, hits.Count);
        for (int i = 0; i < starts.Length; i++)
            Assert.InRange(Math.Abs(hits[i] - starts[i]), 0, .015);
    }
}
