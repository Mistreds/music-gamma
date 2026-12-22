namespace Gamma.Core.Primitives;

public readonly record struct PitchClass
{
    public int Value { get; }

    public PitchClass(int value) => Value = NoteSpelling.Wrap(value);

    public override string ToString() => Value.ToString();
}
