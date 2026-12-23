using Gamma.Core.Themes;

namespace Gamma.Tests.Theory;

public sealed class ThemeTests
{
    [Fact]
    public void RecognizesEachPaletteAndKeepsItsBrightness()
    {
        Assert.Equal(["studio", "ocean", "forest", "stage"],
            ThemeCatalog.All.Where(t => t.Scheme == "dark").Select(t => t.Id));
        Assert.Equal(["paper", "glacier", "maple", "sakura"],
            ThemeCatalog.All.Where(t => t.Scheme == "light").Select(t => t.Id));
        foreach (var theme in ThemeCatalog.All)
            Assert.Equal(theme.Id, ThemeCatalog.Parse(theme.Id));
    }

    [Fact]
    public void UnknownOrRetiredPreferencesUseStudio()
    {
        Assert.Equal("studio", ThemeCatalog.Parse("sunburst"));
        Assert.Equal("studio", ThemeCatalog.Parse("nope"));
        Assert.Equal("studio", ThemeCatalog.Parse(null));
    }
}
