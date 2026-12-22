using System.Collections.ObjectModel;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class CatalogViewModel : ViewModelBase
{
    private readonly List<RootEntity> roots = [];
    private readonly List<ScaleEntity> scales = [];
    private string rootId = "";
    private string scaleId = "";
    private string positionId = "";
    private string categoryId = "pentatonic";
    private string labelMode = "notes";
    private string directionId = "both";

    public CatalogViewModel()
    {
        LabelModes =
        [
            new SelectableItem("notes", "Ноты", null, item => SelectLabel(item.Id)),
            new SelectableItem("degrees", "Ступени", null, item => SelectLabel(item.Id)),
        ];
        Directions =
        [
            new SelectableItem("both", "Вверх и вниз", null, item => SelectDirection(item.Id)),
            new SelectableItem("up", "Вверх", null, item => SelectDirection(item.Id)),
            new SelectableItem("down", "Вниз", null, item => SelectDirection(item.Id)),
        ];
        SelectIn(LabelModes, labelMode);
        SelectIn(Directions, directionId);
    }

    public ObservableCollection<SelectableItem> Roots { get; } = [];

    public ObservableCollection<SelectableItem> Categories { get; } = [];

    public ObservableCollection<SelectableItem> Scales { get; } = [];

    public ObservableCollection<SelectableItem> Positions { get; } = [];

    public ObservableCollection<SelectableItem> LabelModes { get; }

    public ObservableCollection<SelectableItem> Directions { get; }

    public string RootId
    {
        get => rootId;
        private set => this.RaiseAndSetIfChanged(ref rootId, value);
    }

    public string ScaleId
    {
        get => scaleId;
        private set => this.RaiseAndSetIfChanged(ref scaleId, value);
    }

    public string PositionId
    {
        get => positionId;
        private set => this.RaiseAndSetIfChanged(ref positionId, value);
    }

    public string CategoryId
    {
        get => categoryId;
        private set => this.RaiseAndSetIfChanged(ref categoryId, value);
    }

    public string LabelMode
    {
        get => labelMode;
        private set => this.RaiseAndSetIfChanged(ref labelMode, value);
    }

    public string DirectionId
    {
        get => directionId;
        private set => this.RaiseAndSetIfChanged(ref directionId, value);
    }

    public void Load(
        IReadOnlyList<RootEntity> rootRows,
        IReadOnlyList<ScaleCategoryEntity> categoryRows,
        IReadOnlyList<ScaleEntity> scaleRows,
        IReadOnlyList<PositionEntity> positionRows)
    {
        roots.Clear();
        roots.AddRange(rootRows);
        scales.Clear();
        scales.AddRange(scaleRows);

        Roots.Clear();
        foreach (var root in rootRows)
            Roots.Add(new SelectableItem(root.Id, root.Id, null, item => SelectRoot(item.Id)));

        Categories.Clear();
        Categories.Add(new SelectableItem("all", "Все", null, item => SelectCategory(item.Id)));
        foreach (var category in categoryRows)
            Categories.Add(new SelectableItem(category.Id, category.NameRu, null, item => SelectCategory(item.Id)));

        Positions.Clear();
        foreach (var position in positionRows)
            Positions.Add(new SelectableItem(position.Id, position.NameRu, null, item => SelectPosition(item.Id)));

        var defaultRoot = rootRows.FirstOrDefault(item => item.Id == "A") ?? rootRows.FirstOrDefault();
        var defaultScale = scaleRows.FirstOrDefault(item => item.Id == "minor-pentatonic") ?? scaleRows.FirstOrDefault();
        var defaultPosition = positionRows.FirstOrDefault(item => item.Id == PositionIds.One) ?? positionRows.FirstOrDefault();
        var defaultCategory = defaultScale?.CategoryId ?? "pentatonic";

        if (defaultRoot is not null)
            SelectRoot(defaultRoot.Id);
        if (!string.IsNullOrEmpty(defaultCategory))
            SelectCategory(defaultCategory);
        if (defaultScale is not null)
            SelectScale(defaultScale.Id);
        if (defaultPosition is not null)
            SelectPosition(defaultPosition.Id);
    }

    public WorkspaceRequest? CreateRequest()
    {
        var root = roots.FirstOrDefault(item => item.Id == RootId);
        if (root is null || string.IsNullOrEmpty(ScaleId) || string.IsNullOrEmpty(PositionId))
            return null;

        var direction = DirectionId switch
        {
            "up" => RunDirection.Up,
            "down" => RunDirection.Down,
            _ => RunDirection.Both,
        };
        return new WorkspaceRequest(root, ScaleId, PositionId, direction, LabelMode == "degrees");
    }

    public string CategoryName(string categoryId)
    {
        var match = Categories.FirstOrDefault(item => item.Id == categoryId);
        return match?.Label ?? categoryId;
    }

    private void SelectRoot(string id)
    {
        RootId = id;
        SelectIn(Roots, id);
    }

    private void SelectCategory(string id)
    {
        CategoryId = id;
        SelectIn(Categories, id);
        RebuildScales();
    }

    private void SelectScale(string id)
    {
        ScaleId = id;
        SelectIn(Scales, id);
    }

    private void SelectPosition(string id)
    {
        PositionId = id;
        SelectIn(Positions, id);
    }

    private void SelectLabel(string id)
    {
        LabelMode = id;
        SelectIn(LabelModes, id);
    }

    private void SelectDirection(string id)
    {
        DirectionId = id;
        SelectIn(Directions, id);
    }

    private void RebuildScales()
    {
        Scales.Clear();
        foreach (var scale in scales)
        {
            if (CategoryId != "all" && scale.CategoryId != CategoryId)
                continue;

            var item = new SelectableItem(scale.Id, scale.NameRu, scale.NameEn, selected => SelectScale(selected.Id))
            {
                IsSelected = scale.Id == ScaleId,
            };
            Scales.Add(item);
        }
    }

    private static void SelectIn(IEnumerable<SelectableItem> items, string id)
    {
        foreach (var item in items)
            item.IsSelected = item.Id == id;
    }
}
