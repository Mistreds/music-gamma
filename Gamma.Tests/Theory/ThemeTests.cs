using Gamma.Core.Themes;

namespace Gamma.Tests.Theory;

public sealed class ThemeTests
{
    [Fact]
    public void KeepsLightAndDarkPreferencesAcrossUpgrade()
    {
        Assert.Equal(["studio", "paper"], ThemeCatalog.All.Select(theme => theme.Id));
        Assert.Equal("paper", ThemeCatalog.Parse("paper"));
        foreach (var dark in new[] { "studio", "forest", "stage", "ocean", "sunburst" })
            Assert.Equal("studio", ThemeCatalog.Parse(dark));
        Assert.Equal("studio", ThemeCatalog.Parse("nope"));
        Assert.Equal("studio", ThemeCatalog.Parse(null));
    }
}
