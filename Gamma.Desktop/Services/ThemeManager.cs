using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Gamma.Core.Themes;

namespace Gamma.Desktop.Services;

public static class ThemeManager
{
    public static void Apply(Application application, string themeId)
    {
        ArgumentNullException.ThrowIfNull(application);
        var id = ThemeCatalog.Parse(themeId);
        var theme = ThemeCatalog.All.First(item => item.Id == id);
        var uri = new Uri($"avares://Gamma.Desktop/Themes/{NameOf(id)}.axaml");
        if (AvaloniaXamlLoader.Load(uri) is not ResourceDictionary dictionary)
            return;

        var merged = application.Resources.MergedDictionaries;
        if (merged.Count == 0)
            merged.Add(dictionary);
        else
            merged[0] = dictionary;

        application.RequestedThemeVariant = theme.Scheme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    public static IBrush Swatch(string themeId) =>
        SolidColorBrush.Parse(themeId == "paper" ? "#F6F7FB" : "#131519");

    private static string NameOf(string themeId) => themeId == "paper" ? "Paper" : "Studio";
}
