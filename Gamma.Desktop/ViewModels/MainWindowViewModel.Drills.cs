using Gamma.Core.Theory;
using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private DrillWorkspaceViewModel? drillWorkspace;
    private bool drillFingers = true;
    private bool drillZoom = true;

    public IReadOnlyList<TechniqueDrill> Drills => TechniqueDrill.All;
    public ReactiveCommand<Unit, Unit> DrillTempoCommand { get; }
    public ReactiveCommand<string, Unit> DrillLabelCommand { get; }
    public bool DrillFingers
    {
        get => drillFingers;
        private set
        {
            this.RaiseAndSetIfChanged(ref drillFingers, value);
            if (drillWorkspace is not { } current) return;
            current.Fretboard.Fingers = value;
            current.Fretboard.SetLabelMode(false);
        }
    }

    public bool DrillZoom
    {
        get => drillZoom;
        set
        {
            this.RaiseAndSetIfChanged(ref drillZoom, value);
            drillWorkspace?.Fretboard.SetZoom(value);
        }
    }

    public TechniqueDrill SelectedDrill
    {
        get => drillWorkspace?.Drill ?? Drills[0];
        set
        {
            if (value == null || value == SelectedDrill || !IsDrills || Workspace == null) return;
            var tuning = Workspace.Data.Tuning;
            SetDrill(WorkspaceFactory.CreateDrill(tuning, value, Math.Min(DrillStart, tuning.FretCount - value.Span),
                Player.PreviewAsync));
        }
    }

    public int LastDrillStart => (Workspace?.Data.Tuning.FretCount ?? Fretboard.FretCount) - SelectedDrill.Span;
    public bool IsStretch => SelectedDrill.Group == "Растяжка";

    public int DrillStart
    {
        get => drillWorkspace?.StartFret ?? 9;
        set
        {
            if (value == DrillStart || value < 1 || value > LastDrillStart || !IsDrills || Workspace == null) return;
            SetDrill(WorkspaceFactory.CreateDrill(Workspace.Data.Tuning, SelectedDrill, value, Player.PreviewAsync));
        }
    }

    private void SetDrill(DrillWorkspaceViewModel next)
    {
        drillWorkspace = next;
        next.Fretboard.Fingers = DrillFingers;
        next.Fretboard.SetLabelMode(false);
        next.Fretboard.SetZoom(DrillZoom);
        this.RaisePropertyChanged(nameof(SelectedDrill));
        this.RaisePropertyChanged(nameof(IsStretch));
        this.RaisePropertyChanged(nameof(LastDrillStart));
        this.RaisePropertyChanged(nameof(DrillStart));
        if (IsDrills) BindExercise(next, false);
    }
}
