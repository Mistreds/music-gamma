using Gamma.Core.Theory;
using Gamma.Core.Training;
using Gamma.Data;

namespace Gamma.Tests.Theory;

public sealed class ProgressTests
{
    private static RoundResult Round(int correct, int total) =>
        new(PracticeMode.Timed, 80, 5, true, Enumerable.Range(0, total)
            .Select(i => new StepResult(i, 55, i < correct ? 55 : 56, 10, true)).ToArray());

    [Fact]
    public void WeightsByRatedStepsAndExcludesPartialAttemptsFromRecords()
    {
        var stats = PracticeProgress.Calculate([Round(4, 4), Round(8, 12)]);
        Assert.Equal(12, stats.Correct);
        Assert.Equal(16, stats.Rated);
        Assert.Equal(8, stats.Weak[0].Index);
        Assert.Equal(0, PracticeProgress.Calculate([Round(3, 3) with { Complete = false }]).BestBpm);
        var partial = Round(8, 12);
        for (int i = 9; i < 12; i++) partial.Steps[i] = partial.Steps[i] with { Unrated = true };
        Assert.Equal(9, partial.Rated);
        Assert.Equal(8, partial.Correct);
        Assert.False(partial.Clean);
    }

    [Fact]
    public void TempoRequiresThreeCleanRoundsAtTheSameSpeed()
    {
        var tempo = new TempoPolicy();
        var clean = Round(4, 4);
        Assert.Null(tempo.Next(clean, 100));
        Assert.Null(tempo.Next(Round(3, 4), 100));
        Assert.Null(tempo.Next(clean, 100));
        Assert.Null(tempo.Next(clean, 100));
        Assert.Equal(85, tempo.Next(clean, 100));
        Assert.Null(tempo.Next(clean, 100));
    }

    [Fact]
    public async Task LocalResultsSurviveReopeningAndStayOutOfExport()
    {
        var dir = Directory.CreateTempSubdirectory("gamma-progress-");
        try
        {
            var cs = GammaDatabase.FileConnectionString(Path.Combine(dir.FullName, "test.db")) + ";Pooling=False";
            var entry = new PracticeEntry(DateTimeOffset.UtcNow, new("ionian", "C", "3nps-1", "Up", 0,
                0, 4, "version1", false), "private-round", Round(4, 4), 80);
            var triplets = new RhythmRound(RhythmPattern.EighthTriplets, 4, 120, 48, 48, 0);
            var chordDate = new DateTimeOffset(2026, 1, 4, 7, 0, 0, TimeSpan.Zero);
            DateTimeOffset since;
            await using (var session = await TheorySession.OpenAsync(cs))
            {
                since = await session.Practice.ReadTrackingSinceAsync();
                await session.Practice.AppendAsync(entry);
                await session.Practice.AppendRhythmAsync(triplets);
                foreach (int hour in new[] { 5, 0, 2, 24, 5 })
                    await session.Practice.AppendChordCheckAsync(chordDate.AddHours(hour));
                await session.Repository.UpdateUserSettingAsync("local.input", "private-line");
                await session.Repository.UpdateUserSettingAsync(UserSettingKeys.Output, "private-output");
                await session.Repository.UpdateUserSettingAsync(UserSettingKeys.Musician, "private-name");
                await session.Repository.UpdateUserSettingAsync(UserSettingKeys.Chords, "private-chords");
            }
            await using var opened = await TheorySession.OpenAsync(cs);
            var saved = Assert.Single(await opened.Practice.ReadAsync());
            var rhythm = await opened.Practice.ReadRhythmAsync();
            Assert.Equal(since, await opened.Practice.ReadTrackingSinceAsync());
            Assert.Equal([chordDate, chordDate.AddHours(5), chordDate.AddDays(1)], await opened.Practice.ReadChordChecksAsync());
            Assert.NotNull(Assert.Single(rhythm).Date);
            Assert.Equal(triplets, rhythm[0] with { Date = null });
            Assert.Equal(103, MusicianProgress.Calculate([saved], rhythm).Xp);
            Assert.Equal("private-chords", (await opened.Repository.GetUserSettingsAsync()).Chords);
            Assert.Equal("private-output", (await opened.Repository.GetUserSettingsAsync()).Output);
            Assert.Equal("private-name", (await opened.Repository.GetUserSettingsAsync()).Musician);
            Assert.Equal(entry.Exercise, saved.Exercise);
            Assert.Equal(entry.Result.Steps, saved.Result.Steps);
            var file = Path.Combine(dir.FullName, "export.sql");
            await opened.ExportSeedAsync(file);
            var sql = await File.ReadAllTextAsync(file);
            Assert.DoesNotContain("private-", sql);
            Assert.DoesNotContain("PracticeRounds", sql);
            Assert.DoesNotContain("RhythmRounds", sql);
            Assert.DoesNotContain("local.xpTrackingSince", sql);
            Assert.DoesNotContain("ChordPractice", sql);
        }
        finally { dir.Delete(true); }
    }
}
