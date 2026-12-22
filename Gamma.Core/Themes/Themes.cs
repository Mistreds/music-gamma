namespace Gamma.Core.Themes;

public sealed record ThemeDefinition(string Id, string NameRu, string Scheme);

public static class ThemeCatalog
{
    public const string DefaultId = "studio";

    public static IReadOnlyList<ThemeDefinition> All { get; } =
    [
        new("studio", "Студия", "dark"),
        new("paper", "Бумага", "light"),
        new("forest", "Лес", "dark"),
        new("stage", "Сцена", "dark"),
        new("ocean", "Океан", "dark"),
        new("sunburst", "Санберст", "dark"),
    ];

    public static bool IsThemeId(string? value) =>
        value is not null && All.Any(theme => theme.Id == value);

    public static string Parse(string? value) => IsThemeId(value) ? value! : DefaultId;
}
