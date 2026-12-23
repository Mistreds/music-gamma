using Gamma.Core.Training;

namespace Gamma.Tests.Theory;

public sealed class MusicianExperienceTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 1, 25_000, "Первые ноты")]
    [InlineData(24_999, 1, 1, "Первые ноты")]
    [InlineData(25_000, 2, 30_000, "Первые ноты")]
    [InlineData(55_000, 3, 35_000, "Первые ноты")]
    [InlineData(129_999, 4, 1, "Первые ноты")]
    [InlineData(130_000, 5, 45_000, "Уверенный старт")]
    [InlineData(805_000, 15, 95_000, "Солист")]
    [InlineData(2_755_000, 30, 170_000, "Виртуоз")]
    [InlineData(7_105_000, 50, 270_000, "Мастер грифа")]
    public void LevelsGetProgressivelyLonger(int xp, int level, int remaining, string rank)
    {
        var result = MusicianLevel.FromXp(xp);
        Assert.Equal(level, result.Number);
        Assert.Equal(remaining, result.Remaining);
        Assert.Equal(rank, result.Rank);
        Assert.Equal(100d * result.Earned / result.Required, result.Percent);
    }

    [Fact]
    public void TwoRestDaysThenWholeDaysOfCompoundedLoss()
    {
        var firstLoss = Start.AddDays(3);
        var rested = MusicianExperience.Calculate([(Start, 10_000)], firstLoss.AddTicks(-1));
        Assert.Equal(10_000, rested.Balance);
        Assert.Equal(firstLoss, rested.NextLoss);
        var first = MusicianExperience.Calculate([(Start, 10_000)], firstLoss.ToOffset(TimeSpan.FromHours(-7)));
        Assert.Equal(9_900, first.Balance);
        Assert.Equal(100, first.CurrentLoss);
        Assert.Equal(firstLoss.AddDays(1), first.NextLoss);
        var next = MusicianExperience.Calculate([(Start, 10_000)], Start.AddDays(4));
        Assert.Equal(9801, next.Balance);
        Assert.Equal(199, next.Lost);
        Assert.Equal(0, MusicianExperience.Calculate([(Start, 1)], firstLoss).Balance);
        var empty = MusicianExperience.Calculate([(Start, 10_000)], Start.AddYears(12));
        Assert.Equal(0, empty.Balance);
        Assert.Equal(1, empty.Level.Number);
        Assert.Null(empty.NextLoss);
    }

    [Fact]
    public void NewPracticeDoesNotRefundEarlierBreaksOrChargeNewXpForThem()
    {
        var history = new[] { (Start.AddDays(4), 199), (Start, 10_000), (Start.AddDays(6), 0) };
        var now = Start.AddDays(9);
        var result = MusicianExperience.Calculate(history, now);
        Assert.Equal(10_199, result.Earned);
        Assert.Equal(9_900, result.Balance);
        Assert.Equal(299, result.Lost);
        Assert.Equal(100, result.CurrentLoss);
        Assert.Equal(result, MusicianExperience.Calculate(history.Reverse(), now));
        var returned = MusicianExperience.Calculate(history.Append((now, 50)), now);
        Assert.Equal(9_950, returned.Balance);
        Assert.Equal(0, returned.CurrentLoss);
        Assert.Equal(now.AddDays(3), returned.NextLoss);
    }

    [Fact]
    public void OldRoundsKeepTheirXpUntilTrackingActuallyStarts()
    {
        var entry = Practice(Start.AddYears(-1));
        RhythmRound old = new(RhythmPattern.EighthTriplets, 4, 120, 48, 48, 0);
        var atUpgrade = MusicianProgress.Calculate([entry], [old], Start, Start);
        Assert.Equal(103, atUpgrade.Xp);
        var later = MusicianProgress.Calculate([entry], [old], Start.AddDays(3), Start);
        Assert.Equal(101, later.Xp);
        Assert.Equal(6, later.Stars);
        Assert.Equal(2, later.Clean);
        Assert.Equal(atUpgrade.Badges, later.Badges);
    }

    [Fact]
    public void APracticeCanResetTheClockEvenWhenNoStarWasEarnedButSilenceCannot()
    {
        var entry = Practice(Start);
        var now = Start.AddDays(3);
        var later = Practice(Start.AddDays(2));
        var silent = later with { Result = later.Result with { Steps = later.Result.Steps.Select(s => s with { Played = null }).ToArray() } };
        var missed = later with { Result = later.Result with { Steps = later.Result.Steps.Select(s => s with { Played = 59 }).ToArray() } };
        var partial = later with { Result = later.Result with { Complete = false } };
        var independent = later with { Result = later.Result with { Mode = PracticeMode.Independent, Steps = [] } };
        RhythmRound quiet = new(RhythmPattern.Quarters, 4, 60, 0, 16, 0, Date: later.Date);
        Assert.Equal(44, MusicianProgress.Calculate([entry, silent, partial], [quiet], now).Xp);
        Assert.Equal(45, MusicianProgress.Calculate([entry, independent], [], now).Xp);
        Assert.Equal(45, MusicianProgress.Calculate([entry, missed], [], now).Xp);
        Assert.Equal(45, MusicianProgress.Calculate([entry], [quiet with { Played = 2 }], now).Xp);
        Assert.Equal(45, MusicianProgress.Calculate([entry], [quiet with { Mode = RhythmMode.Metronome }], now).Xp);
        Assert.Equal(45, MusicianProgress.Calculate([entry], [], now, chordChecks: [later.Date]).Xp);
    }

    [Fact]
    public void ALongBreakCanLowerTheLevelAndRank()
    {
        var result = MusicianExperience.Calculate([(Start, 130_000)], Start.AddDays(3));
        Assert.Equal(128_700, result.Balance);
        Assert.Equal(4, result.Level.Number);
        Assert.Equal("Первые ноты", result.Level.Rank);
        Assert.Equal(1_300, result.Level.Remaining);
    }

    private static PracticeEntry Practice(DateTimeOffset date) =>
        new(date, new("ionian", "C", "3nps-1", "Up", 0, 0, 4, "version1", false), "Test",
            new(PracticeMode.Timed, 80, 1.5, true, Enumerable.Range(0, 4).Select(i =>
                new StepResult(i, 60, 60, 0, true)).ToArray()), 80);
}
