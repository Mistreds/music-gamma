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
