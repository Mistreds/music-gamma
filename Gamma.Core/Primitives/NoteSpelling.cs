namespace Gamma.Core.Primitives;

public static class NoteSpelling
{
    public static IReadOnlyList<string> SharpNames { get; } =
        ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public static IReadOnlyList<string> FlatNames { get; } =
        ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];

    public static IReadOnlyList<string> DegreeLabels { get; } =
        ["1", "b2", "2", "b3", "3", "4", "b5", "5", "b6", "6", "b7", "7"];

    public static int Wrap(int pitchClass) => ((pitchClass % 12) + 12) % 12;

    public static string Name(int pitchClass, bool flat)
    {
        var index = Wrap(pitchClass);
        return flat ? FlatNames[index] : SharpNames[index];
    }

    private const string Letters = "CDEFGAB";
    private static readonly int[] Natural = [0, 2, 4, 5, 7, 9, 11];

    public static int DegreeIndex(string? degree) =>
        degree is { Length: > 0 } && degree[^1] is >= '1' and <= '7' &&
        degree.AsSpan(0, degree.Length - 1).IndexOfAnyExcept('#', 'b') < 0
            ? degree[^1] - '1' : -1;

    public static bool Matches(string? degree, int offset)
    {
        int i = DegreeIndex(degree);
        return i < 0 || Wrap(Natural[i] + degree!.Count(c => c == '#') - degree!.Count(c => c == 'b')) == Wrap(offset);
    }

    public static string Spell(int root, bool flat, int offset, string? degree)
    {
        var index = DegreeIndex(degree);
        if (index < 0 || !Matches(degree, offset))
            return Name(root + offset, flat);
        var letter = (Letters.IndexOf(Name(root, flat)[0]) + index) % 7;
        var delta = Wrap(root + offset - Natural[letter] + 6) - 6;
        return Letters[letter] + new string(delta < 0 ? 'b' : '#', Math.Abs(delta));
    }

    public static string WithOctave(string name, int midi)
    {
        var natural = Natural[Letters.IndexOf(name[0])];
        var delta = name.Count(c => c == '#') - name.Count(c => c == 'b');
        return name + ((midi - natural - delta) / 12 - 1);
    }

    public static double Frequency(int midi) => 440d * Math.Pow(2d, (midi - 69d) / 12d);

    public static MidiNote FretMidi(int openMidi, int fret) => new(openMidi + fret);

    public static int RootFretOnLowE(int pitchClass) => Wrap(pitchClass - 4);
}
