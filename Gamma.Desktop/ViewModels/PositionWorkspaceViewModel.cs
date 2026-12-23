using Gamma.Core.Theory;
using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class PositionWorkspaceViewModel(
    WorkspaceRequest request,
    PositionWorkspaceData data,
    IReadOnlyList<PositionBoxCellEntity> shape,
    IReadOnlyList<LessonEntity> lessons,
    FretboardViewModel fretboard,
    TabStaffViewModel tab) : PracticeWorkspaceViewModel(fretboard, tab)
{
    public WorkspaceRequest Request { get; } = request;
    public PositionWorkspaceData Data { get; } = data;
    public IReadOnlyList<PositionBoxCellEntity> Shape { get; } = shape;
    public IReadOnlyList<LessonEntity> Lessons { get; } = lessons;
    public string Name => Data.Scale.NameRu;
    public string Tonic => Request.Root.Id;
}

public sealed class DrillWorkspaceViewModel(TechniqueDrill drill, int startFret,
    FretboardViewModel fretboard, TabStaffViewModel tab) : PracticeWorkspaceViewModel(fretboard, tab)
{
    public TechniqueDrill Drill { get; } = drill;
    public int StartFret { get; } = startFret;
}

public abstract class PracticeWorkspaceViewModel(FretboardViewModel fretboard, TabStaffViewModel tab) : ViewModelBase
{
    public FretboardViewModel Fretboard { get; } = fretboard;
    public TabStaffViewModel Tab { get; } = tab;
    public PlaybackNote? Current => Tab.CurrentIndex >= 0 && Tab.CurrentIndex < Tab.Notes.Count
        ? Tab.Notes[Tab.CurrentIndex] : null;
    public string CurrentName => Current?.Pitch ?? "";
    public string StudyLocation => Current is { Fret: > 0, Finger: int finger }
        ? $"{Location} · палец {finger}" : Location;
    public string Movement => Current is { Stroke.Length: > 0 } step
        ? $"Палец {step.Finger} · {step.Movement}" : Current?.Movement ?? "";
    public string Location => Current is { } note
        ? $"Струна {Fretboard.Rows[note.StringIndex].Label} · " + (note.Fret == 0 ? "открытая" : $"лад {note.Fret}")
        : "";

    public void Highlight(int index)
    {
        Tab.CurrentIndex = index < 0 ? -1 : index + Tab.Start;
        if (Current is { } note)
            Fretboard.Highlight(note.StringIndex, note.Fret, note.Finger);
        else
            Fretboard.ClearHighlight();
        this.RaisePropertyChanged(nameof(Current));
        this.RaisePropertyChanged(nameof(StudyLocation));
        this.RaisePropertyChanged(nameof(CurrentName));
        this.RaisePropertyChanged(nameof(Location));
        this.RaisePropertyChanged(nameof(Movement));
    }
}
