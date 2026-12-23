using Gamma.Core.Theory;
using Gamma.Core.Primitives;

namespace Gamma.Tests.Theory;

public sealed class ExercisePlanTests(SeededTheoryDatabase database) : IClassFixture<SeededTheoryDatabase>
{
    [Fact]
    public async Task BothDirectionsRepeatTheTopOfTheWholeShapeAndTonicRange()
    {
        foreach (var direction in Enum.GetValues<RunDirection>())
        {
            var notes = await database.Session.Calculator.BuildRunAsync("minor-pentatonic", new PitchClass(9),
                false, "2", direction, "A");
            var ranges = ExercisePlan.Ranges(notes, direction);
            Assert.Equal(2, ranges.Count);
            bool both = direction == RunDirection.Both;
            Assert.Equal(both ? 24 : 12, ranges[0].Notes.Count);
            Assert.Equal(both ? 12 : 6, ranges[1].Notes.Count);
            Assert.Equal(both ? 2 : 1, ranges[1].Notes.Count(n => n.Midi == 69));
            foreach (var range in ranges)
            {
                var ascending = range.Notes.DistinctBy(n => n.Midi).OrderBy(n => n.Midi).ToArray();
                if (both) Assert.Equal(ascending.Concat(ascending.Reverse()), range.Notes);
                else Assert.Equal(direction == RunDirection.Up ? ascending : ascending.Reverse(), range.Notes);
            }
            if (direction == RunDirection.Up)
                Assert.Equal([62, 64, 67, 69, 72], notes.Skip(6).Take(5).Select(n => n.Midi));
        }
    }

    [Theory]
    [InlineData(6, 2)]
    [InlineData(7, 2)]
    [InlineData(8, 3)]
    public void StretchedThreeNoteGroupsUseSeparateFingersInBothDirections(int middle, int finger)
    {
        var hints = FingeringPlanner.Plan([(5, 5, null), (5, middle, null), (5, 9, null),
            (5, middle, null), (5, 5, null)]);
        Assert.Equal(new int?[] { 1, finger, 4, finger, 1 }, hints.Select(h => h.Finger));
    }

    [Fact]
    public void RepeatedStepsKeepSeparateFingers()
    {
        var hints = FingeringPlanner.Plan([(5, 5, null), (5, 8, 4), (4, 0, null), (5, 8, 3)]);
        Assert.Equal(new int?[] { 1, 4, null, 3 }, hints.Select(h => h.Finger));
        var stretch = FingeringPlanner.Plan([(5, 5, null), (5, 7, null), (5, 9, null)]);
        Assert.Contains("Растяжка", stretch[0].Movement);
        Assert.Equal(new int?[] { 1, 2, 4 }, stretch.Select(h => h.Finger));
    }
}
