using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class ChordOption(string label, string description, IReadOnlyList<GuitarChord> chords,
    Action<ChordOption> toggle, Action<GuitarChord>? show = null) : ViewModelBase
{
    private int count;
    private ReactiveCommand<Unit, Unit>? command, rowCommand;
    public string Label => label;
    public string Description => description;
    public IReadOnlyList<GuitarChord> Chords => chords;
    public ReactiveCommand<Unit, Unit> ToggleCommand => command ??= ReactiveCommand.Create(() => toggle(this));
    public ReactiveCommand<Unit, Unit> RowCommand => show == null ? ToggleCommand :
        rowCommand ??= ReactiveCommand.Create(() => show(Chords[0]));
    public string ToggleLabel => (Selected ? "Убрать из набора " : "Добавить в набор ") + Label;
    public bool Selected => count == Chords.Count;
    public bool Partial => count > 0 && !Selected;
    public bool HasDescription => Description.Length != 0;
    public string Summary => HasDescription ? ChordTrainerViewModel.LevelName(Chords[0].Level) :
        Partial ? $"{count}/{Chords.Count}" : Chords.Count.ToString();

    public void Update(HashSet<string> selected)
    {
        int next = Chords.Count(c => selected.Contains(c.Symbol));
        if (count == next) return;
        count = next;
        this.RaisePropertyChanged(nameof(Selected));
        this.RaisePropertyChanged(nameof(ToggleLabel));
        this.RaisePropertyChanged(nameof(Partial));
        this.RaisePropertyChanged(nameof(Summary));
    }
}

public sealed class ChordSelectionViewModel : ViewModelBase
{
    private readonly HashSet<string> selected = [];
    private readonly ChordOption[] individual;
    private ChordOption[] categories = [];
    private int level, groupIndex;
    private bool manual, selectedOnly;
    private string search = "";

    public ChordSelectionViewModel()
    {
        individual = ChordCatalog.All.Select(c => new ChordOption(c.Symbol, c.Name, [c], Toggle,
            chord => ShowRequested?.Invoke(chord))).ToArray();
        TabCommand = ReactiveCommand.Create<string>(tab =>
        {
            this.RaiseAndSetIfChanged(ref manual, tab == "individual", nameof(Manual));
            RefreshList();
        });
        AllCommand = ReactiveCommand.Create(() =>
        {
            selected.UnionWith(Options.SelectMany(o => o.Chords).Select(c => c.Symbol));
            Apply();
        });
        ClearCommand = ReactiveCommand.Create(() =>
        {
            selected.Clear();
            if (SelectedOnly) SelectedOnly = false;
            Apply();
        });
        Restore(ChordCatalog.All.Where(c => c.Group == ChordGroup.Basic).Select(c => c.Symbol), 0);
    }

    public event Action<GuitarChord?>? SelectionChanged;
    public event Action<GuitarChord>? ShowRequested;
    public ReactiveCommand<string, Unit> TabCommand { get; }
    public ReactiveCommand<Unit, Unit> AllCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearCommand { get; }
    public IReadOnlyList<string> Levels { get; } = ["Любая сложность", "Лёгкие", "Средние", "Сложные"];
    public IReadOnlyList<string> Groups { get; } = ["Все категории", .. Enum.GetValues<ChordGroup>().Select(GroupName)];
    public IReadOnlyList<ChordOption> Options { get; private set; } = [];
    public IReadOnlyList<GuitarChord> Active { get; private set; } = [];
    public IEnumerable<string> Symbols => selected;
    public bool Empty => Options.Count == 0;
    public bool Manual => manual;
    public string Summary => Active.Count == selected.Count ? $"Выбрано  {selected.Count}" :
        $"В игре  {Active.Count}  из  {selected.Count}";

    public int Level
    {
        get => level;
        set
        {
            if (value == level || (uint)value >= Levels.Count) return;
            this.RaiseAndSetIfChanged(ref level, value);
            BuildCategories();
            Apply(rebuild: true);
        }
    }

    public int GroupIndex
    {
        get => groupIndex;
        set
        {
            if (value == groupIndex || (uint)value >= Groups.Count) return;
            this.RaiseAndSetIfChanged(ref groupIndex, value);
            RefreshList();
        }
    }

    public string Search
    {
        get => search;
        set
        {
            this.RaiseAndSetIfChanged(ref search, value ?? "");
            RefreshList();
        }
    }

    public bool SelectedOnly
    {
        get => selectedOnly;
        set
        {
            this.RaiseAndSetIfChanged(ref selectedOnly, value);
            RefreshList();
        }
    }

    public void Restore(IEnumerable<string> symbols, int difficulty)
    {
        selected.Clear();
        selected.UnionWith(symbols);
        selected.IntersectWith(ChordCatalog.All.Select(c => c.Symbol));
        level = (uint)difficulty < Levels.Count ? difficulty : 0;
        this.RaisePropertyChanged(nameof(Level));
        BuildCategories();
        Apply(rebuild: true);
    }

    private static string GroupName(ChordGroup group) => group switch
    {
        ChordGroup.Basic => "Базовые",
        ChordGroup.Barre => "Мажор и минор с баррэ",
        ChordGroup.Power => "Пауэр-аккорды",
        ChordGroup.Seventh => "Септаккорды",
        ChordGroup.Suspended => "С задержанием · sus",
        ChordGroup.Added => "С добавленной нотой · add",
        ChordGroup.Sixth => "С секстой · 6, 6/9",
        ChordGroup.Diminished => "Уменьшённые и увеличенные",
        ChordGroup.Extended => "Расширенные · 9, 11, 13",
        ChordGroup.Altered => "Альтерированные",
        ChordGroup.Inversion => "Обращения",
        _ => throw new ArgumentOutOfRangeException(nameof(group))
    };

    private bool Fits(GuitarChord chord) => level == 0 || (int)chord.Level == level;

    private void BuildCategories() =>
        categories = ChordCatalog.All.Where(Fits).GroupBy(c => c.Group).OrderBy(g => g.Key)
            .Select(g => new ChordOption(GroupName(g.Key), "", g.ToArray(), Toggle)).ToArray();

    private void Toggle(ChordOption option)
    {
        var first = Manual && !option.Selected ? option.Chords[0] : null;
        if (option.Selected) selected.ExceptWith(option.Chords.Select(c => c.Symbol));
        else selected.UnionWith(option.Chords.Select(c => c.Symbol));
        Apply(first: first);
    }

    private void Apply(bool rebuild = false, GuitarChord? first = null)
    {
        Active = ChordCatalog.All.Where(c => selected.Contains(c.Symbol) && Fits(c)).ToArray();
        foreach (var group in categories) group.Update(selected);
        foreach (var item in individual) item.Update(selected);
        if (rebuild || (Manual && SelectedOnly)) RefreshList();
        this.RaisePropertyChanged(nameof(Summary));
        SelectionChanged?.Invoke(first);
    }

    private void RefreshList()
    {
        Options = Manual
            ? individual.Where(o => Fits(o.Chords[0]) && (!SelectedOnly || o.Selected) &&
                (GroupIndex == 0 || (int)o.Chords[0].Group == GroupIndex - 1) && o.Chords[0].Matches(search))
                .OrderByDescending(o => o.Label.Equals(search.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray()
            : categories;
        this.RaisePropertyChanged(nameof(Options));
        this.RaisePropertyChanged(nameof(Empty));
    }
}
