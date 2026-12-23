using Gamma.Core.Theory;
using Gamma.Core.Training;

namespace Gamma.Tests.Theory;

public sealed class TechniqueDrillTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    private static TechniqueDrill Find(string id) => TechniqueDrill.All.Single(d => d.Id == id);

    [Fact]
    public async Task AllDrillsFitTheNeckAndUseTheActualTuning()
    {
        var standard = await database.Session.Repository.GetDefaultTuningAsync();
        var tuning = standard with
        {
            FretCount = 21,
            Strings = standard.Strings.Reverse().Select(s => s with { Midi = s.Midi - 2 }).ToArray()
        };
        Assert.Equal(TechniqueDrill.All.Count, TechniqueDrill.All.DistinctBy(d => d.Id).Count());
        foreach (var drill in TechniqueDrill.All)
        {
            int last = tuning.FretCount - drill.Span;
            var first = drill.Build(tuning, 1);
            var top = drill.Build(tuning, last);
            Assert.NotEmpty(first);
            Assert.Equal(0, first.Count % 8);
            Assert.Equal(tuning.FretCount, top.Max(n => n.Fret));
            Assert.Equal(first.Select(n => n with { Fret = n.Fret + last - 1, Midi = n.Midi + last - 1 }), top);
            Assert.All(first, step =>
            {
                Assert.InRange(step.Finger, 1, 4);
                Assert.InRange(step.Fret, 1, 1 + drill.Span);
                Assert.Equal(tuning.Strings.Single(s => s.StringIndex == step.StringIndex).Midi + step.Fret, step.Midi);
            });
            Assert.Throws<ArgumentOutOfRangeException>(() => drill.Build(tuning, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => drill.Build(tuning, last + 1));
        }
    }

    [Theory]
    [InlineData("fan", 3, "12131413", new[] { 9, 10, 9, 11, 9, 12, 9, 11 })]
    [InlineData("whole-tones", 3, "1242", new[] { 9, 11, 13, 11 })]
    [InlineData("pinky-reach", 3, "12343212", new[] { 9, 10, 11, 13, 11, 10, 9, 10 })]
    [InlineData("index-reach", 0, "43212343", new[] { 13, 12, 11, 9, 11, 12, 13, 12 })]
    public async Task StretchKeepsFingerOrderAndGaps(string id, int str, string fingers, int[] frets)
    {
        var tuning = await database.Session.Repository.GetDefaultTuningAsync();
        var steps = Find(id).Build(tuning, 9);
        var group = steps.TakeWhile(s => s.StringIndex == str).ToArray();
        Assert.Equal(frets, group.Select(s => s.Fret));
        Assert.Equal(fingers, string.Concat(group.Select(s => s.Finger)));
    }

    [Theory]
    [InlineData("spider", "54544545")]
    [InlineData("diagonals", "54322345")]
    [InlineData("pedal", "54545354")]
    [InlineData("string-skip", "53535353")]
    [InlineData("three-per-string", "55544433")]
    public async Task StringCrossingsKeepTheSpecifiedRoute(string id, string expected)
    {
        var tuning = await database.Session.Repository.GetDefaultTuningAsync();
        var notes = Find(id).Build(tuning, 7);
        Assert.Equal(expected, string.Concat(notes.Take(8).Select(n => n.StringIndex)));
    }

    [Fact]
    public async Task RepeatedNotesAndDifferentFingeringsRemainSeparateSteps()
    {
        var tuning = await database.Session.Repository.GetDefaultTuningAsync();
        var chromatic = Find("chromatic").Build(tuning, 5);
        Assert.Equal(new DrillStep(5, 5, 1, 45), chromatic[0]);
        Assert.Equal(new DrillStep(0, 8, 4, 72), chromatic[23]);
        Assert.Equal(chromatic[23], chromatic[24]);
        Assert.Equal(chromatic.Take(24).Reverse(), chromatic.Skip(24));

        var shifts = Find("shift").Build(tuning, 5);
        Assert.Equal([3, 2, 1, 2], shifts.Where(n => n.Fret == 7).Select(n => n.Finger));
    }
}
