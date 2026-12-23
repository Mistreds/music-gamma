using System.Collections.ObjectModel;
using System.Globalization;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class TabStepEditViewModel : ReactiveObject
{
    private readonly TabStaffViewModel owner;
    private int index;
    private int stringIndex;
    private string fretText;

    public TabStepEditViewModel(
        TabStaffViewModel owner,
        int index,
        int stringIndex,
        int fret,
        string? duration,
        int? finger,
        string degree,
        IReadOnlyList<string> stringNames)
    {
        this.owner = owner;
        this.index = index;
        this.stringIndex = stringIndex;
        fretText = fret.ToString(CultureInfo.InvariantCulture);
        Duration = duration;
        fingerIndex = finger ?? 0;
        Degree = degree;
        StringNames = stringNames;
        MoveLeftCommand = ReactiveCommand.Create(() => this.owner.Move(this, -1));
        MoveRightCommand = ReactiveCommand.Create(() => this.owner.Move(this, 1));
        RemoveCommand = ReactiveCommand.Create(() => this.owner.Remove(this));
    }

    private int fingerIndex;
    public IReadOnlyList<string> Fingers { get; } = ["Авто", "1", "2", "3", "4"];
    public int FingerIndex
    {
        get => fingerIndex;
        set
        {
            if (value is < 0 or > 4 || value == fingerIndex) return;
            this.RaiseAndSetIfChanged(ref fingerIndex, value);
            owner.Edit();
        }
    }

    public string? Duration { get; }

    public string Degree { get; set; }

    public IReadOnlyList<string> StringNames { get; }

    public ReactiveCommand<Unit, Unit> MoveLeftCommand { get; }

    public ReactiveCommand<Unit, Unit> MoveRightCommand { get; }

    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }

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
        set
        {
            if (value == stringIndex || value < 0 || value >= StringNames.Count)
                return;
            this.RaiseAndSetIfChanged(ref stringIndex, value);
            owner.Edit();
        }
    }

    public string FretText
    {
        get => fretText;
        set
        {
            if (value == fretText)
                return;
            this.RaiseAndSetIfChanged(ref fretText, value);
            owner.Edit();
        }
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

public sealed class TabColumnViewModel(PlaybackNote note, Func<Task> activate) : ReactiveObject
{
    private bool current;
    private bool selected;
    private bool barStart;
    private string result = "";
    public string Finger => note.Fret == 0 ? "0" : note.FingerText;
    public string Annotation => Finger + note.Stroke;
    public bool HasStroke => note.Stroke.Length > 0;
    public bool BarStart { get => barStart; set => this.RaiseAndSetIfChanged(ref barStart, value); }
    public string Result
    {
        get => result;
        set
        {
            this.RaiseAndSetIfChanged(ref result, value);
            this.RaisePropertyChanged(nameof(Hint));
        }
    }

    private string Description => Result switch
    {
        "✓" => " · верно", "×" => " · ошибка в ноте", "–" => " · пропуск",
        "‹" => " · рано", "›" => " · поздно", "+" => " · лишняя нота", "?" => " · без оценки",
        _ => ""
    };
    public bool InRange { get => selected; set => this.RaiseAndSetIfChanged(ref selected, value); }
    public int StringIndex => note.StringIndex;
    public string Label => note.Fret.ToString(CultureInfo.InvariantCulture);
    private string FingerHint => note.Fret == 0 ? "открытая" : $"палец {Finger}";
    private string DegreeHint => HasStroke ? "" : (note.Degree.Length > 0 ? note.Degree : "вне гаммы") + " · ";
    public string Hint => $"{note.Pitch} · {DegreeHint}" +
        $"{note.StringIndex + 1}-я струна · лад {note.Fret} · {FingerHint} {note.Movement}{Description}";
    public ReactiveCommand<Unit, Unit> Play { get; } = ReactiveCommand.CreateFromTask(activate);
    public bool IsCurrent
    {
        get => current;
        set => this.RaiseAndSetIfChanged(ref current, value);
    }
}

public sealed partial class TabStaffViewModel : ViewModelBase
{
    private readonly TuningEntity tuning;
    private readonly RootEntity? root;
    private readonly IReadOnlyList<string> strings;
    private readonly Action? changed;
    private ScaleEntity? scale;
    private IReadOnlyList<TabEvent> generated = [];
    private bool custom;
    private string error = "";
    private int currentIndex = -1;
    private IReadOnlyList<PlaybackNote> notes = [];

    public TabStaffViewModel(TuningEntity tuning, RootEntity root, ScaleEntity scale, Func<int, Task> preview,
        Action? changed = null) : this(tuning, preview)
    {
        this.root = root;
        this.scale = scale;
        this.changed = changed;
    }

    public TabStaffViewModel(TuningEntity tuning, IReadOnlyList<PlaybackNote> drill, Func<int, Task> preview)
        : this(tuning, preview)
    {
        Notes = drill;
    }

    private TabStaffViewModel(TuningEntity tuning, Func<int, Task> preview)
    {
        this.tuning = tuning;
        Preview = preview;
        strings = tuning.Strings.OrderBy(s => s.StringIndex).Select(s => s.StringId).ToArray();
        AddStepCommand = ReactiveCommand.Create(Add);
        ClearCommand = ReactiveCommand.Create(() =>
        {
            ShowGenerated(generated);
            IsEdited = true;
            changed?.Invoke();
        });
    }

    public ObservableCollection<TabStepEditViewModel> Steps { get; } = [];
    public IReadOnlyList<string> Strings => strings;
    public Func<int, Task> Preview { get; }
    public ReactiveCommand<Unit, Unit> AddStepCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearCommand { get; }
    public bool IsEdited { get; private set; }
    public IReadOnlyList<TabColumnViewModel> Columns { get; private set; } = [];
    public double StaffWidth => Columns.Count * (root == null ? 31 : 30);
    public bool HasSteps => Notes.Count != 0;
    public bool HasRanges => root != null && !IsCustom;
    public string SourceLabel => root == null ? "Палец и штрих ↓↑" : IsCustom ? "Своя табулатура" : "Авто";
    public string Progress => CurrentIndex < 0 ? $"Нот в проходе · {ActiveNotes.Count}" : $"Нота {CurrentIndex - Start + 1} из {ActiveNotes.Count}";
    public string Error
    {
        get => error;
        private set => this.RaiseAndSetIfChanged(ref error, value);
    }
    public bool IsCustom
    {
        get => custom;
        private set
        {
            this.RaiseAndSetIfChanged(ref custom, value);
            this.RaisePropertyChanged(nameof(SourceLabel));
            this.RaisePropertyChanged(nameof(HasRanges));
        }
    }

    public int CurrentIndex
    {
        get => currentIndex;
        set
        {
            if ((uint)currentIndex < (uint)Columns.Count)
                Columns[currentIndex].IsCurrent = false;
            this.RaiseAndSetIfChanged(ref currentIndex, value);
            if ((uint)value < (uint)Columns.Count)
                Columns[value].IsCurrent = true;
            this.RaisePropertyChanged(nameof(Progress));
        }
    }

    public IReadOnlyList<PlaybackNote> Notes
    {
        get => notes;
        private set
        {
            this.RaiseAndSetIfChanged(ref notes, value);
            Columns = value.Select((note, i) => new TabColumnViewModel(note, () => ActivateAsync(i))).ToArray();
            ResetRange();
            this.RaisePropertyChanged(nameof(Columns));
            this.RaisePropertyChanged(nameof(StaffWidth));
            this.RaisePropertyChanged(nameof(HasSteps));
            this.RaisePropertyChanged(nameof(Progress));
        }
    }

    public void ShowGenerated(IReadOnlyList<TabEvent> events)
    {
        generated = events;
        IsCustom = false;
        Steps.Clear();
        foreach (var note in events)
            AddRow(note.StringIndex, note.Fret, null);
        Publish();
    }

    public void ShowCustom(IReadOnlyList<CustomTabStepEntity> steps)
    {
        IsCustom = true;
        Steps.Clear();
        foreach (var step in steps.OrderBy(s => s.StepOrder))
            AddRow(step.StringIndex, step.Fret, step.Duration, step.Finger);
        Publish();
    }

    public void Refresh(ScaleEntity updated, IReadOnlyList<TabEvent> events)
    {
        scale = updated;
        generated = events;
        if (IsCustom)
            Publish();
        else
            ShowGenerated(events);
    }

    public void Move(TabStepEditViewModel step, int delta)
    {
        var next = step.Index + delta;
        if (next < 0 || next >= Steps.Count)
            return;
        Steps.Move(step.Index, next);
        Edit();
    }

    public void Remove(TabStepEditViewModel step)
    {
        Steps.Remove(step);
        var empty = Steps.Count == 0;
        if (empty)
            ShowGenerated(generated);
        Edit(asCustom: !empty);
    }

    public void Edit(bool asCustom = true)
    {
        IsEdited = true;
        IsCustom = asCustom;
        Publish();
        changed?.Invoke();
    }

    public IReadOnlyList<CustomTabStepWrite> ReadSteps()
    {
        if (!IsCustom)
            return [];
        if (Error.Length > 0)
            throw new InvalidOperationException(Error);
        return Steps.Select((s, i) => new CustomTabStepWrite(i, s.StringIndex, Notes[i].Fret, s.Duration, Notes[i].Fret == 0 || s.FingerIndex == 0 ? null : s.FingerIndex)).ToArray();
    }

    private void Add()
    {
        var last = Steps.LastOrDefault();
        var fret = last is not null && last.TryReadFret(tuning.FretCount, out var value) ? value : 0;
        AddRow(last?.StringIndex ?? 0, fret, null);
        Edit();
    }

    private void AddRow(int stringIndex, int fret, string? duration, int? finger = null) =>
        Steps.Add(new TabStepEditViewModel(this, Steps.Count, stringIndex, fret, duration, finger, "", strings));

    private void Publish()
    {
        if (root == null || scale == null) return;
        CurrentIndex = -1;
        for (var i = 0; i < Steps.Count; i++)
            Steps[i].Index = i;
        var list = new List<PlaybackNote>(Steps.Count);
        for (var i = 0; i < Steps.Count; i++)
        {
            var step = Steps[i];
            var open = tuning.Strings.FirstOrDefault(s => s.StringIndex == step.StringIndex);
            if (open is null || !step.TryReadFret(tuning.FretCount, out var fret))
            {
                Error = $"Шаг {i + 1}. Укажите струну и лад от 0 до {tuning.FretCount}.";
                Notes = [];
                return;
            }
            var midi = open.Midi + fret;
            var pitch = NoteSpelling.Wrap(midi);
            step.Degree = Harmony.DegreeAt(root.PitchClass, pitch, scale) ?? "";
            list.Add(new PlaybackNote(step.StringIndex, fret, midi, Harmony.NoteAt(root.PitchClass, root.UseFlats, scale, pitch), step.Degree));
        }

        Error = "";
        var hints = FingeringPlanner.Plan(list.Select((n, i) => (n.StringIndex, n.Fret,
            Steps[i].FingerIndex > 0 ? (int?)Steps[i].FingerIndex : CellFingers.GetValueOrDefault(new(n.StringIndex, n.Fret)))).ToArray());
        Notes = list.Select((n, i) => n with { Finger = hints[i].Finger, Movement = hints[i].Movement }).ToArray();
    }
}
