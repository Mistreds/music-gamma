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
    private readonly string stringId;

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
        string stringId)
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
        this.stringId = stringId;
        label = "";
        ActivateCommand = ReactiveCommand.CreateFromTask(() => this.owner.ActivateAsync(this));
    }

    public int StringIndex { get; }

    public int Fret { get; }

    public int Midi { get; }

    public int PitchClass { get; }

    public string NoteLabel { get; internal set; }

    public string DegreeLabel { get; private set; }

    public bool InScalePitch { get; private set; }

    public bool IsRootPitch { get; }

    internal int? Suggested { get; set; }
    internal int? CurrentFinger { get; set; }
    internal bool Varies { get; set; }
    private string Finger => Fret == 0 ? "0" : !IsActive && Varies ? "…" :
        (IsActive ? CurrentFinger ?? Suggested : Suggested)?.ToString() ?? "—";
    public string ToolTip => $"Струна {stringId}, лад {Fret}, {NoteLabel}" + (IsRoot ? ", тоника" : "") +
        (Fret == 0 ? " · открытая" : !IsActive && Varies ? " · палец меняется по табулатуре" : $" · палец {Finger}");
    public bool CanActivate => owner.IsEditable || IsGhost || IsInScale;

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
        set
        {
            if (isActive == value)
                return;
            this.RaiseAndSetIfChanged(ref isActive, value);
            ApplyState(IsInScale, owner.UseDegrees);
        }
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
        IsGhost = !enabled && InScalePitch && !owner.Fingers;
        IsRoot = enabled && IsRootPitch;
        this.RaisePropertyChanged(nameof(ToolTip));
        this.RaisePropertyChanged(nameof(CanActivate));
        var show = enabled || IsGhost || IsActive;
        Label = !show ? "" : owner.Fingers ? Finger :
            degrees && DegreeLabel.Length > 0 ? DegreeLabel :
            owner.Simple ? NoteSpelling.Name(PitchClass, owner.Flat) : NoteLabel;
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
    private bool useDegrees;
    private IReadOnlyList<FretStringRowViewModel> allRows = [];
    private IReadOnlyList<FretNumberViewModel> numbers = [];
    private bool zoom;
    public bool Fingers { get; set; }
    public bool Simple { get; set; }

    public void SetFingers(IReadOnlyList<PlaybackNote> notes, IReadOnlyDictionary<FretCell, int?> overrides,
        bool showChanges = false)
    {
        var byCell = notes.ToLookup(n => new FretCell(n.StringIndex, n.Fret));
        foreach (var cell in cells)
        {
            var key = new FretCell(cell.StringIndex, cell.Fret);
            cell.Suggested = overrides.GetValueOrDefault(key) ?? byCell[key].FirstOrDefault()?.Finger;
            cell.Varies = showChanges && byCell[key].Any(n => n.Finger != cell.Suggested);
            cell.ApplyState(cell.IsInScale, useDegrees);
        }
    }

    public void SetZoom(bool enabled)
    {
        zoom = enabled;
        var active = cells.Where(c => c.IsInScale || c.IsActive).Select(c => c.Fret).ToArray();
        int left = enabled && active.Length > 0 ? Math.Max(0, active.Min() - 1) : 0;
        int right = enabled && active.Length > 0 ? Math.Min(numbers.Count - 1, active.Max() + 1) : numbers.Count - 1;
        FretNumbers = numbers.Skip(left).Take(right - left + 1).ToArray();
        Rows = allRows.Select(row => new FretStringRowViewModel(row.Label,
            row.Cells.Skip(left).Take(right - left + 1).ToArray())).ToArray();
        this.RaisePropertyChanged(nameof(FretNumbers));
        this.RaisePropertyChanged(nameof(Rows));
    }
    private PitchClass root;
    internal bool Flat { get; private init; }

    private FretboardViewModel()
    {
    }

    public IReadOnlyList<FretNumberViewModel> FretNumbers { get; private set; } = [];

    public IReadOnlyList<FretStringRowViewModel> Rows { get; private set; } = [];

    public Func<FretCellViewModel, Task>? OnActivate { get; set; }

    public bool UseDegrees => useDegrees;
    public bool IsEditable { get; private init; }

    public static FretboardViewModel Create(
        TuningEntity tuning,
        PitchClass rootPitch,
        bool flat,
        ScaleEntity? scale,
        bool degrees,
        IReadOnlySet<(int StringIndex, int Fret)> enabled,
        IReadOnlySet<(int StringIndex, int Fret)> neck,
        bool editable = false)
    {
        var board = new FretboardViewModel
        {
            useDegrees = degrees,
            IsEditable = editable,
            root = rootPitch,
            Flat = flat,
        };
        var inlays = tuning.InlayFrets.ToHashSet();
        var numbers = new List<FretNumberViewModel>(tuning.FretCount + 1);
        for (var fret = 0; fret <= tuning.FretCount; fret++)
            numbers.Add(new FretNumberViewModel(fret.ToString(), inlays.Contains(fret)));
        board.FretNumbers = board.numbers = numbers;

        var steps = scale?.Steps.Select(step => step.SemitoneOffset).ToArray() ?? [];
        var pitchClasses = Harmony.PitchClassSet(rootPitch, steps);
        var rows = new List<FretStringRowViewModel>();
        foreach (var guitarString in tuning.Strings.OrderBy(item => item.StringIndex))
        {
            var rowCells = new List<FretCellViewModel>();
            for (var fret = 0; fret <= tuning.FretCount; fret++)
            {
                var midi = guitarString.Midi + fret;
                var pitchClass = NoteSpelling.Wrap(midi);
                var degree = scale == null ? "" : Harmony.DegreeAt(rootPitch, pitchClass, scale) ?? "";
                var note = scale == null ? NoteSpelling.Name(pitchClass, flat) : Harmony.NoteAt(rootPitch, flat, scale, pitchClass);
                var key = (guitarString.StringIndex, fret);
                var onNeck = neck.Contains(key) || pitchClasses.Contains(pitchClass);
                var isRootPitch = scale != null && pitchClass == rootPitch.Value;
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
                    guitarString.StringId);
                cell.ApplyState(enabled.Contains(key), degrees);
                board.cells.Add(cell);
                rowCells.Add(cell);
            }

            rows.Add(new FretStringRowViewModel(guitarString.StringId, rowCells));
        }

        board.Rows = board.allRows = rows;
        return board;
    }

    public void SetLabelMode(bool degrees)
    {
        useDegrees = degrees;
        foreach (var cell in cells)
            cell.ApplyState(cell.IsInScale, degrees);
    }

    public void Refresh(ScaleEntity scale, IReadOnlySet<FretCell> enabled)
    {
        var pitchClasses = Harmony.PitchClassSet(root, scale.Steps.Select(step => step.SemitoneOffset).ToArray());
        foreach (var cell in cells)
        {
            cell.NoteLabel = Harmony.NoteAt(root, Flat, scale, cell.PitchClass);
            cell.SetScalePitch(pitchClasses.Contains(cell.PitchClass), Harmony.DegreeAt(root, cell.PitchClass, scale) ?? "");
            cell.ApplyState(enabled.Contains(new FretCell(cell.StringIndex, cell.Fret)), useDegrees);
        }
    }

    public void Highlight(int stringIndex, int fret, int? finger)
    {
        foreach (var cell in cells)
        {
            var active = cell.StringIndex == stringIndex && cell.Fret == fret;
            if (active && cell.CurrentFinger != finger)
            {
                cell.CurrentFinger = finger;
                cell.ApplyState(cell.IsInScale, useDegrees);
            }
            cell.IsActive = active;
        }
        if (zoom && !Rows[stringIndex].Cells.Any(c => c.Fret == fret)) SetZoom(true);
    }

    public void ClearHighlight()
    {
        foreach (var cell in cells)
            cell.IsActive = false;
    }

    public Task ActivateAsync(FretCellViewModel cell) =>
        OnActivate?.Invoke(cell) ?? Task.CompletedTask;
}
