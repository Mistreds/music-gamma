namespace Gamma.Core.Audio;

public readonly record struct PlaybackOptions(bool MuteExample, int CountInBeats);

/// <summary>Index is -1 during a rest between passes. Only notes are scored.</summary>
public readonly record struct PlaybackPulse(int Session, long Ordinal, int Lap, int Index,
    long Frame, double TimeSeconds, double Bpm, bool HasOutput);
