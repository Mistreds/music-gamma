namespace Gamma.Core.Themes;

public sealed record ThemeDefinition(string Id, string NameRu, string Scheme);

public static class ThemeCatalog
{
    public const string DefaultId = "studio";

    public static IReadOnlyList<ThemeDefinition> All { get; } =
    [
        new("studio", "Тёмная", "dark"),
        new("paper", "Светлая", "light"),
    ];

    public static bool IsThemeId(string? value) =>
        value is not null && All.Any(theme => theme.Id == value);

    public static string Parse(string? value) => IsThemeId(value) ? value! : DefaultId;
}
