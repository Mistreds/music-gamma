using Gamma.Audio.Analysis;
using Gamma.Audio.Input;
using Gamma.Audio.Synthesis;
using Gamma.Core.Audio;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Core.Training;

namespace Gamma.Tests.Audio;

public sealed class StrumDetectionTests
{
    private static GuitarChord Card(string symbol) => ChordCatalog.All.Single(c => c.Symbol == symbol);

    private static List<DetectedStrum> Detect(float[] audio, int rate = 48000)
    {
        var input = new CaptureBuffer(rate);
        var detector = new StrumDetector();
        var frame = new float[NoteDetector.Block];
        List<DetectedStrum> hits = [];
        for (int i = 0; i + 64 <= audio.Length; i += 64)
        {
            Assert.True(input.Write(audio.AsSpan(i, 64), (i + 64d) / rate));
            while (input.TryRead(frame, out var stamp))
                if (detector.Process(frame, stamp) is { } hit) hits.Add(hit);
        }
        return hits;
    }

    private static float[] Pick(int[] notes, int rate = 48000, double duration = .72,
        double gain = .05, double spread = .012)
    {
        var audio = new float[rate];
        var random = new Random(91);
        for (int i = 0; i < audio.Length; i++)
            audio[i] = (float)(.0005 * (random.NextDouble() - .5) + .0007 * Math.Sin(2 * Math.PI * 50 * i / rate));
        for (int n = 0; n < notes.Length; n++)
        {
            double frequency = NoteSpelling.Frequency(notes[n]) * (1 + .007 * (random.NextDouble() - .5));
            int start = (int)((.06 + n * spread) * rate);
            double phase = random.NextDouble() * 2 * Math.PI;
            for (int i = start; i < Math.Min(audio.Length, start + rate * duration); i++)
            {
                double t = (i - start) / (double)rate;
                double x = 2 * Math.PI * frequency * t + phase;
                double pick = .5 * (random.NextDouble() - .5) * Math.Exp(-t * 270);
                double tone = Math.Sin(x) + .33 * Math.Sin(2 * x) + .18 * Math.Sin(3 * x) + .06 * Math.Sin(5 * x);
                audio[i] += (float)(gain * (pick + tone * Math.Exp(-t * 3) * Math.Min(1, t * 850)));
            }
        }
        return audio;
    }

    [Theory]
    [InlineData("Am", 44100, true)]
    [InlineData("Em", 48000, false)]
    [InlineData("C7", 48000, true)]
    [InlineData("F", 44100, false)]
    [InlineData("D", 48000, false)]
    [InlineData("A5", 48000, true)]
    [InlineData("Bbm7", 48000, false)]
    public void OneEstimatePerStrumWithNoiseDetuningAndOverlappingHarmonics(string symbol, int rate, bool up)
    {
        var chord = Card(symbol);
        var notes = chord.Played.Select(s => s.Midi).ToArray();
        if (up) Array.Reverse(notes);
        var hit = Assert.Single(Detect(Pick(notes, rate), rate));
        Assert.InRange(hit.TimeSeconds, .045, .075);
        Assert.Equal(StrumQuality.Clear, hit.Quality);
        Assert.True(ChordJudge.Compare(chord, hit).Correct,
            $"{symbol} heard {string.Join(',', hit.Notes)} overlaps {string.Join(',', hit.Overlaps)} uncertain {string.Join(',', hit.Uncertain)}");
    }

    [Fact]
    public void WrongFretMissingStringAndExtraBassAreNotMistakenForAm()
    {
        var chord = Card("Am");
        var wrong = Assert.Single(Detect(Pick([45, 52, 57, 59, 64])));
        var muted = Assert.Single(Detect(Pick([45, 52, 57, 64])));
        var extra = Assert.Single(Detect(Pick([40, 45, 52, 57, 60, 64])));
        Assert.Equal(StringStatus.WrongFret, ChordJudge.Compare(chord, wrong).Strings[4].Status);
        Assert.Equal(StringStatus.Missing, ChordJudge.Compare(chord, muted).Strings[4].Status);
        Assert.Equal(StringStatus.Extra, ChordJudge.Compare(chord, extra).Strings[0].Status);
    }

    [Theory]
    [InlineData(45, 52, 57)]
    [InlineData(40, 47, 52)]
    [InlineData(43, 50, 55)]
    public void PowerChordNeedsItsUpperOctaveEvenWhenBassHasOvertones(int bass, int fifth, int octave)
    {
        var hit = Assert.Single(Detect(Pick([bass, fifth])));
        Assert.DoesNotContain(octave, hit.Notes.Concat(hit.Overlaps));
    }

    [Fact]
    public void CorrectedStrokeIsEvaluatedFromScratch()
    {
        var audio = Pick([45, 52, 57, 59, 64]).Concat(Pick([45, 52, 57, 60, 64])).ToArray();
        var hits = Detect(audio);
        Assert.Equal(2, hits.Count);
        Assert.False(ChordJudge.Compare(Card("Am"), hits[0]).Correct);
        Assert.True(ChordJudge.Compare(Card("Am"), hits[1]).Correct);
    }

    [Fact]
    public void SilenceNoiseSingleNoteAndClippingCannotPass()
    {
        Assert.Empty(Detect(new float[48000]));
        var random = new Random(11);
        var noise = Enumerable.Range(0, 48000).Select(_ => (float)(.05 * (random.NextDouble() - .5))).ToArray();
        Assert.DoesNotContain(Detect(noise), h => h.Quality == StrumQuality.Clear);
        var single = Assert.Single(Detect(Pick([40])));
        Assert.Equal([40], single.Notes);
        Assert.Empty(single.Overlaps);
        var clipped = Pick([45, 52, 57, 60, 64], gain: .7);
        Assert.Equal(StrumQuality.Clipped, Assert.Single(Detect(clipped)).Quality);
        var shortHit = Pick([45, 52, 57, 60, 64], duration: .05);
        Assert.Equal(StrumQuality.TooShort, Assert.Single(Detect(shortHit)).Quality);
    }

    [Fact]
    public void RecognizesThePreviewOfEveryCard()
    {
        foreach (var chord in ChordCatalog.All)
        {
            var mixer = new LiveMixer { MusicVolume = .2 };
            for (int i = 0; i < chord.Played.Count; i++)
                mixer.Enqueue(VoiceFactory.Guitar(chord.Played[i].Midi, .05 + i * .02, 1.4, 48000));
            var samples = new float[24000];
            mixer.Render(samples, 1);
            var hit = Assert.Single(Detect(samples));
            Assert.True(hit.Quality == StrumQuality.Clear && ChordJudge.Compare(chord, hit).Correct, chord.Symbol);
        }
    }
}
