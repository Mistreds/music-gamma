using Gamma.Audio.Analysis;
using Gamma.Audio.Synthesis;
using Gamma.Core.Audio;
using Gamma.Core.Primitives;

namespace Gamma.Tests.Audio;

public sealed class RecognitionTests
{
    private static List<DetectedNote> Analyze(float[] signal)
    {
        var detector = new NoteDetector();
        List<DetectedNote> attacks = [];
        for (int i = 0; i + 480 <= signal.Length; i += 480)
            if (detector.Process(signal.AsSpan(i, 480), i / 48000d) is { } hit) attacks.Add(hit);
        return attacks;
    }

    [Fact]
    public void GuitarRangeAndSeparateRepeatedAttacks()
    {
        for (int midi = 40; midi <= 88; midi++)
        {
            var tone = new float[48000];
            for (int i = 0; i < tone.Length; i++)
            {
                if (i is >= 18000 and < 24000) continue;
                double phase = 2 * Math.PI * NoteSpelling.Frequency(midi) * i / 48000;
                tone[i] = (float)(.3 * Math.Sin(phase) + .1 * Math.Sin(phase * 2));
            }
            var hits = Analyze(tone);
            Assert.Equal([midi, midi], hits.Select(h => h.Midi ?? -1));
            Assert.Equal(.5, hits[1].TimeSeconds, 5);
        }
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(160)]
    public void SynthesizedPhrasePreservesAttacksAndOctaves(int bpm)
    {
        int[] phrase = [40, 45, 48, 50, 50, 57, 60, 69, 75, 77, 79, 79, 77, 75, 76, 83, 88, 88, 64, 40];
        var step = 30d / bpm;
        var mixer = new LiveMixer();
        for (int i = 0; i < phrase.Length; i++)
            mixer.Enqueue(VoiceFactory.Guitar(phrase[i], i * step, .6 * step, 48000));
        var samples = new float[(int)Math.Ceiling(48000 * step * phrase.Length)];
        mixer.Render(samples, 1);
        var hits = Analyze(samples);
        Assert.Equal(phrase, hits.Select(h => h.Midi ?? -1));
        for (int i = 0; i < hits.Count; i++)
            Assert.InRange(Math.Abs(hits[i].TimeSeconds - step * i), 0, .02);
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(1.0)]
    public void SilenceAndMetronomeAloneCannotEarnNotes(double clickVolume)
    {
        Assert.Empty(Analyze(new float[24000]));
        string[] sounds = ["click", "wood", "beep", "rim", "cowbell", "tick"];
        for (int mask = 1; mask < 1 << sounds.Length; mask++)
        {
            var ids = sounds.Where((_, i) => (mask & 1 << i) != 0).ToArray();
            var mixer = new LiveMixer { ClickVolume = clickVolume };
            foreach (var click in VoiceFactory.Clicks(ids, 0, true, 48000)
                .Concat(VoiceFactory.Clicks(ids, .25, false, 48000)))
                mixer.Enqueue(click);
            var samples = new float[24000];
            mixer.Render(samples, 1);
            Assert.True(Analyze(samples).All(h => h.Midi == null), string.Join(",", ids));
        }
    }
}
