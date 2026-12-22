using System.Collections.ObjectModel;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class DegreeStepViewModel : ReactiveObject
{
    private static readonly string[][] DegreeAliases =
    [
        ["1"],
        ["b2", "#1"],
        ["2"],
        ["b3", "#2"],
        ["3"],
        ["4"],
        ["b5", "#4"],
        ["5"],
        ["#5", "b6"],
        ["6"],
        ["b7", "#6"],
        ["7"],
    ];

    private readonly RootEntity root;
    private int noteIndex;
    private string label;

    public DegreeStepViewModel(
        int semitoneOffset,
        string degreeLabel,
        RootEntity root,
        Action<DegreeStepViewModel> remove)
    {
        this.root = root;
        noteIndex = NoteSpelling.Wrap(semitoneOffset);
        label = degreeLabel;
        DegreeOptions = DegreeChoices.Contains(degreeLabel)
            ? DegreeChoices
            : [degreeLabel, .. DegreeChoices];
        RemoveCommand = ReactiveCommand.Create(() => remove(this));
    }

    public static IReadOnlyList<string> DegreeChoices { get; } = BuildDegreeChoices();

    public IReadOnlyList<string> NoteNames => Enumerable.Range(0, 12).Select(i =>
        NoteSpelling.Spell(root.PitchClass.Value, root.UseFlats, i, i == NoteIndex ? Label : null)).ToArray();

    public IReadOnlyList<string> DegreeOptions { get; }

    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }

    public int NoteIndex
    {
        get => noteIndex;
        set
        {
            if (value < 0 || value > 11 || value == noteIndex)
                return;

            var previous = noteIndex;
            noteIndex = value;
            this.RaisePropertyChanged(nameof(NoteIndex));
            if (IsAlias(previous, Label))
                Label = PreferredDegree(noteIndex, Label);
        }
    }

    public string Label
    {
        get => label;
        set
        {
            if (string.IsNullOrEmpty(value) || value == label) return;
            this.RaiseAndSetIfChanged(ref label, value);
            this.RaisePropertyChanged(nameof(NoteNames));
            this.RaisePropertyChanged(nameof(NoteIndex));
        }
    }

    public bool TryRead(out ScaleStepWrite step)
    {
        if ((uint)noteIndex < 12 && !string.IsNullOrWhiteSpace(Label))
        {
            step = new ScaleStepWrite(noteIndex, Label.Trim());
            return true;
        }

        step = new ScaleStepWrite(0, "");
        return false;
    }

    private static string PreferredDegree(int offset, string previousLabel)
    {
        var aliases = DegreeAliases[NoteSpelling.Wrap(offset)];
        if (previousLabel.Contains('#'))
        {
            foreach (var alias in aliases)
            {
                if (alias.Contains('#'))
                    return alias;
            }
        }

        if (previousLabel.Contains('b'))
        {
            foreach (var alias in aliases)
            {
                if (alias.Contains('b'))
                    return alias;
            }
        }

        return aliases[0];
    }

    private static bool IsAlias(int offset, string degreeLabel)
    {
        foreach (var alias in DegreeAliases[NoteSpelling.Wrap(offset)])
        {
            if (alias == degreeLabel)
                return true;
        }

        return false;
    }

    private static string[] BuildDegreeChoices()
    {
        var list = new List<string>();
        foreach (var group in DegreeAliases)
        {
            foreach (var alias in group)
            {
                if (!list.Contains(alias))
                    list.Add(alias);
            }
        }

        return [.. list];
    }
}

public sealed class FormulaViewModel : ViewModelBase
{
    private readonly RootEntity root;
    private readonly Action changed;

    public FormulaViewModel(ScaleEntity scale, RootEntity root, Action changed)
    {
        this.changed = changed;
        this.root = root;
        foreach (var step in scale.Steps)
            Add(step.SemitoneOffset, step.DegreeLabel);
        AddNoteCommand = ReactiveCommand.Create(() =>
        {
            var offset = Enumerable.Range(0, 12).FirstOrDefault(i => Degrees.All(d => d.NoteIndex != i), -1);
            if (offset >= 0)
            {
                Add(offset, NoteSpelling.DegreeLabels[offset]);
                changed();
            }
        });
    }

    public ObservableCollection<DegreeStepViewModel> Degrees { get; } = [];
    public ReactiveCommand<Unit, Unit> AddNoteCommand { get; }

    private void Add(int offset, string label)
    {
        var row = new DegreeStepViewModel(offset, label, root, step =>
        {
            if (Degrees.Count > 1 && Degrees.Remove(step))
                changed();
        });
        row.PropertyChanged += (_, _) => changed();
        Degrees.Add(row);
    }

    public bool TryReadSteps(out IReadOnlyList<ScaleStepWrite> steps, out string error)
    {
        if (Degrees.Count == 0)
        {
            steps = [];
            error = "Нужна хотя бы одна нота.";
            return false;
        }

        var list = new List<ScaleStepWrite>(Degrees.Count);
        var seen = new HashSet<int>();
        foreach (var degree in Degrees)
        {
            if (!degree.TryRead(out var step))
            {
                steps = [];
                error = "У каждой ноты нужна ступень.";
                return false;
            }

            var offset = NoteSpelling.Wrap(step.SemitoneOffset);
            if (!NoteSpelling.Matches(step.DegreeLabel, offset))
            {
                steps = [];
                error = $"Строка {list.Count + 1}. Ступень {step.DegreeLabel} не соответствует выбранной ноте.";
                return false;
            }
            if (!seen.Add(offset))
            {
                steps = [];
                error = "Одна и та же нота не может входить в гамму дважды.";
                return false;
            }

            list.Add(new ScaleStepWrite(offset, step.DegreeLabel));
        }

        list.Sort(static (left, right) => left.SemitoneOffset.CompareTo(right.SemitoneOffset));
        steps = list;
        error = "";
        return true;
    }
}
