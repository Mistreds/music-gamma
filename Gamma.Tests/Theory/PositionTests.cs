using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Tests.Theory;

public sealed class PositionTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public async Task LocksAMinorPentatonicBox1ToTheStandardRockShape()
    {
        var box = await database.Session.Calculator.BoxCellsAsync(new PitchClass(9), 0);
        Assert.Contains(new FretCell(5, 5), box);
        Assert.Contains(new FretCell(5, 8), box);
        Assert.Contains(new FretCell(4, 5), box);
        Assert.Contains(new FretCell(4, 7), box);
        Assert.Contains(new FretCell(0, 5), box);
        Assert.Contains(new FretCell(0, 8), box);
        Assert.DoesNotContain(new FretCell(5, 7), box);
    }

    [Fact]
    public async Task PutsCMajorPentatonicPosition1OnTheCRootAtLowEFret8()
    {
        var position = await Cells("major-pentatonic", 0, "1");
        Assert.Contains(new FretCell(5, 8), position);
        Assert.Contains(new FretCell(5, 10), position);
        Assert.DoesNotContain(new FretCell(5, 5), position);
    }

    [Fact]
    public async Task PlacesAMinorPosition5AroundFret3NotThe13thFretWindow()
    {
        var position = await Cells("minor-pentatonic", 9, "5");
        Assert.Contains(new FretCell(5, 3), position);
        Assert.Contains(new FretCell(5, 5), position);
        Assert.DoesNotContain(new FretCell(5, 13), position);
    }

    [Fact]
    public async Task FillsAIonianPosition1With7And3WithoutTheMinor3rdC()
    {
        var position = await Cells("ionian", 9, "1");
        Assert.Contains(new FretCell(0, 4), position);
        Assert.Contains(new FretCell(4, 4), position);
        Assert.Contains(new FretCell(0, 9), position);
        Assert.DoesNotContain(new FretCell(0, 8), position);
    }

    [Fact]
    public async Task FillsAMixolydianPosition1WithCSharpAndGWithoutC()
    {
        var position = await Cells("mixolydian", 9, "1");
        Assert.Contains(new FretCell(4, 4), position);
        Assert.Contains(new FretCell(1, 8), position);
        Assert.DoesNotContain(new FretCell(0, 8), position);
    }

    [Fact]
    public async Task FillsADorianPosition1WithFSharpNotF()
    {
        var position = await Cells("dorian", 9, "1");
        Assert.Contains(new FretCell(3, 4), position);
        Assert.DoesNotContain(new FretCell(1, 6), position);
    }

    [Fact]
    public async Task SpellsLydianSharp4InsteadOfFlat5()
    {
        var lydian = await database.Session.Repository.GetScaleAsync("lydian");
        Assert.Equal(["1", "2", "3", "#4", "5", "6", "7"], lydian.Steps.Select(step => step.DegreeLabel));
        var run = await database.Session.Calculator.BuildRunAsync("lydian", new PitchClass(9), false, "1", RunDirection.Up);
        Assert.Contains(run, note => note.Degree == "#4");
        Assert.DoesNotContain(run, note => note.Degree == "b5");
    }

    [Fact]
    public async Task KeepsEMinorPentatonicBox1AtTheOpenStrings()
    {
        var box = await database.Session.Calculator.BoxCellsAsync(new PitchClass(4), 0);
        Assert.Contains(new FretCell(5, 0), box);
        Assert.Contains(new FretCell(5, 3), box);
        Assert.Contains(new FretCell(4, 0), box);
        Assert.Contains(new FretCell(4, 2), box);
        Assert.Contains(new FretCell(0, 0), box);
        Assert.Contains(new FretCell(0, 3), box);
        Assert.DoesNotContain(new FretCell(5, 12), box);
        Assert.DoesNotContain(new FretCell(0, 12), box);
    }

    [Fact]
    public async Task PlacesEMinorPentatonicBox5At10To12()
    {
        var box = await database.Session.Calculator.BoxCellsAsync(new PitchClass(4), 4);
        Assert.Contains(new FretCell(5, 10), box);
        Assert.Contains(new FretCell(5, 12), box);
        Assert.DoesNotContain(new FretCell(5, 0), box);
    }

    private Task<IReadOnlyList<FretCell>> Cells(string scaleId, int root, string position) =>
        database.Session.Calculator.VisibleCellsAsync(scaleId, new PitchClass(root), position);
}
