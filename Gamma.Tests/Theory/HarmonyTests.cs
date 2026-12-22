using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Tests.Theory;

public sealed class HarmonyTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public async Task BuildsCMajorDiatonicTriads()
    {
        var triads = await database.Session.Calculator.DiatonicTriadsAsync(new PitchClass(0), "ionian", false);
        Assert.Equal(["I", "ii", "iii", "IV", "V", "vi", "vii°"], triads.Select(triad => triad.Roman));
        Assert.Equal("C", triads[0].Name);
        Assert.Equal(["C", "E", "G"], triads[0].Notes);
        Assert.Equal("Bdim", triads[6].Name);
    }

    [Fact]
    public async Task NamesConsecutiveMajorScaleSteps()
    {
        var intervals = await database.Session.Calculator.ConsecutiveIntervalsAsync([0, 2, 4, 5, 7, 9, 11]);
        Assert.Equal(["б2", "б2", "м2", "б2", "б2", "б2", "м2"], intervals);
    }

    [Fact]
    public void ReadsPentatonicChordSkeleton()
    {
        Assert.Equal("1  b3  5  b7", Harmony.ChordTones([0, 3, 5, 7, 10]));
    }
}
