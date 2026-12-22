using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class FretNumberViewModel
{
    public FretNumberViewModel(string text, bool isInlay)
    {
        Text = text;
        IsInlay = isInlay;
    }

    public string Text { get; }

    public bool IsInlay { get; }
}

public sealed class FretCellViewModel : ReactiveObject
{
    private readonly FretboardViewModel owner;
    private bool isInScale;
    private bool isRoot;
    private bool isGhost;
    private bool isActive;
    private string label;

    public FretCellViewModel(
        FretboardViewModel owner,
        int stringIndex,
        int fret,
        int midi,
        int pitchClass,
        string noteLabel,
        string degreeLabel,
        bool inScalePitch,
        bool isRootPitch,
        string toolTip)
    {
        this.owner = owner;
        StringIndex = stringIndex;
        Fret = fret;
        Midi = midi;
        PitchClass = pitchClass;
        NoteLabel = noteLabel;
        DegreeLabel = degreeLabel;
        InScalePitch = inScalePitch;
        IsRootPitch = isRootPitch;
        ToolTip = toolTip;
        label = "";
        ActivateCommand = ReactiveCommand.CreateFromTask(() => this.owner.ActivateAsync(this));
    }

    public int StringIndex { get; }

    public int Fret { get; }

    public int Midi { get; }

    public int PitchClass { get; }

    public string NoteLabel { get; }

    public string DegreeLabel { get; private set; }

    public bool InScalePitch { get; private set; }

    public bool IsRootPitch { get; }

    public string ToolTip { get; }

    public ReactiveCommand<Unit, Unit> ActivateCommand { get; }

    public bool IsInScale
    {
        get => isInScale;
        private set => this.RaiseAndSetIfChanged(ref isInScale, value);
    }

    public bool IsRoot
    {
        get => isRoot;
        private set => this.RaiseAndSetIfChanged(ref isRoot, value);
    }

    public bool IsGhost
    {
        get => isGhost;
        private set => this.RaiseAndSetIfChanged(ref isGhost, value);
    }

    public bool IsActive
    {
        get => isActive;
        set => this.RaiseAndSetIfChanged(ref isActive, value);
    }

    public string Label
    {
        get => label;
        private set => this.RaiseAndSetIfChanged(ref label, value);
    }

    public void SetScalePitch(bool inScalePitch, string degree)
    {
        InScalePitch = inScalePitch;
        DegreeLabel = degree;
        ApplyState(IsInScale, owner.UseDegrees);
    }

    public void ApplyState(bool enabled, bool degrees)
    {
        IsInScale = enabled;
        IsGhost = !enabled && InScalePitch;
        IsRoot = enabled && IsRootPitch;
        var show = enabled || IsGhost;
        Label = show ? degrees && DegreeLabel.Length > 0 ? DegreeLabel : NoteLabel : "";
    }
}

public sealed class FretStringRowViewModel
{
    public FretStringRowViewModel(string label, IReadOnlyList<FretCellViewModel> cells)
    {
        Label = label;
        Cells = cells;
    }

    public string Label { get; }

    public IReadOnlyList<FretCellViewModel> Cells { get; }
}

public sealed class FretboardViewModel : ViewModelBase
{
    private readonly List<FretCellViewModel> cells = [];
    private bool isEditMode;
    private bool useDegrees;
    private string statusMessage = "";
    private PitchClass root;

    private FretboardViewModel()
    {
    }

    public IReadOnlyList<FretNumberViewModel> FretNumbers { get; private set; } = [];

    public IReadOnlyList<FretStringRowViewModel> Rows { get; private set; } = [];

    public Func<FretCellViewModel, Task>? OnActivate { get; set; }

    public bool UseDegrees => useDegrees;

    public bool IsEditMode
    {
        get => isEditMode;
        set => this.RaiseAndSetIfChanged(ref isEditMode, value);
    }

    public string StatusMessage
    {
        get => statusMessage;
        set => this.RaiseAndSetIfChanged(ref statusMessage, value);
    }

    public static FretboardViewModel Create(
        TuningEntity tuning,
        PitchClass rootPitch,
        bool flat,
        ScaleEntity scale,
        bool degrees,
        IReadOnlySet<(int StringIndex, int Fret)> enabled,
        IReadOnlySet<(int StringIndex, int Fret)> neck)
    {
        var board = new FretboardViewModel
        {
            useDegrees = degrees,
            root = rootPitch,
        };
        var inlays = tuning.InlayFrets.ToHashSet();
        var numbers = new List<FretNumberViewModel>(tuning.FretCount + 1);
        for (var fret = 0; fret <= tuning.FretCount; fret++)
            numbers.Add(new FretNumberViewModel(fret.ToString(), inlays.Contains(fret)));
        board.FretNumbers = numbers;

        var steps = scale.Steps.Select(step => step.SemitoneOffset).ToArray();
        var pitchClasses = Harmony.PitchClassSet(rootPitch, steps);
        var rows = new List<FretStringRowViewModel>();
        foreach (var guitarString in tuning.Strings.OrderBy(item => item.StringIndex))
        {
            var rowCells = new List<FretCellViewModel>();
            for (var fret = 0; fret <= tuning.FretCount; fret++)
            {
                var midi = guitarString.Midi + fret;
                var pitchClass = NoteSpelling.Wrap(midi);
                var degree = Harmony.DegreeAt(rootPitch, pitchClass, scale) ?? "";
                var note = NoteSpelling.Name(pitchClass, flat);
                var key = (guitarString.StringIndex, fret);
                var onNeck = neck.Contains(key) || pitchClasses.Contains(pitchClass);
                var isRootPitch = pitchClass == rootPitch.Value;
                var toolTip = $"Струна {guitarString.StringId}, лад {fret}";
                if (onNeck)
                    toolTip += $", {note}";
                if (isRootPitch && enabled.Contains(key))
                    toolTip += ", тоника";

                var cell = new FretCellViewModel(
                    board,
                    guitarString.StringIndex,
                    fret,
                    midi,
                    pitchClass,
                    note,
                    degree,
                    onNeck,
                    isRootPitch,
                    toolTip);
                cell.ApplyState(enabled.Contains(key), degrees);
                board.cells.Add(cell);
                rowCells.Add(cell);
            }

            rows.Add(new FretStringRowViewModel(guitarString.StringId, rowCells));
        }

        board.Rows = rows;
        return board;
    }

    public void SetLabelMode(bool degrees)
    {
        useDegrees = degrees;
        foreach (var cell in cells)
            cell.ApplyState(cell.IsInScale, degrees);
    }

    public void RefreshDegrees(ScaleEntity scale)
    {
        var pitchClasses = Harmony.PitchClassSet(root, scale.Steps.Select(step => step.SemitoneOffset).ToArray());
        foreach (var cell in cells)
            cell.SetScalePitch(pitchClasses.Contains(cell.PitchClass), Harmony.DegreeAt(root, cell.PitchClass, scale) ?? "");
    }

    public void Highlight(int stringIndex, int fret)
    {
        foreach (var cell in cells)
            cell.IsActive = cell.StringIndex == stringIndex && cell.Fret == fret;
    }

    public void ClearHighlight()
    {
        foreach (var cell in cells)
            cell.IsActive = false;
    }

    public Task ActivateAsync(FretCellViewModel cell) =>
        OnActivate?.Invoke(cell) ?? Task.CompletedTask;
}
