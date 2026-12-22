using NAudio.Dsp;

namespace Gamma.Audio.Analysis;

/// <summary>Find the attack of a pick or strum independently of pitch, on the analysis thread.</summary>
public sealed class RhythmDetector
{
    private const int Rate = 48000;
    private const int Hop = NoteDetector.Block / 2;
    private const int Size = 1024;
    // 5 ms frames. Keep an individual strum together for at least 60 ms,
    // rearming after 20 ms of quiet even when the bass strings keep ringing.
    private const int MinSeparation = 12;
    private const int QuietFrames = 4;
    private const int TrebleStart = 3000 * Size / Rate;
    private readonly FftProcessor fft = new(Size, FftWindowType.Hann);
    private readonly float[] samples = new float[Size];
    private readonly Complex[] spectrum = new Complex[Size / 2 + 1];
    private readonly float[] peaks = new float[Size / 4];
    private int sinceAttack = MinSeparation;
    private int quiet = QuietFrames;
    private double energyPeak, treblePeak;
    public double Level { get; private set; }

    public double? Process(ReadOnlySpan<float> block, double time)
    {
        if (block.Length != NoteDetector.Block) throw new ArgumentException(nameof(block));
        double? onset = null;
        Level = 0;
        for (int i = 0; i < block.Length; i += Hop)
        {
            var part = block.Slice(i, Hop);
            double power = 0;
            foreach (float sample in part) power += sample * sample;
            Level = Math.Max(Level, Math.Sqrt(power / Hop));

            samples.AsSpan(Hop).CopyTo(samples);
            part.CopyTo(samples.AsSpan(Size - Hop));
            fft.RealForward(samples, spectrum);
            if (sinceAttack < MinSeparation) sinceAttack++;
            if (!HasAttack())
            {
                if (quiet < QuietFrames) quiet++;
                continue;
            }

            // Count samples, not callbacks. ASIO delivery jitter must not split a strum.
            if (sinceAttack >= MinSeparation && quiet >= QuietFrames)
            {
                onset = time + (i + Hop - Size + LocatePick()) / (double)Rate;
                sinceAttack = 0;
            }
            quiet = 0;
        }
        return onset;
    }

    private int LocatePick()
    {
        // Refine sharp attacks using the first sudden edge of the waveform.
        // On a slow rise, keep the centre of the Hann window.
        float edge = .0002f;
        for (int i = 2; i < Size / 2; i++)
            edge = Math.Max(edge, Math.Abs(samples[i] - 2 * samples[i - 1] + samples[i - 2]));
        for (int i = Size / 2; i < Size; i++)
            if (Math.Abs(samples[i] - 2 * samples[i - 1] + samples[i - 2]) > 3 * edge) return i;
        return Size / 2;
    }

    private bool HasAttack()
    {
        double energy = 0, treble = 0, flux = 0;
        // A soft upstroke adds new partials even while the bass strings ring louder.
        // Compare each frequency against its own decaying peak, with a noise floor.
        for (int bin = 1; bin < peaks.Length; bin++)
        {
            var value = spectrum[bin];
            float power = value.Real * value.Real + value.Imaginary * value.Imaginary;
            energy += power;
            if (bin >= TrebleStart) treble += power;
            float magnitude = MathF.Sqrt(power);
            float peak = peaks[bin];
            float rise = magnitude - 1.4f * peak - .000003f;
            if (rise > 0) flux += rise / (magnitude + .00008f);
            // Retain low, sustaining partials longer than high pick noise.
            peaks[bin] = Math.Max(magnitude, peak * (bin * Rate < 1000 * Size ? .92f : .76f));
        }
        // A quiet pick may be spread over many bins, below the per-bin threshold.
        bool sharp = treble > Math.Max(1.5e-9, treblePeak * 3);
        bool rising = energy > energyPeak * 1.35 || treble > treblePeak * 1.25;
        // The brighter the sustained sound, the more bins can fluctuate between frames.
        double threshold = 5 + Math.Min(8, 1800 * Math.Sqrt(treblePeak));
        bool attack = energy > 3e-7 && ((flux > threshold && rising) || energy > energyPeak * 3 || sharp);
        energyPeak = Math.Max(energy, energyPeak * .85);
        treblePeak = Math.Max(treble, treblePeak * .70);
        return attack;
    }
}
