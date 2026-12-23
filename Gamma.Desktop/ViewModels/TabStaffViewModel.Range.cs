using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class TabStaffViewModel
{
    private IReadOnlyList<ExercisePlan> ranges = [];
    private int rangeIndex;
    private int? anchor;
    private bool selecting;
    private bool fragment;

    public IReadOnlyDictionary<FretCell, int?> CellFingers { get; set; } = new Dictionary<FretCell, int?>();
    public Action? RangeChanged { get; set; }
    public Action? BeforeSelection { get; set; }
    public int Start { get; private set; }
    public bool Fragment => fragment;
    public bool Selecting => selecting;
    public IReadOnlyList<PlaybackNote> ActiveNotes { get; private set; } = [];
    public IReadOnlyList<string> RangeNames { get; private set; } = ["Вся партия"];
    public string FragmentLabel => selecting
        ? anchor == null ? "Выберите начало" : $"От {anchor + 1} · выберите конец"
        : fragment ? $"Снять {Start + 1}–{Start + ActiveNotes.Count}" : "Фрагмент";
    public string Warning => scale == null || root == null ? "" : IsCustom
        ? (Notes.Any(n => n.Degree == "") ? "Есть ноты вне гаммы." : "")
        : ExercisePlan.Check(generated, scale, root);

    public int RangeIndex
    {
        get => rangeIndex;
        set
        {
            if (IsCustom || value < 0 || value >= ranges.Count || value == rangeIndex) return;
            this.RaiseAndSetIfChanged(ref rangeIndex, value);
            ShowGenerated(ranges[value].Notes);
            RangeChanged?.Invoke();
        }
    }

    public void PrepareRanges(RunDirection direction)
    {
        if (IsCustom) return;
        ranges = ExercisePlan.Ranges(generated, direction);
        RangeNames = ranges.Select(r => r.Label).ToArray();
    }

    public void ToggleFragment()
    {
        if (fragment || selecting)
        {
            ResetRange();
            RangeChanged?.Invoke();
            return;
        }
        BeforeSelection?.Invoke();
        selecting = true;
        NotifyRange();
    }

    private Task ActivateAsync(int index)
    {
        if (!selecting) return Preview(Notes[index].Midi);
        if (anchor is int first)
            SelectFragment(first, index);
        else
        {
            anchor = index;
            Columns[index].InRange = true;
            NotifyRange();
        }
        return Task.CompletedTask;
    }

    public void SelectFragment(int first, int last)
    {
        if (Math.Min(first, last) < 0 || Math.Max(first, last) >= Notes.Count) return;
        CurrentIndex = -1;
        Start = Math.Min(first, last);
        ActiveNotes = Notes.Skip(Start).Take(Math.Abs(last - first) + 1).ToArray();
        selecting = false;
        fragment = true;
        anchor = null;
        for (int i = 0; i < Columns.Count; i++)
            Columns[i].InRange = i >= Start && i < Start + ActiveNotes.Count;
        NotifyRange();
        RangeChanged?.Invoke();
    }

    public void ResetRange()
    {
        CurrentIndex = -1;
        fragment = selecting = false;
        anchor = null;
        Start = 0;
        ActiveNotes = Notes;
        foreach (var column in Columns) column.InRange = false;
        NotifyRange();
    }

    private void NotifyRange()
    {
        if (root == null)
        {
            // A fragment starts on beat one, regardless of its original bar.
            for (int i = 0; i < Columns.Count; i++)
                Columns[i].BarStart = i > Start && i < Start + ActiveNotes.Count && (i - Start) % 8 == 0;
        }
        this.RaisePropertyChanged(nameof(Selecting));
        this.RaisePropertyChanged(nameof(FragmentLabel));
        this.RaisePropertyChanged(nameof(Progress));
        this.RaisePropertyChanged(nameof(Warning));
    }
}
