using Gamma.Core.Theory;
using Gamma.Data;
using Microsoft.Data.Sqlite;

namespace Gamma.Tests.Theory;

public sealed class UpgradeTests
{
    [Fact]
    public async Task ChordLessons_AreAddedToExistingCatalogOnceWithoutOverwritingEdits()
    {
        var folder = Directory.CreateTempSubdirectory("gamma-lessons-");
        try
        {
            var cs = GammaDatabase.FileConnectionString(Path.Combine(folder.FullName, "lessons.db")) + ";Pooling=False";
            await using (var original = await TheorySession.OpenAsync(cs))
                await original.Repository.UpdateLessonAsync("intervals", "Мои интервалы", "Мой текст");
            await using (var db = new SqliteConnection(cs))
            {
                await db.OpenAsync();
                using var command = db.CreateCommand();
                command.CommandText = "DELETE FROM TheoryLessons WHERE Id LIKE 'chord-%'";
                Assert.Equal(8, await command.ExecuteNonQueryAsync());
            }
            await using (var updated = await TheorySession.OpenAsync(cs))
            {
                Assert.Equal(14, (await updated.Repository.GetLessonsAsync()).Count);
                Assert.Contains("Cmaj7", (await updated.Repository.GetLessonAsync("chord-seventh")).Body);
                await updated.Repository.UpdateLessonAsync("chord-seventh", "Моя септима", "Проверка");
            }
            await using var reopened = await TheorySession.OpenAsync(cs);
            Assert.Equal(14, (await reopened.Repository.GetLessonsAsync()).Count);
            Assert.Equal("Проверка", (await reopened.Repository.GetLessonAsync("chord-seventh")).Body);
            Assert.Equal("Мой текст", (await reopened.Repository.GetLessonAsync("intervals")).Body);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task FailedCatalogUpgradeRollsBackSchemaAndCanBeRetried()
    {
        var folder = Directory.CreateTempSubdirectory("gamma-rollback-");
        try
        {
            var cs = GammaDatabase.FileConnectionString(Path.Combine(folder.FullName, "old.db")) + ";Pooling=False";
            await using (var original = await TheorySession.OpenAsync(cs))
                await original.Repository.UpdateLessonAsync("intervals", "Не менять", "Пример");
            await using var db = new SqliteConnection(cs);
            await db.OpenAsync();
            using var command = db.CreateCommand();
            command.CommandText = """
                ALTER TABLE CustomTabSteps DROP COLUMN Finger;
                ALTER TABLE CustomPositionOverrides DROP COLUMN LegacyLimit;
                UPDATE Tunings SET FretCount=15;
                PRAGMA user_version=0;
                CREATE TRIGGER StopUpgrade BEFORE UPDATE ON Tunings
                    BEGIN SELECT RAISE(ABORT, 'fixture'); END;
                """;
            await command.ExecuteNonQueryAsync();
            await Assert.ThrowsAsync<Microsoft.EntityFrameworkCore.DbUpdateException>(() => TheorySession.OpenAsync(cs));
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(0L, await command.ExecuteScalarAsync());
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('CustomTabSteps') WHERE name='Finger'";
            Assert.Equal(0L, await command.ExecuteScalarAsync());
            command.CommandText = "DROP TRIGGER StopUpgrade";
            await command.ExecuteNonQueryAsync();
            await using var fresh = await TheorySession.OpenAsync(cs);
            Assert.Equal("Не менять", (await fresh.Repository.GetLessonAsync("intervals")).Title);
            Assert.Equal(24, (await fresh.Repository.GetDefaultTuningAsync()).FretCount);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task UpgradesOnceAndKeepsEditsAndLegacyFretPlacement()
    {
        var folder = Directory.CreateTempSubdirectory("gamma-upgrade-");
        var file = Path.Combine(folder.FullName, "sample.db");
        var cs = new SqliteConnectionStringBuilder(GammaDatabase.FileConnectionString(file)) { Pooling = false }.ConnectionString;
        const string scale = "minor-pentatonic";
        try
        {
            await using (var original = await TheorySession.OpenAsync(cs))
            {
                var lesson = (await original.Repository.GetLessonsAsync())[0];
                await original.Repository.SaveExerciseAsync(new(scale, null, [new(0, "1"), new(3, "b3")],
                    [new(null, scale, "1", null, 5, null, 11, true, 3, true)],
                    new(scale, "1", "A", [new(0, 5, 5, "8"), new(1, 5, 5, "4")]),
                    [new(lesson.Id, "Правка", "Текст")]));
            }
            await using (var old = new SqliteConnection(cs))
            {
                await old.OpenAsync();
                using var sql = old.CreateCommand();
                sql.CommandText = """
                    PRAGMA user_version=0;
                    ALTER TABLE CustomTabSteps DROP COLUMN Finger;
                    ALTER TABLE CustomPositionOverrides DROP COLUMN LegacyLimit;
                    UPDATE Tunings SET FretCount=15;
                    DELETE FROM Positions WHERE SortOrder>5;
                    """;
                await sql.ExecuteNonQueryAsync();
            }
            for (int pass = 0; pass < 2; pass++)
            {
                await using var migrated = await TheorySession.OpenAsync(cs);
                var repo = migrated.Repository;
                Assert.Equal(35, (await repo.GetPositionsAsync()).Count);
                var data = await repo.GetPositionWorkspaceDataAsync(scale, "A", "1");
                Assert.Equal(24, data.Tuning.FretCount);
                Assert.Equal("Правка", (await repo.GetLessonsAsync())[0].Title);
                Assert.Equal(2, data.Scale.Steps.Count);
                Assert.Equal(["8", "4"], data.TabSteps.Select(s => s.Duration));
                var item = Assert.Single(data.Overrides);
                Assert.True(item.Accent);
                Assert.Equal(3, item.Finger);
                foreach (var root in RootCatalog.All)
                {
                    Assert.True(FretOverridePlacement.TryResolve(item, data.Tuning, root.PitchClass, out var fret));
                    var original = (root.PitchClass.Value + 8) % 12 + 11;
                    Assert.Equal(original > 15 ? original - 12 : original, fret);
                }
                Assert.Single(folder.GetFiles("*.bak"));
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task IndependentFormsRetainStepFingersAndAutoOverride()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var repo = session.Repository;
        foreach (var key in new[] { "caged-e", "3nps-1", "3nps-1@12" })
            await repo.SaveCustomTabAsync(new("ionian", key, null, [new(0, 5, 5, "8", 2)]));
        await repo.SaveCustomTabAsync(new("ionian", "3nps-1", "A", []));
        Assert.Empty((await repo.GetPositionWorkspaceDataAsync("ionian", "A", "3nps-1")).TabSteps);
        foreach (var key in new[] { "caged-e", "3nps-1@12" })
            Assert.Equal(2, Assert.Single((await repo.GetPositionWorkspaceDataAsync("ionian", "A", key)).TabSteps).Finger);
    }
}
