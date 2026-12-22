using System.Collections.ObjectModel;
using System.Globalization;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class TabCellViewModel : ReactiveObject
{
    private bool isRoot;
    private bool isCurrent;

    public TabCellViewModel(string text, bool hasNote, bool isRoot, int midi, Func<int, Task>? play)
    {
        Text = text;
        HasNote = hasNote;
        this.isRoot = isRoot;
        Midi = midi;
        if (hasNote && play is not null)
            PlayCommand = ReactiveCommand.CreateFromTask(() => play(midi));
    }

    public string Text { get; }

    public bool HasNote { get; }

    public int Midi { get; }

    public ReactiveCommand<Unit, Unit>? PlayCommand { get; }

    public bool IsRoot
    {
        get => isRoot;
        set => this.RaiseAndSetIfChanged(ref isRoot, value);
    }

    public bool IsCurrent
    {
        get => isCurrent;
        set => this.RaiseAndSetIfChanged(ref isCurrent, value);
    }
}

public sealed class TabLineViewModel
{
    public TabLineViewModel(string label, IReadOnlyList<TabCellViewModel> cells)
    {
        Label = label;
        Cells = cells;
    }

    public string Label { get; }

    public IReadOnlyList<TabCellViewModel> Cells { get; }
}

public sealed class TabStepEditViewModel : ReactiveObject
{
    private readonly TabStaffViewModel owner;
    private int index;
    private int stringIndex;
    private string fretText;

    public TabStepEditViewModel(
        TabStaffViewModel owner,
        int index,
        long? stepId,
        int stringIndex,
        int fret,
        string? duration,
        string degree,
        IReadOnlyList<string> stringNames)
    {
        this.owner = owner;
        this.index = index;
        StepId = stepId;
        this.stringIndex = stringIndex;
        fretText = fret.ToString(CultureInfo.InvariantCulture);
        Duration = duration;
        Degree = degree;
        StringNames = stringNames;
        MoveLeftCommand = ReactiveCommand.CreateFromTask(() => this.owner.MoveAsync(this, -1));
        MoveRightCommand = ReactiveCommand.CreateFromTask(() => this.owner.MoveAsync(this, 1));
        RemoveCommand = ReactiveCommand.CreateFromTask(() => this.owner.RemoveAsync(this));
        CommitCommand = ReactiveCommand.CreateFromTask(() => this.owner.CommitStepAsync(this));
    }

    public long? StepId { get; set; }

    public string? Duration { get; }

    public string Degree { get; set; }

    public IReadOnlyList<string> StringNames { get; }

    public ReactiveCommand<Unit, Unit> MoveLeftCommand { get; }

    public ReactiveCommand<Unit, Unit> MoveRightCommand { get; }

    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }

    public ReactiveCommand<Unit, Unit> CommitCommand { get; }

    public int Index
    {
        get => index;
        set
        {
            this.RaiseAndSetIfChanged(ref index, value);
            this.RaisePropertyChanged(nameof(Title));
        }
    }

    public string Title => $"Шаг {Index + 1}";

    public int StringIndex
    {
        get => stringIndex;
        set => this.RaiseAndSetIfChanged(ref stringIndex, value);
    }

    public string FretText
    {
        get => fretText;
        set => this.RaiseAndSetIfChanged(ref fretText, value);
    }

    public bool TryReadFret(int fretCount, out int fret)
    {
        if (int.TryParse(FretText, NumberStyles.Integer, CultureInfo.InvariantCulture, out fret)
            && fret >= 0
            && fret <= fretCount)
            return true;

        fret = 0;
        return false;
    }
}

public sealed class TabStaffViewModel : ViewModelBase
{
    private readonly Func<int, Task> preview;
    private readonly int fretCount;
    private readonly Dictionary<int, int> openMidi;
    private readonly IReadOnlyList<string> stringNames;
    private readonly IReadOnlyList<(int StringIndex, string Label)> stringRows;
    private PitchClass root;
    private bool flat;
    private ScaleEntity scale;
    private bool isCustom;
    private bool isEditMode;
    private bool hasSteps;
    private int currentIndex = -1;
    private string statusMessage = "";
    private string sourceLabel = "Авто";
    private IReadOnlyList<PlaybackNote> notes = [];

    public TabStaffViewModel(
        TuningEntity tuning,
        PitchClass rootPitch,
        bool useFlats,
        ScaleEntity scaleEntity,
        Func<int, Task> previewNote)
    {
        preview = previewNote;
        fretCount = tuning.FretCount;
        root = rootPitch;
        flat = useFlats;
        scale = scaleEntity;
        var ordered = tuning.Strings.OrderBy(item => item.StringIndex).ToArray();
        openMidi = ordered.ToDictionary(item => item.StringIndex, item => item.Midi);
        stringNames = ordered.Select(item => item.StringId).ToArray();
        stringRows = ordered.Select(item => (item.StringIndex, item.StringId)).ToArray();
        var canClear = this.WhenAnyValue(x => x.IsCustom);
        AddStepCommand = ReactiveCommand.CreateFromTask(AddStepAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(() => SaveAllAsync());
        ClearCommand = ReactiveCommand.CreateFromTask(ClearAsync, canClear);
    }

    public ObservableCollection<TabLineViewModel> Lines { get; } = [];

    public ObservableCollection<TabStepEditViewModel> Steps { get; } = [];

    public Func<IReadOnlyList<CustomTabStepWrite>, CancellationToken, Task<CustomTabSequenceEntity>>? SaveAll { get; set; }

    public Func<TabStepEditViewModel, CancellationToken, Task>? UpdateStep { get; set; }

    public Func<CancellationToken, Task<IReadOnlyList<TabEvent>>>? LoadGenerated { get; set; }

    public ReactiveCommand<Unit, Unit> AddStepCommand { get; }

    public ReactiveCommand<Unit, Unit> SaveCommand { get; }

    public ReactiveCommand<Unit, Unit> ClearCommand { get; }

    public int FretCount => fretCount;

    public bool IsCustom
    {
        get => isCustom;
        private set => this.RaiseAndSetIfChanged(ref isCustom, value);
    }

    public bool IsEditMode
    {
        get => isEditMode;
        set => this.RaiseAndSetIfChanged(ref isEditMode, value);
    }

    public bool HasSteps
    {
        get => hasSteps;
        private set => this.RaiseAndSetIfChanged(ref hasSteps, value);
    }

    public string SourceLabel
    {
        get => sourceLabel;
        private set => this.RaiseAndSetIfChanged(ref sourceLabel, value);
    }

    public string StatusMessage
    {
        get => statusMessage;
        set => this.RaiseAndSetIfChanged(ref statusMessage, value);
    }

    public IReadOnlyList<PlaybackNote> Notes
    {
        get => notes;
        private set => this.RaiseAndSetIfChanged(ref notes, value);
    }

    public void ShowGenerated(IReadOnlyList<TabEvent> events)
    {
        IsCustom = false;
        SourceLabel = "Авто";
        Replace(events.Select(ev => (ev.StringIndex, ev.Fret, (long?)null, ev.Degree, (string?)null)).ToArray());
    }

    public void ShowCustom(IReadOnlyList<CustomTabStepEntity> steps)
    {
        IsCustom = steps.Count > 0;
        SourceLabel = IsCustom ? "Свой таб" : "Авто";
        Replace(steps
            .OrderBy(step => step.StepOrder)
            .Select(step =>
            {
                var degree = DegreeOf(step.StringIndex, step.Fret);
                return (step.StringIndex, step.Fret, (long?)step.Id, degree, step.Duration);
            })
            .ToArray());
    }

    public void SetCurrentIndex(int index)
    {
        currentIndex = index;
        foreach (var line in Lines)
        {
            for (var i = 0; i < line.Cells.Count; i++)
                line.Cells[i].IsCurrent = i == index && line.Cells[i].HasNote;
        }
    }

    public void RefreshDegrees(ScaleEntity updated)
    {
        scale = updated;
        foreach (var step in Steps)
            step.Degree = DegreeOf(step.StringIndex, ReadFretOrZero(step));
        ApplyRootFlags();
    }

    public async Task MoveAsync(TabStepEditViewModel step, int delta)
    {
        var next = step.Index + delta;
        if (next < 0 || next >= Steps.Count)
            return;

        Steps.Move(step.Index, next);
        Renumber();
        RebuildLines();
        await SaveAllAsync().ConfigureAwait(true);
    }

    public async Task RemoveAsync(TabStepEditViewModel step)
    {
        Steps.Remove(step);
        Renumber();
        RebuildLines();
        PublishNotes();
        await SaveAllAsync().ConfigureAwait(true);
    }

    public async Task CommitStepAsync(TabStepEditViewModel step)
    {
        if (!step.TryReadFret(fretCount, out _))
        {
            StatusMessage = $"Лад должен быть от 0 до {fretCount}.";
            return;
        }

        step.Degree = DegreeOf(step.StringIndex, ReadFretOrZero(step));
        RebuildLines();
        PublishNotes();
        try
        {
            if (step.StepId is not null && UpdateStep is not null)
            {
                await UpdateStep(step, CancellationToken.None).ConfigureAwait(true);
                StatusMessage = "Шаг таба записан в базу.";
                return;
            }

            await SaveAllAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = "Не удалось записать шаг таба. " + ex.Message;
        }
    }

    private async Task AddStepAsync()
    {
        var last = Steps.Count > 0 ? Steps[^1] : null;
        var fret = last is not null && last.TryReadFret(fretCount, out var parsed) ? parsed : 0;
        var stringIndex = last?.StringIndex ?? 0;
        Steps.Add(new TabStepEditViewModel(this, Steps.Count, null, stringIndex, fret, null, DegreeOf(stringIndex, fret), stringNames));
        Renumber();
        RebuildLines();
        PublishNotes();
        await SaveAllAsync().ConfigureAwait(true);
    }

    private async Task SaveAllAsync()
    {
        if (SaveAll is null)
            return;

        try
        {
            var writes = new List<CustomTabStepWrite>(Steps.Count);
            for (var i = 0; i < Steps.Count; i++)
            {
                var step = Steps[i];
                if (!step.TryReadFret(fretCount, out var fret))
                {
                    StatusMessage = $"Лад должен быть от 0 до {fretCount}.";
                    return;
                }

                writes.Add(new CustomTabStepWrite(i, step.StringIndex, fret, step.Duration));
            }

            var saved = await SaveAll(writes, CancellationToken.None).ConfigureAwait(true);
            if (saved.Steps.Count == 0)
            {
                if (LoadGenerated is not null)
                    ShowGenerated(await LoadGenerated(CancellationToken.None).ConfigureAwait(true));
                StatusMessage = "Свой таб сброшен. Показан автоматический прогон.";
                return;
            }

            IsCustom = true;
            SourceLabel = "Свой таб";
            for (var i = 0; i < Steps.Count && i < saved.Steps.Count; i++)
                Steps[i].StepId = saved.Steps[i].Id;
            StatusMessage = "Таб записан в базу.";
        }
        catch (Exception ex)
        {
            StatusMessage = "Не удалось сохранить таб. " + ex.Message;
        }
    }

    private async Task ClearAsync()
    {
        if (SaveAll is null || LoadGenerated is null)
            return;

        try
        {
            await SaveAll([], CancellationToken.None).ConfigureAwait(true);
            var generated = await LoadGenerated(CancellationToken.None).ConfigureAwait(true);
            ShowGenerated(generated);
            StatusMessage = "Свой таб сброшен. Показан автоматический прогон.";
        }
        catch (Exception ex)
        {
            StatusMessage = "Не удалось сбросить таб. " + ex.Message;
        }
    }

    private void Replace(IReadOnlyList<(int StringIndex, int Fret, long? Id, string Degree, string? Duration)> rows)
    {
        Steps.Clear();
        foreach (var row in rows)
        {
            Steps.Add(new TabStepEditViewModel(
                this,
                Steps.Count,
                row.Id,
                row.StringIndex,
                row.Fret,
                row.Duration,
                row.Degree,
                stringNames));
        }

        RebuildLines();
        PublishNotes();
    }

    private void RebuildLines()
    {
        Lines.Clear();
        foreach (var (stringIndex, label) in stringRows)
        {
            var cells = new List<TabCellViewModel>(Steps.Count);
            foreach (var step in Steps)
            {
                var on = step.StringIndex == stringIndex;
                var fret = ReadFretOrZero(step);
                var midi = MidiOf(step.StringIndex, fret);
                cells.Add(new TabCellViewModel(
                    on ? fret.ToString(CultureInfo.InvariantCulture) : "—",
                    on,
                    on && step.Degree == "1",
                    midi,
                    on ? preview : null));
            }

            Lines.Add(new TabLineViewModel(label, cells));
        }

        HasSteps = Steps.Count > 0;
        SetCurrentIndex(currentIndex);
    }

    private void ApplyRootFlags()
    {
        for (var column = 0; column < Steps.Count; column++)
        {
            var degree = Steps[column].Degree;
            foreach (var line in Lines)
            {
                if (column >= line.Cells.Count)
                    continue;
                var cell = line.Cells[column];
                if (cell.HasNote)
                    cell.IsRoot = degree == "1";
            }
        }
    }

    private void PublishNotes()
    {
        var list = new List<PlaybackNote>(Steps.Count);
        foreach (var step in Steps)
        {
            var fret = ReadFretOrZero(step);
            var midi = MidiOf(step.StringIndex, fret);
            var name = NoteSpelling.Name(NoteSpelling.Wrap(midi), flat);
            list.Add(new PlaybackNote(step.StringIndex, fret, midi, name, step.Degree));
        }

        Notes = list;
    }

    private void Renumber()
    {
        for (var i = 0; i < Steps.Count; i++)
            Steps[i].Index = i;
    }

    private string DegreeOf(int stringIndex, int fret)
    {
        if (!openMidi.TryGetValue(stringIndex, out var open))
            return "";
        return Harmony.DegreeAt(root, NoteSpelling.Wrap(open + fret), scale) ?? "";
    }

    private int MidiOf(int stringIndex, int fret) =>
        openMidi.TryGetValue(stringIndex, out var open) ? open + fret : fret;

    private int ReadFretOrZero(TabStepEditViewModel step) =>
        step.TryReadFret(fretCount, out var fret) ? fret : 0;
}
