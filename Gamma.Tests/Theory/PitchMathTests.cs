using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Tests.Theory;

public sealed class PitchMathTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public void WrapsPitchClasses()
    {
        Assert.Equal(0, NoteSpelling.Wrap(12));
        Assert.Equal(11, NoteSpelling.Wrap(-1));
        Assert.Equal(11, new PitchClass(-1).Value);
    }

    [Fact]
    public async Task NamesAMinorPentatonic()
    {
        var scale = await database.Session.Repository.GetScaleAsync("minor-pentatonic");
        var names = Harmony.NotesOf(new PitchClass(9), scale.Steps.Select(step => step.SemitoneOffset).ToArray(), false);
        Assert.Equal(["A", "C", "D", "E", "G"], names);
    }

    [Fact]
    public async Task CMajorPentatonicEqualsAMinorPentatonicSet()
    {
        var major = await database.Session.Repository.GetScaleAsync("major-pentatonic");
        var minor = await database.Session.Repository.GetScaleAsync("minor-pentatonic");
        var a = Harmony.PitchClassSet(new PitchClass(9), minor.Steps.Select(step => step.SemitoneOffset).ToArray()).OrderBy(pc => pc);
        var c = Harmony.PitchClassSet(new PitchClass(0), major.Steps.Select(step => step.SemitoneOffset).ToArray()).OrderBy(pc => pc);
        Assert.Equal(a, c);
    }

    [Fact]
    public void AMinorBox1RootSitsAtFret5OnLowE()
    {
        Assert.Equal(5, NoteSpelling.RootFretOnLowE(9));
        Assert.Equal("A", NoteSpelling.Name(9, false));
    }
}
