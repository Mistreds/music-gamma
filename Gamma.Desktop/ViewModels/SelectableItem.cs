using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class SelectableItem : ReactiveObject
{
    private bool isSelected;

    public SelectableItem(string id, string label, string? subtitle, Action<SelectableItem> onSelect)
    {
        Id = id;
        Label = label;
        Subtitle = subtitle ?? "";
        HasSubtitle = !string.IsNullOrEmpty(subtitle);
        SelectCommand = ReactiveCommand.Create(() => onSelect(this));
    }

    public string Id { get; }

    public string Label { get; }

    public string Subtitle { get; }

    public bool HasSubtitle { get; }

    public ThemeSwatch? Swatch { get; init; }

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }

    public bool IsSelected
    {
        get => isSelected;
        set => this.RaiseAndSetIfChanged(ref isSelected, value);
    }
}
