using Gamma.Core.Audio;
using Gamma.Core.Primitives;
using NAudio.Dsp;

namespace Gamma.Audio.Analysis;

/// <summary>One polyphonic estimate per stroke. Runs on the capture worker at 48 kHz.</summary>
public sealed class StrumDetector
{
    private const int Size = 16384;
    private const double BinHz = 48000d / Size;
    private const int SkipBlocks = 5;
    private const int LastBin = (int)(5200 / BinHz);
    private readonly RhythmDetector attacks = new();
    private readonly FftProcessor fft = new(Size, FftWindowType.Hann);
    private readonly float[] samples = new float[Size];
    private readonly Complex[] spectrum = new Complex[Size / 2 + 1];
    private readonly double[] magnitudes = new double[LastBin + 2];
    private readonly record struct Peak(double Hz, double Amplitude);
    private readonly List<Peak> peaks = [];
    private int frame, clipped;
    private double onset, peakLevel, tailEnergy, background;
    public double Level => attacks.Level;

    public DetectedStrum? Process(ReadOnlySpan<float> block, double time)
    {
        double baseline = background;
        double? attack = attacks.Process(block, time);
        background = .85 * background + .15 * Level;
        if (frame == 0)
        {
            // Do not reopen on pick noise, beating or the release of a ringing chord.
            if (attack == null || Level < Math.Max(.0015, baseline * 1.65)) return null;
            onset = attack.Value;
            peakLevel = tailEnergy = 0;
            clipped = 0;
        }
        peakLevel = Math.Max(peakLevel, Level);
        foreach (float x in block)
            if (Math.Abs(x) >= .999f) clipped++;
        if (++frame <= SkipBlocks) return null;

        // Leave the pick transient out of the pitch measurement. The Hann window
        // puts most weight on sustained sound after all six strings have begun.
        int offset = (frame - SkipBlocks - 1) * block.Length;
        int count = Math.Min(block.Length, Size - offset);
        block[..count].CopyTo(samples.AsSpan(offset));
        if (offset >= Size / 2) tailEnergy += Level * Level;
        if (offset + count < Size) return null;
        frame = 0;
        if (clipped > 24) return new(onset, [], [], StrumQuality.Clipped);
        if (tailEnergy < 16 * Math.Pow(Math.Max(.0008, .025 * peakLevel), 2))
            return new(onset, [], [], StrumQuality.TooShort);
        return Measure();
    }

    private DetectedStrum Measure()
    {
        fft.RealForward(samples, spectrum);
        double total = 0, strongest = 0;
        for (int i = 1; i < magnitudes.Length; i++)
        {
            var bin = spectrum[i];
            double power = bin.Real * bin.Real + bin.Imaginary * bin.Imaginary;
            magnitudes[i] = Math.Sqrt(power);
            if (i * BinHz is < 78 or > 1400) continue;
            total += power;
            strongest = Math.Max(strongest, magnitudes[i]);
        }
        if (strongest < .00004 || strongest * strongest < .028 * total)
            return new(onset, [], [], StrumQuality.Unclear);

        peaks.Clear();
        for (int i = 26; i <= LastBin; i++)
        {
            double left = magnitudes[i - 1], mid = magnitudes[i], right = magnitudes[i + 1];
            if (mid < .018 * strongest || mid <= left || mid < right) continue;
            // Interpolate on the log spectrum. One FFT bin alone can be over half
            // a semitone on the low E string.
            double a = Math.Log(Math.Max(1e-12, left / mid)), b = Math.Log(Math.Max(1e-12, right / mid));
            double delta = .5 * (a - b) / (a + b);
            peaks.Add(new((i + delta) * BinHz, mid * Math.Exp(.25 * (a - b) * delta) / strongest));
        }

        return Classify();
    }

    private DetectedStrum Classify()
    {
        List<int> notes = [], overlaps = [], uncertain = [];
        List<Peak> roots = [];
        // Clean, nearly sinusoidal tones have a clear gap between fundamentals
        // and the much quieter upper spectrum.
        bool sparse = peaks.Count(p => p.Amplitude > .4) >= 3 && peaks.All(p => p.Amplitude is < .16 or > .4);
        for (int midi = 40; midi <= 88; midi++)
        {
            double hz = NoteSpelling.Frequency(midi);
            var peak = Find(hz, hz * .025);
            if (peak.Amplitude < .06) continue;
            double second = Partial(peak, 2), third = Partial(peak, 3);
            if (peak.Amplitude < .18 && Math.Min(second, third) < .045 && Partial(peak, 5) < .04) continue;

            var (parent, multiple) = FindParent(roots, peak);
            if (multiple > 0)
            {
                var evidence = CheckHarmonic(peak, parent, multiple, second, third, sparse, notes.Count >= 3);
                if (evidence == Evidence.Overtone) continue;
                if (evidence == Evidence.Uncertain)
                {
                    uncertain.Add(midi);
                    continue;
                }
                if (evidence == Evidence.Overlap)
                {
                    overlaps.Add(midi);
                    roots.Add(peak);
                    continue;
                }
            }
            notes.Add(midi);
            roots.Add(peak);
        }
        if (notes.Count is 0 or > 6) return new(onset, [], [], StrumQuality.Unclear);
        return new(onset, notes, uncertain) { Overlaps = overlaps };
    }

    private static (Peak Parent, int Multiple) FindParent(List<Peak> roots, Peak peak)
    {
        // Start at the nearest lower note. A loud second or third partial
        // is common even on a single pluck.
        for (int i = roots.Count - 1; i >= 0; i--)
        {
            var lower = roots[i];
            int multiple = (int)Math.Round(peak.Hz / lower.Hz);
            if (multiple >= 2 && Math.Abs(peak.Hz - multiple * lower.Hz) <= Math.Max(3, peak.Hz * .018))
                return (lower, multiple);
        }
        return default;
    }

    private enum Evidence { Overtone, Uncertain, Overlap, Independent }

    private Evidence CheckHarmonic(Peak peak, Peak parent, int multiple, double second, double third,
        bool sparse, bool dense)
    {
        // In three stacked octaves the middle pitch can be an overtone of
        // the bass with its own apparent second partial supplied by the top
        // string. Seek odd partials not shared with that string.
        if (!sparse && multiple == 2 && peak.Amplitude > 2 * parent.Amplitude
            && second > .16 && Math.Max(Partial(peak, 4), Partial(peak, 6)) > .075
            && Partial(peak, 5) + Partial(peak, 7) < .03 + .1 * parent.Amplitude)
            return Evidence.Uncertain;

        // Empirical thresholds on amplitudes relative to the strongest low
        // frequency bin. Require more support for a lone note or power chord.
        double strength = peak.Amplitude / Math.Max(.45, parent.Amplitude);
        double support = second + third * .22;
        double floor = dense ? .07 + .07 * parent.Amplitude : .095 + .12 * parent.Amplitude;
        // A node near the picking point can suppress the second partial.
        // Look for a group of upper partials, not an isolated bright peak.
        bool upper = dense && third > .08 && Partial(peak, 4) > .055 && Partial(peak, 5) > .04;
        bool reinforced = peak.Amplitude > .13 && strength > .17 && (support > floor || upper);
        bool prominent = sparse ? peak.Amplitude > .5 :
            peak.Amplitude > .52 && strength > .72 && parent.Amplitude > .33
            && Partial(parent, 5) < .07 && (Partial(parent, 3) < .21 || strength > 1.35);
        if (!reinforced && !prominent)
            return strength > .2 || support > .12 ? Evidence.Uncertain : Evidence.Overtone;
        if (!sparse && (peak.Amplitude < .55 || support < .34)) return Evidence.Overlap;
        return Evidence.Independent;
    }

    private double Partial(Peak peak, int multiple)
    {
        double hz = multiple * peak.Hz;
        return Find(hz, Math.Max(3, hz * .012)).Amplitude;
    }

    private Peak Find(double hz, double tolerance)
    {
        Peak best = default;
        foreach (var peak in peaks)
        {
            if (peak.Hz > hz + tolerance) break;
            if (peak.Hz >= hz - tolerance && peak.Amplitude > best.Amplitude) best = peak;
        }
        return best;
    }
}
