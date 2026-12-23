namespace Gamma.Core.Themes;

public sealed record ThemeDefinition(string Id, string NameRu, string Scheme);

public static class ThemeCatalog
{
    public const string DefaultId = "studio";

    public static IReadOnlyList<ThemeDefinition> All { get; } =
    [
        new("studio", "Графит", "dark"),
        new("ocean", "Сланец", "dark"),
        new("forest", "Шалфей", "dark"),
        new("stage", "Кофе", "dark"),
        new("paper", "Бумага", "light"),
        new("glacier", "Туман", "light"),
        new("maple", "Лён", "light"),
        new("sakura", "Пудра", "light"),
    ];

    public static bool IsThemeId(string? value) =>
        value is not null && All.Any(theme => theme.Id == value);

    public static string Parse(string? value) => IsThemeId(value) ? value! : DefaultId;
}
