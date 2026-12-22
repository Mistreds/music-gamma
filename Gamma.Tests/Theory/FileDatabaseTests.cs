using Gamma.Data;
using Microsoft.Data.Sqlite;

namespace Gamma.Tests.Theory;

public sealed class FileDatabaseTests
{
    [Fact]
    public void InMemoryConnectionStringUsesMemoryDataSource()
    {
        Assert.Contains("Data Source=:memory:", GammaDatabase.InMemoryConnectionString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectDatabase_SeedsAndExportsSql()
    {
        var databasePath = GammaPaths.DatabaseFile;
        var seedPath = GammaPaths.SeedSqlFile;
        DeleteQuietly(databasePath);
        DeleteQuietly(databasePath + "-wal");
        DeleteQuietly(databasePath + "-shm");

        await using (var session = await TheorySession.OpenProjectAsync())
        {
            var scales = await session.Repository.GetScalesAsync();
            var lessons = await session.Repository.GetLessonsAsync();
            var roots = await session.Repository.GetRootsAsync();
            var intervals = await session.Repository.GetIntervalNamesAsync();
            var positions = await session.Repository.GetPositionsAsync();
            var tuning = await session.Repository.GetDefaultTuningAsync();
            var boxCells = 0;
            foreach (var position in positions.Where(item => item.BoxIndex is not null))
                boxCells += (await session.Repository.GetPositionBoxCellsAsync(position.Id)).Count;

            Assert.Equal(20, scales.Count);
            Assert.Equal("Минорная пентатоника", scales[0].NameRu);
            Assert.Equal(14, lessons.Count);
            Assert.Contains(lessons, lesson => lesson.Id == "chord-seventh");
            Assert.Equal("intervals", lessons[0].Id);
            Assert.Equal(14, roots.Count);
            Assert.Equal(12, intervals.Count);
            Assert.Equal("ч5", intervals[7].Name);
            Assert.Equal(35, positions.Count);
            Assert.Equal(60, boxCells);
            Assert.Equal(24, tuning.FretCount);
            Assert.Equal([3, 5, 7, 9, 12, 15, 17, 19, 21, 24], tuning.InlayFrets);
            Assert.Equal([64, 59, 55, 50, 45, 40], tuning.Strings.Select(item => item.Midi));

            await session.ExportSeedAsync(seedPath);
        }

        Assert.True(File.Exists(databasePath));
        var sql = await File.ReadAllTextAsync(seedPath);
        Assert.Contains("minor-pentatonic", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE", sql, StringComparison.Ordinal);
        Assert.Contains("TheoryLessons", sql, StringComparison.Ordinal);

        await using (var restored = new SqliteConnection(GammaDatabase.InMemoryConnectionString))
        {
            await restored.OpenAsync();
            using var command = restored.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
            command.CommandText = "PRAGMA foreign_key_check";
            Assert.Null(await command.ExecuteScalarAsync());
            command.CommandText = "SELECT COUNT(*) FROM Positions";
            Assert.Equal(35L, await command.ExecuteScalarAsync());
            command.CommandText = "SELECT COUNT(*) FROM Scales";
            Assert.Equal(20L, await command.ExecuteScalarAsync());
            command.CommandText = "SELECT FretCount FROM Tunings WHERE IsDefault=1";
            Assert.Equal(24L, await command.ExecuteScalarAsync());
            command.CommandText = """
                INSERT INTO CustomTabSequences(ScaleId, PositionId, RootId)
                VALUES ('ionian', 'caged-e', NULL)
                """;
            await command.ExecuteNonQueryAsync();
            var duplicate = await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync());
            Assert.Equal(19, duplicate.SqliteErrorCode);
        }

        await using var reopened = await TheorySession.OpenProjectAsync();
        var persisted = await reopened.Repository.GetScalesAsync();
        Assert.Equal(20, persisted.Count);
    }

    private static void DeleteQuietly(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}
