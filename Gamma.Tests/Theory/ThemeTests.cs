using Gamma.Core.Themes;

namespace Gamma.Tests.Theory;

public sealed class ThemeTests
{
    [Fact]
    public void KeepsNamedPalettesAndFallsBackToStudio()
    {
        Assert.Equal(["studio", "paper", "forest", "stage", "ocean", "sunburst"], ThemeCatalog.All.Select(theme => theme.Id));
        Assert.Equal("ocean", ThemeCatalog.Parse("ocean"));
        Assert.Equal("studio", ThemeCatalog.Parse("nope"));
        Assert.Equal("studio", ThemeCatalog.Parse(null));
    }
}
