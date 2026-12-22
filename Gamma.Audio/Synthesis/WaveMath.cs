namespace Gamma.Audio.Synthesis;

internal static class WaveMath
{
    public static double Cents(double cents) => Math.Pow(2d, cents / 1200d);

    public static double ExpRamp(double start, double end, double time, double duration)
    {
        if (duration <= 0 || time >= duration)
            return end;
        if (time <= 0)
            return start;
        if (start <= 0 || end <= 0)
            return end;

        return start * Math.Pow(end / start, time / duration);
    }

    public static double Sine(double phase) => Math.Sin(2d * Math.PI * phase);

    public static double Triangle(double phase)
    {
        var wrapped = phase - Math.Floor(phase);
        return wrapped < 0.5d ? (4d * wrapped) - 1d : 3d - (4d * wrapped);
    }

    public static double Saw(double phase)
    {
        var wrapped = phase - Math.Floor(phase);
        return (2d * wrapped) - 1d;
    }

    public static double Square(double phase)
    {
        var wrapped = phase - Math.Floor(phase);
        return wrapped < 0.5d ? 1d : -1d;
    }

    public static double WrapPhase(double phase) => phase - Math.Floor(phase);
}
