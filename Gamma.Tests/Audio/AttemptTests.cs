using Gamma.Core.Audio;
using Gamma.Core.Training;

namespace Gamma.Tests.Audio;

public sealed class AttemptTests
{
    [Fact]
    public void WrongPitchCanStillBeInTimeAndStudyWaits()
    {
        var evaluator = new AttemptEvaluator();
        int[] phrase = [57, 60, 62, 64];
        int[] actual = [57, 59, 62, 64];
        for (int i = 0; i < actual.Length; i++)
            evaluator.Add(new(i * .25 + .08, actual[i], .98), 80);
        var scores = phrase.Select((midi, i) => evaluator.Timed(
            new(1, i, 0, i, i * 12000, i * .25, 120, true), midi)).ToArray();
        var result = new RoundResult(PracticeMode.Timed, 120, 1, true, scores);
        Assert.Equal(3, result.Correct);
        Assert.Equal(4, result.InTime);
        Assert.All(result.Steps, step => Assert.Equal(0d, step.DeltaMs));
        Assert.False(result.Clean);
        Assert.Null(evaluator.Study(1, 60, new(.25, 59, 1)));
        Assert.Equal(1, evaluator.Study(1, 60, new(.50, 60, 1))!.Corrections);
    }

    [Fact]
    public void OneAttackCannotScoreTwiceAndBadSignalIsUnrated()
    {
        var e = new AttemptEvaluator();
        e.Add(new(.11, 45, 1), 80);
        e.Add(new(.16, 45, 1), 80);
        e.Add(new(.58, null, .3), 80);
        PlaybackPulse p = new(1, 0, 0, 0, 0, 0, 120, true);
        var first = e.Timed(p, 45);
        Assert.Equal(30, first.DeltaMs);
        Assert.Equal(1, first.Extras);
        Assert.True(e.Timed(p with { TimeSeconds = .25 }, 45).Missed);
        Assert.True(e.Timed(p with { TimeSeconds = .50 }, 45).Unrated);
        Assert.Equal(62.5, AttemptEvaluator.Tolerance(120));
        Assert.Equal(80, AttemptEvaluator.Tolerance(48));
    }
}
