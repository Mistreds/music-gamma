namespace Gamma.Core.Audio;

public enum StrumQuality { Clear, TooShort, Clipped, Unclear }

/// <summary>One attack on a mono input. Pitch estimates include the octave, but no string identity.</summary>
public sealed record DetectedStrum(double TimeSeconds, IReadOnlyList<int> Notes,
    IReadOnlyList<int> Uncertain, StrumQuality Quality = StrumQuality.Clear)
{
    // Some peaks have support for another voice but also coincide with a bass
    // harmonic. They can support the voicing without proving an extra string.
    public IReadOnlyList<int> Overlaps { get; init; } = [];
}
