namespace Gamma.Core.Audio;

public readonly record struct PlaybackOptions(bool JoinEnds, bool MuteExample, int CountInBeats);

public readonly record struct PlaybackPulse(int Session, long Ordinal, int Lap, int Index,
    long Frame, double TimeSeconds, double Bpm, bool HasOutput);
