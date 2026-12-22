using Gamma.Core.Audio;

namespace Gamma.Audio.Analysis;

/// <summary>One monophonic stream. Analysis runs off the device thread in blocks of 10 ms.</summary>
public sealed class NoteDetector
{
    public const int Block = 480;
    private const int Rate = 12000;
    private const int MinLag = 9;
    private const int MaxLag = 155;
    private readonly double[] signal = new double[480];
    private readonly double[] difference = new double[MaxLag + 2];
    private int age, quiet, stable;
    private int? candidate, previous;
    private bool pending;
    private double onset;
    private double lastOnset = double.NegativeInfinity;
    public double Level { get; private set; }

    public DetectedNote? Process(ReadOnlySpan<float> samples, double time)
    {
        if (samples.Length != Block) throw new ArgumentException("Expected 10 ms at 48 kHz.", nameof(samples));
        Array.Copy(signal, Block / 4, signal, 0, signal.Length - Block / 4);
        double energy = 0;
        for (int i = 0; i < Block; i += 4)
        {
            double sample = (samples[i] + samples[i + 1] + samples[i + 2] + samples[i + 3]) * .25;
            signal[signal.Length - (Block - i) / 4] = sample;
            energy += sample * sample;
        }
        var prior = Level;
        Level = Math.Sqrt(energy / (Block / 4));
        // Use a lower release threshold so short, decaying plucks can stabilize.
        if (Level < (age > 0 ? .0015 : .005))
        {
            if (++quiet >= 2)
            {
                previous = candidate = null;
                pending = false;
                age = stable = 0;
            }
            return null;
        }
        if (age == 0 || (time - lastOnset > .085 && Level > Math.Max(.012, prior * 2.4)))
        {
            onset = lastOnset = time;
            pending = true;
            stable = age = 0;
            candidate = null;
        }
        quiet = 0;
        if (++age < 4) return null;
        var (pitch, confidence) = Estimate();
        if (pitch != candidate) { stable = 0; candidate = pitch; }
        stable++;
        if (pitch.HasValue && stable >= 3 && age >= 7 && (pending || previous != pitch))
        {
            // A sustained note changing pitch without a silence may be legato.
            if (!pending) onset = time - .04;
            previous = pitch;
            pending = false;
            lastOnset = onset;
            return new(onset, pitch, confidence);
        }
        if (pending && age >= 11)
        {
            pending = false;
            return new(onset, null, confidence);
        }
        return null;
    }

    // Reject a periodic combination of click partials with no audible fundamental.
    private bool HasFundamental(double period)
    {
        double x = 0, y = 0, energy = 0;
        for (int i = 0; i < signal.Length; i++)
        {
            var (sin, cos) = Math.SinCos(2 * Math.PI * i / period);
            double sample = signal[i];
            x += cos * sample;
            y += sin * sample;
            energy += sample * sample;
        }
        return 2 * (x * x + y * y) > .02 * energy * signal.Length;
    }

    // YIN normalized difference, first reliable local minimum and sub-sample interpolation.
    private (int? Pitch, double Confidence) Estimate()
    {
        double sum = 0;
        difference[0] = 1;
        for (int lag = 1; lag < difference.Length; lag++)
        {
            double d = 0;
            for (int i = 0; i < signal.Length - MaxLag - 1; i++)
            {
                var delta = signal[i] - signal[i + lag];
                d += delta * delta;
            }
            sum += d;
            difference[lag] = sum > 1e-10 ? d * lag / sum : 1;
        }
        for (int lag = MinLag; lag <= MaxLag; lag++)
        {
            var a = difference[lag - 1];
            var b = difference[lag];
            var c = difference[lag + 1];
            // The lowest string can lose substantial energy across one period (12 ms).
            double threshold = lag >= 110 ? .23 : .14;
            if (b > threshold || b >= a || b > c) continue;
            var period = lag + (a - c) / (2 * (a + c - 2 * b));
            double midi = 69 + 12 * Math.Log2(Rate / (period * 440));
            int note = (int)Math.Round(midi);
            return (note is >= 40 and <= 88 && Math.Abs(midi - note) <= .46 && HasFundamental(period) ? note : null, 1 - b);
        }
        return (null, 0);
    }
}
