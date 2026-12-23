namespace Gamma.Core.Audio;

public sealed record TempoRamp(int StartBpm, int Bars, int Increment, int Limit)
{
    public int BpmAt(long barIndex)
    {
        if (Bars < 1 || Increment < 1 || Limit <= StartBpm || barIndex <= 0) return StartBpm;
        return (int)Math.Min(Limit, StartBpm + barIndex / Bars * Increment);
    }
}

public readonly record struct PlaybackOptions(bool MuteExample, int CountInBeats, TempoRamp? Ramp = null);

/// <summary>Index is -1 during a rest between passes. Only notes are scored.</summary>
public readonly record struct PlaybackPulse(int Session, long Ordinal, int Lap, int Index,
    long Frame, double TimeSeconds, double Bpm, bool HasOutput);
