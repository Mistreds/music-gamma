namespace Gamma.Core.Audio;

/// <summary>Monotonic time of the attack, before user latency compensation.</summary>
public readonly record struct DetectedNote(double TimeSeconds, int? Midi, double Confidence);
