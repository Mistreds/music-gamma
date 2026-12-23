using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Tests.Theory;

public sealed class TabRunTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public async Task BuildsAscendingAMinorPentatonicBox1WithRoots()
    {
        var run = await database.Session.Calculator.BuildRunAsync(
            "minor-pentatonic",
            new PitchClass(9),
            false,
            "1",
            RunDirection.Up);
        Assert.True(run.Count > 4);
        Assert.Contains(run, note => note.Name == "A" && note.Degree == "1");
        var midis = run.Select(note => note.Midi).ToArray();
        Assert.Equal(midis.OrderBy(midi => midi), midis);
    }

    [Fact]
    public async Task DescentStartsByPickingTheSameTopFretAgain()
    {
        var run = await database.Session.Calculator.BuildRunAsync(
            "ionian", new PitchClass(3), true, "3nps-7", RunDirection.Both, "Eb");
        Assert.Equal(36, run.Count);
        var top = run.Skip(15).Take(6).ToArray();
        Assert.Equal([11, 13, 15, 15, 13, 11], top.Select(n => n.Fret));
        Assert.Equal([75, 77, 79, 79, 77, 75], top.Select(n => n.Midi));
        Assert.All(top, n => Assert.Equal(0, n.StringIndex));
    }

    [Fact]
    public async Task BluesAddsTheB5ToMinorPentatonic()
    {
        var blues = await database.Session.Repository.GetScaleAsync("blues-minor");
        Assert.Contains(6, blues.Steps.Select(step => step.SemitoneOffset));
        var run = await database.Session.Calculator.BuildRunAsync(
            "blues-minor",
            new PitchClass(9),
            false,
            "1",
            RunDirection.Up);
        Assert.Contains(run, note => note.Degree == "b5");
    }
}
