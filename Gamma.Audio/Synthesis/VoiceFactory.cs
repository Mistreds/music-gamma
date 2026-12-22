using Gamma.Core.Primitives;

namespace Gamma.Audio.Synthesis;

public static class VoiceFactory
{
    public static bool IsClickId(string id) =>
        id is "click" or "wood" or "beep" or "rim" or "cowbell" or "tick";

    public static SynthVoice Guitar(int midi, double timeSeconds, double durationSeconds, int sampleRate, double timeOrigin = 0)
    {
        var safeMidi = Math.Clamp(midi, 0, 127);
        var duration = Math.Clamp(durationSeconds, 0.02d, 5d);
        var frequency = NoteSpelling.Frequency(safeMidi);
        return new SynthVoice
        {
            StartSample = ToSample(timeSeconds - timeOrigin, sampleRate),
            LengthSamples = Samples(duration + 0.05d, sampleRate),
            SampleRate = sampleRate,
            DurationSeconds = duration,
            TriHz = frequency,
            SawHz = frequency * WaveMath.Cents(6),
            SineHz = frequency * WaveMath.Cents(-8),
            MixTri = 0.7d,
            MixSaw = 0.18d,
            MixSine = 0.35d,
            Filter = BiquadMode.LowPass,
            FilterHz0 = Math.Min(4200d, frequency * 10d),
            FilterHz1 = frequency * 2.2d,
            FilterQ = 1.1d,
            SweepFilter = true,
        };
    }

    public static IReadOnlyList<SynthVoice> Clicks(
        IReadOnlyList<string> soundIds,
        double timeSeconds,
        bool accent,
        int sampleRate,
        double timeOrigin = 0)
    {
        var voices = new List<SynthVoice>(soundIds.Count);
        foreach (var id in soundIds)
        {
            if (CreateClick(id, timeSeconds - timeOrigin, accent, sampleRate) is { } voice)
                voices.Add(voice);
        }

        return voices;
    }

    private static SynthVoice? CreateClick(string id, double timeSeconds, bool accent, int sampleRate)
    {
        var peak = accent ? 1d : 0.62d;
        var start = ToSample(timeSeconds, sampleRate);
        return id switch
        {
            "click" => Oscillator(start, sampleRate, accent ? 1400 : 980, peak * 0.11d, 0.045d, 0.05d, square: true),
            "beep" => Oscillator(start, sampleRate, accent ? 1660 : 1240, peak * 0.16d, 0.08d, 0.09d, sine: true),
            "tick" => Oscillator(start, sampleRate, accent ? 2100 : 1680, peak * 0.09d, 0.03d, 0.035d, triangle: true),
            "wood" => Wood(start, sampleRate, accent, peak),
            "rim" => Rim(start, sampleRate, peak),
            "cowbell" => Cowbell(start, sampleRate, accent, peak),
            _ => null,
        };
    }

    private static SynthVoice Oscillator(
        long start,
        int sampleRate,
        double hertz,
        double gain,
        double decay,
        double stop,
        bool sine = false,
        bool triangle = false,
        bool square = false) =>
        new()
        {
            StartSample = start,
            LengthSamples = Math.Max(1, Samples(stop, sampleRate)),
            SampleRate = sampleRate,
            IsClick = true,
            DecaySeconds = decay,
            PeakGain = gain,
            DurationSeconds = stop,
            SineHz = sine ? hertz : 0,
            MixSine = sine ? 1 : 0,
            TriHz = triangle ? hertz : 0,
            MixTri = triangle ? 1 : 0,
            SquareHz = square ? hertz : 0,
            MixSquare = square ? 1 : 0,
        };

    private static SynthVoice Wood(long start, int sampleRate, bool accent, double peak) =>
        new()
        {
            StartSample = start,
            LengthSamples = Math.Max(1, Samples(0.08d, sampleRate)),
            SampleRate = sampleRate,
            IsClick = true,
            DecaySeconds = 0.07d,
            PeakGain = peak * 0.28d,
            DurationSeconds = 0.08d,
            TriHz = accent ? 420d : 310d,
            MixTri = 1,
            Filter = BiquadMode.BandPass,
            FilterHz0 = accent ? 900d : 700d,
            FilterQ = 4,
        };

    private static SynthVoice Rim(long start, int sampleRate, double peak) =>
        new()
        {
            StartSample = start,
            LengthSamples = Math.Max(1, Samples(0.04d, sampleRate)),
            SampleRate = sampleRate,
            IsClick = true,
            DecaySeconds = 0.04d,
            PeakGain = peak * 0.22d,
            DurationSeconds = 0.04d,
            Noise = true,
            Filter = BiquadMode.HighPass,
            FilterHz0 = 1800,
            FilterQ = 0.707d,
        };

    private static SynthVoice Cowbell(long start, int sampleRate, bool accent, double peak) =>
        new()
        {
            StartSample = start,
            LengthSamples = Math.Max(1, Samples(0.13d, sampleRate)),
            SampleRate = sampleRate,
            IsClick = true,
            DecaySeconds = 0.12d,
            PeakGain = peak * 0.07d,
            DurationSeconds = 0.13d,
            SquareHz = accent ? 540d : 470d,
            Square2Hz = accent ? 800d : 705d,
            MixSquare = 1,
            MixSquare2 = 1,
        };

    private static long ToSample(double timeSeconds, int sampleRate) =>
        Math.Max(0, (long)Math.Round(timeSeconds * sampleRate));

    private static int Samples(double seconds, int sampleRate) =>
        Math.Max(1, (int)Math.Ceiling(seconds * sampleRate));
}
