using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private PositionEntity[] visiblePositions = [];
    private int systemIndex;
    private bool fingers;
    private bool simplified;
    private bool zoom;
    private readonly Dictionary<int, string> lastPosition = [];
    public ReactiveCommand<Unit, Unit> FragmentCommand { get; }
    public ReactiveCommand<Unit, Unit> ExplainCommand { get; }
    public IReadOnlyList<string> Systems { get; } = ["CAGED", "3NPS", "Прежние"];
    public IReadOnlyList<string> FormNames { get; private set; } = [];
    public bool CanChangeSystem { get; private set; }
    public bool CanTranspose { get; private set; }
    public bool NotesMode => !Degrees && !Fingers;
    public bool Fingers { get => fingers; private set => this.RaiseAndSetIfChanged(ref fingers, value); }

    public bool Simplified
    {
        get => simplified;
        set
        {
            if (value == simplified) return;
            this.RaiseAndSetIfChanged(ref simplified, value);
            UpdateLabels();
            if (persistSettings) _ = SaveSettingAsync("simpleNames", value ? "true" : "false");
        }
    }

    public bool Zoom
    {
        get => zoom;
        set
        {
            this.RaiseAndSetIfChanged(ref zoom, value);
            Workspace?.Fretboard.SetZoom(value);
        }
    }

    public bool Upper
    {
        get => Workspace?.Request.PositionId.EndsWith(PositionCatalog.Upper, StringComparison.Ordinal) == true;
        set
        {
            if (Workspace is null || restoring || value == Upper || !CanTranspose || IsLoading) return;
            var id = PositionCatalog.BaseId(Workspace.Request.PositionId) + (value ? PositionCatalog.Upper : "");
            _ = LoadAsync(Workspace.Request with { PositionId = id, Degrees = Degrees });
        }
    }

    public int SystemIndex
    {
        get => systemIndex;
        set
        {
            if (restoring || !CanChangeSystem || Workspace is null || value < 0 || value > 2 || value == systemIndex) return;
            var first = value switch { 0 => "caged-e", 1 => "3nps-1", _ => "1" };
            _ = LoadAsync(Workspace.Request with
            {
                PositionId = lastPosition.GetValueOrDefault(value, first), Degrees = Degrees
            });
        }
    }

    private void SetForms(WorkspaceRequest request)
    {
        var id = PositionCatalog.BaseId(request.PositionId);
        CanChangeSystem = PositionBuilder.IsSeven(Catalog.Scale(request.ScaleId)) ||
            id.StartsWith("caged-") || id.StartsWith("3nps-");
        systemIndex = id == "neck" && CanChangeSystem ? systemIndex :
            id.StartsWith("caged-") ? 0 : id.StartsWith("3nps-") ? 1 : 2;
        if (id != "neck" && CanChangeSystem) lastPosition[systemIndex] = id;
        visiblePositions = Catalog.Positions.Where(p => p.Id == PositionIds.Neck ||
            (p.Id == PositionCatalog.BaseId(p.Id) && (systemIndex switch
            {
                0 => p.Id.StartsWith("caged-"),
                1 => p.Id.StartsWith("3nps-"),
                _ => p.BoxIndex != null
            }))).ToArray();
        var names = visiblePositions.Select(p => p.NameRu.Replace("CAGED · ", "Форма ").Replace("3NPS · ", "Позиция ")).ToArray();
        this.RaisePropertyChanged(nameof(CanChangeSystem));
        this.RaisePropertyChanged(nameof(SystemIndex));
        if (!FormNames.SequenceEqual(names))
        {
            positionIndex = -1;
            this.RaisePropertyChanged(nameof(PositionIndex));
            FormNames = names;
            this.RaisePropertyChanged(nameof(FormNames));
        }
        PositionIndex = Array.FindIndex(visiblePositions, p => p.Id == id);
    }

    private void UpdateLabels()
    {
        if (Workspace is null) return;
        var board = Workspace.Fretboard;
        board.Fingers = Fingers;
        board.Simple = Simplified;
        board.SetLabelMode(Degrees);
    }

    private void BindExercise(PositionWorkspaceViewModel next, bool preserve)
    {
        returnPoint = null;
        this.RaisePropertyChanged(nameof(CanReturn));
        var previous = Workspace?.Tab;
        if (previous != null)
        {
            previous.RangeChanged = null;
            previous.BeforeSelection = null;
        }
        var tab = next.Tab;
        if (preserve && previous != null)
        {
            if (previous.RangeNames.SequenceEqual(tab.RangeNames)) tab.RangeIndex = previous.RangeIndex;
            if (previous.Fragment && previous.Notes.Select(n => (n.StringIndex, n.Fret, n.Midi))
                .SequenceEqual(tab.Notes.Select(n => (n.StringIndex, n.Fret, n.Midi))))
                tab.SelectFragment(previous.Start, previous.Start + previous.ActiveNotes.Count - 1);
        }
        tab.BeforeSelection = Player.Pause;
        bool Join() => !tab.IsCustom && !tab.Fragment && next.Request.Direction == RunDirection.Both;
        Player.JoinEnds = Join();
        tab.RangeChanged = () =>
        {
            Player.JoinEnds = Join();
            Player.SetNotes(tab.ActiveNotes);
            next.Highlight(-1);
        };
        Player.SetNotes(tab.ActiveNotes, preserve, preserve && previous != null && Version(previous) != Version(tab));
        Workspace = next;
        UpdateLabels();
        if (Zoom) next.Fretboard.SetZoom(true);
        CanTranspose = next.Request.PositionId != PositionIds.Neck && (Upper ||
            TheoryCalculator.CalculateCells(next.Data.Scale, next.Request.Root.PitchClass,
                next.Request.PositionId + PositionCatalog.Upper, next.Data.Tuning, next.Shape, []).Count > 0);
        this.RaisePropertyChanged(nameof(CanTranspose));
        this.RaisePropertyChanged(nameof(Upper));
        next.Highlight(Player.CurrentIndex);
    }
}
