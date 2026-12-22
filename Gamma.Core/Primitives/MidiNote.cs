namespace Gamma.Core.Primitives;

public readonly record struct MidiNote(int Value)
{
    public double Frequency => NoteSpelling.Frequency(Value);

    public PitchClass PitchClass => new(Value);

    public override string ToString() => Value.ToString();
}
