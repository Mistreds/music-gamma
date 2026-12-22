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

    public static double Frequency(int midi) => 440d * Math.Pow(2d, (midi - 69d) / 12d);

    public static MidiNote FretMidi(int openMidi, int fret) => new(openMidi + fret);

    public static int RootFretOnLowE(int pitchClass) => Wrap(pitchClass - 4);
}
