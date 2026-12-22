using Gamma.Core.Audio;
using Gamma.Core.Theory;
using Gamma.Core.Training;

namespace Gamma.Tests.Theory;

public sealed class ChordJudgeTests
{
    private static readonly GuitarChord Am = ChordCatalog.All.Single(c => c.Symbol == "Am");

    [Fact]
    public void ChecksTheActualVoicingOfEveryCardInEitherDirection()
    {
        foreach (var chord in ChordCatalog.All)
        {
            var notes = chord.Played.Select(s => s.Midi).Reverse().ToArray();
            Assert.True(ChordJudge.Compare(chord, new(0, notes, [])).Correct, chord.Symbol);
            foreach (var target in chord.Played)
            {
                var result = ChordJudge.Compare(chord, new(0, notes.Except([target.Midi]).ToArray(), []));
                Assert.False(result.Correct);
                Assert.Equal(target, result.Strings.Single(c => c.Status == StringStatus.Missing).Target);
            }
        }
    }

    [Fact]
    public void LocatesAnOpenInsteadOfFrettedStringAndAnUnwantedBass()
    {
        var result = ChordJudge.Compare(Am, new(0, [40, 45, 52, 57, 59, 64], []));
        Assert.False(result.Correct);
        Assert.Empty(result.OtherNotes);
        var error = result.Strings.Single(c => c.Status == StringStatus.WrongFret);
        Assert.Equal(1, error.Target.StringIndex);
        Assert.Equal(1, error.Target.Fret);
        Assert.Equal(60, error.Target.Midi);
        Assert.Equal(59, error.Heard);
        Assert.Equal(5, result.Strings.Single(c => c.Status == StringStatus.Extra).Target.StringIndex);
    }

    [Fact]
    public void DoesNotAssignTwoPossiblePitchesToOneString()
    {
        var result = ChordJudge.Compare(Am, new(0, [45, 52, 57, 61, 62, 64], []));
        Assert.False(result.Correct);
        Assert.DoesNotContain(result.Strings, c => c.Status == StringStatus.WrongFret);
        Assert.Equal([61, 62], result.OtherNotes);
    }

    [Fact]
    public void UncertainOctaveAndUnplacedExtraDoNotPass()
    {
        var strum = new DetectedStrum(0, [45, 52, 60, 64], [57]);
        var result = ChordJudge.Compare(Am, strum);
        Assert.False(result.Correct);
        Assert.Equal(2, result.Strings.Single(c => c.Status == StringStatus.Uncertain).Target.StringIndex);
        var extra = ChordJudge.Compare(Am, new(0, [45, 52, 57, 60, 64, 70], []));
        Assert.False(extra.Correct);
        Assert.Equal([70], extra.OtherNotes);
    }
}
