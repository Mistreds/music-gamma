using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Gamma.Core.Themes;
using ShadowUI;

namespace Gamma.Desktop.Services;

public sealed record ThemeSwatch(ISolidColorBrush Board, ISolidColorBrush Strings, ISolidColorBrush Tonic, ISolidColorBrush Play);

public static class ThemeManager
{
    // ShadowUI supplies the neutral surfaces. Tonic and playback must stay distinct on the fretboard.
    private sealed record Palette(ResourceDictionary Base, string Tonic, string Play);

    private static Palette GetPalette(string id) => id switch
    {
        "studio" => new(new GraphitePalette(), "#A5B6C7", "#DBB98B"),
        "ocean" => new(new SlatePalette(), "#96B4CA", "#D5AA95"),
        "forest" => new(new AshPalette(), "#A4BFAD", "#E1BD91"),
        "stage" => new(new StonePalette(), "#C6AAAA", "#A2C7BC"),
        "paper" => new(new CharcoalPalette(), "#48586A", "#8C4B27"),
        "glacier" => new(new SlatePalette(), "#365D72", "#8D4936"),
        "maple" => new(new StonePalette(), "#70513C", "#245F60"),
        "sakura" => new(new ZincPalette(), "#724D61", "#36597D"),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public static void Apply(Application application, string themeId)
    {
        ArgumentNullException.ThrowIfNull(application);
        var (variant, resources) = CreateResources(themeId);
        var fluent = application.Styles.OfType<FluentTheme>().Single();
        fluent.Palettes[variant].Accent = ((ISolidColorBrush)resources["ThemeAccentBrush"]!).Color;

        var merged = application.Resources.MergedDictionaries;
        if (merged.Count == 0)
            merged.Add(resources);
        else
            merged[0] = resources;

        application.RequestedThemeVariant = variant;
    }

    public static ThemeSwatch Swatch(string themeId)
    {
        var (_, resources) = CreateResources(themeId);
        ISolidColorBrush Brush(string key) => (ISolidColorBrush)resources[key]!;
        return new(Brush("ThemePanel2Brush"), Brush("ThemeStringBrush"), Brush("ThemeAccentBrush"), Brush("ThemePlayBrush"));
    }

    private static (ThemeVariant, ResourceDictionary) CreateResources(string themeId)
    {
        var id = ThemeCatalog.Parse(themeId);
        var light = ThemeCatalog.All.Single(t => t.Id == id).Scheme == "light";
        var variant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        var palette = GetPalette(id);
        ISolidColorBrush BaseBrush(string key) =>
            palette.Base.TryGetResource(key, variant, out var value) && value is ISolidColorBrush brush
                ? brush : throw new InvalidOperationException($"Нет цвета ShadowUI «{key}».");

        var tonic = SolidColorBrush.Parse(palette.Tonic);
        var play = SolidColorBrush.Parse(palette.Play);
        var background = BaseBrush("ShadowBackgroundBrush");
        var panel = BaseBrush("ShadowCardBrush");
        var board = BaseBrush("ShadowMutedBrush");
        var ink = BaseBrush("ShadowForegroundBrush");
        var muted = BaseBrush("ShadowMutedForegroundBrush");
        // Soften white surfaces and lift near-black backgrounds. Only notes get a solid color.
        var surface = Mix(panel, tonic, light ? .045 : .025);
        var fretboard = Mix(board, tonic, light ? .08 : .035);
        var onColor = light ? panel : background;
        return (variant, new ResourceDictionary
        {
            ["ThemeBgBrush"] = Mix(background, tonic, light ? .095 : .045),
            ["ThemePanelBrush"] = surface,
            ["ThemePanel2Brush"] = fretboard,
            ["ThemeInkBrush"] = Mix(ink, board, .11),
            ["ThemeMutedBrush"] = Mix(muted, ink, light ? .22 : .08),
            ["ThemeLineBrush"] = BaseBrush("ShadowBorderBrush"),
            ["ThemeStringBrush"] = Mix(fretboard, ink, .31),
            ["ThemeAccentBrush"] = tonic,
            ["ThemeAccentInkBrush"] = onColor,
            ["ThemeSoftBrush"] = Mix(surface, tonic, .12),
            ["ThemePlayBrush"] = play,
            ["ThemePlayInkBrush"] = onColor,
            ["ThemePlayRing"] = new BoxShadows(new BoxShadow { Color = play.Color, Spread = 2 }),
            ["ThemeGlowBrush"] = Mix(surface, play, .13),
            ["ThemeDangerBrush"] = SolidColorBrush.Parse(light ? "#923C43" : "#E8A6A1"),
            ["ThemeMatchBrush"] = SolidColorBrush.Parse(light ? "#29604D" : "#94C6AD"),
            ["ThemeSpotBrush"] = light ? panel : Mix(fretboard, ink, .17)
        });
    }

    private static SolidColorBrush Mix(ISolidColorBrush from, ISolidColorBrush to, double amount)
    {
        byte Blend(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        var a = from.Color;
        var b = to.Color;
        return new(Color.FromRgb(Blend(a.R, b.R), Blend(a.G, b.G), Blend(a.B, b.B)));
    }
}
