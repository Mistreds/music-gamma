namespace Gamma.Desktop.ViewModels;

public sealed record PlaybackNote(int StringIndex, int Fret, int Midi, string Name, string Degree,
    int? Finger = null, string Movement = "", string Stroke = "")
{
    public string FingerText => Fret == 0 ? "откр." : Finger?.ToString() ?? "—";
    public string Pitch => Gamma.Core.Primitives.NoteSpelling.WithOctave(Name, Midi);
}
