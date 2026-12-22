using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class CatalogViewModel : ViewModelBase
{
    private IReadOnlyList<ScaleEntity> scales = [];
    private IReadOnlyList<IntervalNameEntity> intervals = [];
    private IReadOnlyList<LessonEntity> lessons = [];
    private TuningEntity? tuning;
    private string category = "";
    private string rootId = "";
    private string scaleId = "minor-pentatonic";
    private KnowledgeViewModel? card;
    private TheoryEditorViewModel? theory;
    private IReadOnlyList<SelectableItem> items = [];

    public IReadOnlyList<RootEntity> Roots { get; private set; } = [];
    public IReadOnlyList<PositionEntity> Positions { get; private set; } = [];
    public IReadOnlyList<string> RootNames { get; private set; } = [];
    public IReadOnlyList<string> PositionNames { get; private set; } = [];
    public IReadOnlyList<string> Categories { get; private set; } = [];
    public NoteAtlasViewModel? Atlas { get; private set; }
    public ScaleEntity Scale(string id) => scales.First(s => s.Id == id);

    public void ShowExercise(WorkspaceRequest request)
    {
        Category = Categories[0];
        RootId = request.Root.Id;
        Select(Scales.First(s => s.Id == request.ScaleId));
    }

    public string ScaleId => scaleId;
    public RootEntity Root => Roots.First(r => r.Id == RootId);

    public IReadOnlyList<SelectableItem> Scales
    {
        get => items;
        private set => this.RaiseAndSetIfChanged(ref items, value);
    }

    public KnowledgeViewModel? Card
    {
        get => card;
        private set => this.RaiseAndSetIfChanged(ref card, value);
    }

    public TheoryEditorViewModel? Theory
    {
        get => theory;
        private set => this.RaiseAndSetIfChanged(ref theory, value);
    }

    public string Category
    {
        get => category;
        set
        {
            if (value is null || value == category || !Categories.Contains(value))
                return;
            this.RaiseAndSetIfChanged(ref category, value);
            RebuildList();
        }
    }

    public string RootId
    {
        get => rootId;
        set
        {
            if (value is null || value == rootId || !RootNames.Contains(value))
                return;
            this.RaiseAndSetIfChanged(ref rootId, value);
            ShowCard();
        }
    }

    private IReadOnlyList<ScaleCategoryEntity> groups = [];

    public void Load(IReadOnlyList<RootEntity> roots, IReadOnlyList<ScaleCategoryEntity> categories,
        IReadOnlyList<ScaleEntity> scaleRows, IReadOnlyList<PositionEntity> positions, TuningEntity defaultTuning,
        IReadOnlyList<IntervalNameEntity> intervalRows, IReadOnlyList<LessonEntity> lessonRows)
    {
        Roots = roots;
        Positions = positions;
        RootNames = roots.Select(r => r.Id).ToArray();
        PositionNames = positions.Select(p => p.NameRu).ToArray();
        groups = categories;
        Categories = ["Все", .. categories.Select(c => c.NameRu)];
        tuning = defaultTuning;
        intervals = intervalRows;
        Atlas = new NoteAtlasViewModel(tuning);
        foreach (var property in new[] { nameof(RootNames), nameof(PositionNames), nameof(Categories), nameof(Atlas) })
            this.RaisePropertyChanged(property);
        rootId = RootNames.Contains("A") ? "A" : roots.First().Id;
        category = Categories[0];
        this.RaisePropertyChanged(nameof(RootId));
        this.RaisePropertyChanged(nameof(Category));
        Refresh(scaleRows, lessonRows);
    }

    public void Refresh(IReadOnlyList<ScaleEntity> scaleRows, IReadOnlyList<LessonEntity> lessonRows)
    {
        scales = scaleRows;
        lessons = lessonRows;
        if (!scales.Any(s => s.Id == scaleId))
            scaleId = scales.First().Id;
        RebuildList();
    }

    private void RebuildList()
    {
        var group = groups.FirstOrDefault(c => c.NameRu == Category);
        var matches = scales.Where(s => group is null || s.CategoryId == group.Id).ToArray();
        if (matches.Length > 0 && !matches.Any(s => s.Id == scaleId))
            scaleId = matches[0].Id;
        Scales = matches.Select(s => new SelectableItem(s.Id, s.NameRu, s.NameEn, Select)
        {
            IsSelected = s.Id == scaleId,
        }).ToArray();
        ShowCard();
    }

    private void Select(SelectableItem item)
    {
        scaleId = item.Id;
        foreach (var entry in Scales)
            entry.IsSelected = item == entry;
        ShowCard();
    }

    private void ShowCard()
    {
        if (tuning is null)
            return;
        var selected = scales.First(s => s.Id == scaleId);
        Card = new KnowledgeViewModel(selected, Root, tuning);
        Theory = new TheoryEditorViewModel(selected, Root, intervals, lessons);
    }
}
