namespace Gamma.Tests.Theory;

public sealed class CatalogTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public async Task LocksMixolydianAndDorianFormulas()
    {
        var mixolydian = await database.Session.Repository.GetScaleAsync("mixolydian");
        var dorian = await database.Session.Repository.GetScaleAsync("dorian");
        Assert.Equal([0, 2, 4, 5, 7, 9, 10], mixolydian.Steps.Select(step => step.SemitoneOffset));
        Assert.Equal([0, 2, 3, 5, 7, 9, 10], dorian.Steps.Select(step => step.SemitoneOffset));
    }

    [Fact]
    public async Task TreatsNaturalMinorAsAeolianPitches()
    {
        var naturalMinor = await database.Session.Repository.GetScaleAsync("natural-minor");
        var aeolian = await database.Session.Repository.GetScaleAsync("aeolian");
        Assert.Equal(
            aeolian.Steps.Select(step => step.SemitoneOffset),
            naturalMinor.Steps.Select(step => step.SemitoneOffset));
    }

    [Fact]
    public async Task KeepsWhAndHwDiminishedDistinct()
    {
        var wholeHalf = await database.Session.Repository.GetScaleAsync("diminished-wh");
        var halfWhole = await database.Session.Repository.GetScaleAsync("diminished-hw");
        Assert.Equal([0, 2, 3, 5, 6, 8, 9, 11], wholeHalf.Steps.Select(step => step.SemitoneOffset));
        Assert.Equal([0, 1, 3, 4, 6, 7, 9, 10], halfWhole.Steps.Select(step => step.SemitoneOffset));
    }

    [Fact]
    public async Task MapsBox1RootFretsAndBox3BStringStretch()
    {
        Assert.Equal(0, Gamma.Core.Primitives.NoteSpelling.RootFretOnLowE(4));
        Assert.Equal(8, Gamma.Core.Primitives.NoteSpelling.RootFretOnLowE(0));
        var box = await database.Session.Calculator.BoxCellsAsync(new Gamma.Core.Primitives.PitchClass(9), 2);
        Assert.Contains(new Gamma.Core.Primitives.FretCell(1, 13), box);
    }

    [Fact]
    public async Task AliasesBluesToMinorHexatonic()
    {
        var scale = await database.Session.Repository.GetScaleAsync("blues");
        Assert.Equal("blues-minor", scale.Id);
    }
}
