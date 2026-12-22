namespace Gamma.Audio.Synthesis;

public sealed class SynthVoice
{
    private readonly BiquadFilter filter = new();
    private double phaseTri;
    private double phaseSaw;
    private double phaseSine;
    private double phaseSquare;
    private double phaseSquare2;
    private uint noise = 0xA341316C;
    private bool noiseSeeded;

    public long StartSample { get; init; }

    public int LengthSamples { get; init; }

    public int SampleRate { get; init; }

    public bool IsClick { get; init; }

    public int Epoch { get; set; }

    public double DurationSeconds { get; init; }

    public double DecaySeconds { get; init; }

    public double PeakGain { get; init; }

    public double TriHz { get; init; }

    public double SawHz { get; init; }

    public double SineHz { get; init; }

    public double SquareHz { get; init; }

    public double Square2Hz { get; init; }

    public double MixTri { get; init; }

    public double MixSaw { get; init; }

    public double MixSine { get; init; }

    public double MixSquare { get; init; }

    public double MixSquare2 { get; init; }

    public bool Noise { get; init; }

    public BiquadMode Filter { get; init; }

    public double FilterHz0 { get; init; }

    public double FilterHz1 { get; init; }

    public double FilterQ { get; init; }

    public bool SweepFilter { get; init; }

    public bool IsFinished(long absoluteSample) => absoluteSample >= StartSample + LengthSamples;

    public double Render(long absoluteSample)
    {
        var local = absoluteSample - StartSample;
        if ((ulong)local >= (ulong)LengthSamples)
            return 0;

        var raw = OscillatorSum();
        AdvancePhases();
        var time = local / (double)SampleRate;
        var shaped = ApplyFilter(raw, time);
        return shaped * Envelope(time);
    }

    private double OscillatorSum()
    {
        var sum = 0d;
        if (MixTri != 0)
            sum += WaveMath.Triangle(phaseTri) * MixTri;
        if (MixSaw != 0)
            sum += WaveMath.Saw(phaseSaw) * MixSaw;
        if (MixSine != 0)
            sum += WaveMath.Sine(phaseSine) * MixSine;
        if (MixSquare != 0)
            sum += WaveMath.Square(phaseSquare) * MixSquare;
        if (MixSquare2 != 0)
            sum += WaveMath.Square(phaseSquare2) * MixSquare2;
        if (Noise)
            sum += NextNoise();
        return sum;
    }

    private void AdvancePhases()
    {
        var step = 1d / SampleRate;
        phaseTri = WaveMath.WrapPhase(phaseTri + (TriHz * step));
        phaseSaw = WaveMath.WrapPhase(phaseSaw + (SawHz * step));
        phaseSine = WaveMath.WrapPhase(phaseSine + (SineHz * step));
        phaseSquare = WaveMath.WrapPhase(phaseSquare + (SquareHz * step));
        phaseSquare2 = WaveMath.WrapPhase(phaseSquare2 + (Square2Hz * step));
    }

    private double NextNoise()
    {
        if (!noiseSeeded)
        {
            noise ^= (uint)StartSample * 747796405u;
            noiseSeeded = true;
        }

        noise = (noise * 1664525u) + 1013904223u;
        var unit = (noise >> 16) & 0x7FFF;
        return (unit / 16384d) - 1d;
    }

    private double ApplyFilter(double sample, double time)
    {
        if (Filter == BiquadMode.None)
            return sample;

        var hertz = FilterHz0;
        if (SweepFilter)
        {
            hertz = time >= DurationSeconds
                ? FilterHz1
                : WaveMath.ExpRamp(FilterHz0, FilterHz1, time, DurationSeconds);
        }

        filter.Configure(Filter, hertz, FilterQ, SampleRate);
        return filter.Process(sample);
    }

    private double Envelope(double time)
    {
        if (IsClick)
        {
            if (time >= DecaySeconds)
                return 0.001d;
            return WaveMath.ExpRamp(PeakGain, 0.001d, time, DecaySeconds);
        }

        if (time < 0.012d)
            return WaveMath.ExpRamp(0.0001d, 0.28d, time, 0.012d);
        if (time < DurationSeconds)
            return WaveMath.ExpRamp(0.28d, 0.001d, time - 0.012d, DurationSeconds - 0.012d);
        return 0.001d;
    }
}
