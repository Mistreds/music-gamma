namespace Gamma.Audio.Synthesis;

public enum BiquadMode
{
    None,
    LowPass,
    HighPass,
    BandPass,
}

/// <summary>
/// Web Audio biquad (Audio EQ Cookbook), transposed direct form II.
/// </summary>
public sealed class BiquadFilter
{
    private BiquadMode mode = BiquadMode.None;
    private double frequency = -1;
    private double q = -1;
    private int sampleRate;
    private double b0 = 1;
    private double b1;
    private double b2;
    private double a1;
    private double a2;
    private double z1;
    private double z2;

    public void Configure(BiquadMode nextMode, double nextFrequency, double nextQ, int nextSampleRate)
    {
        if (nextMode == BiquadMode.None)
        {
            mode = BiquadMode.None;
            return;
        }

        var nyquist = nextSampleRate * 0.45d;
        nextFrequency = Math.Clamp(nextFrequency, 10d, nyquist);
        nextQ = Math.Max(0.05d, nextQ);
        if (mode == nextMode && frequency == nextFrequency && q == nextQ && sampleRate == nextSampleRate)
            return;

        mode = nextMode;
        frequency = nextFrequency;
        q = nextQ;
        sampleRate = nextSampleRate;

        var omega = 2d * Math.PI * nextFrequency / nextSampleRate;
        var cosine = Math.Cos(omega);
        var sine = Math.Sin(omega);
        var alpha = sine / (2d * nextQ);
        double rawB0;
        double rawB1;
        double rawB2;
        switch (nextMode)
        {
            case BiquadMode.HighPass:
                rawB0 = (1d + cosine) / 2d;
                rawB1 = -(1d + cosine);
                rawB2 = (1d + cosine) / 2d;
                break;
            case BiquadMode.BandPass:
                rawB0 = alpha;
                rawB1 = 0;
                rawB2 = -alpha;
                break;
            default:
                rawB0 = (1d - cosine) / 2d;
                rawB1 = 1d - cosine;
                rawB2 = (1d - cosine) / 2d;
                break;
        }

        var a0 = 1d + alpha;
        b0 = rawB0 / a0;
        b1 = rawB1 / a0;
        b2 = rawB2 / a0;
        a1 = (-2d * cosine) / a0;
        a2 = (1d - alpha) / a0;
    }

    public double Process(double sample)
    {
        if (mode == BiquadMode.None)
            return sample;

        var output = (b0 * sample) + z1;
        z1 = (b1 * sample) - (a1 * output) + z2;
        z2 = (b2 * sample) - (a2 * output);
        return output;
    }
}
