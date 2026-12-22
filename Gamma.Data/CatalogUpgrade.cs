using Gamma.Core.Theory;
using Gamma.Data.Persistence;
using Gamma.Data.Seeding;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gamma.Data;

internal static class CatalogUpgrade
{
    private static async Task EnsureLocalSchemaAsync(GammaDbContext context, CancellationToken token)
    {
        await GammaDatabase.EnsureCustomTabKeyIndexAsync(context, token);
        await PracticeRepository.InitializeAsync(context, token);
    }

    internal static async Task ApplyAsync(GammaDbContext context, CancellationToken token)
    {
        var db = context.Database;
        await db.OpenConnectionAsync(token);
        try
        {
            var connection = (SqliteConnection)db.GetDbConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            var version = Convert.ToInt32(await command.ExecuteScalarAsync(token));
            if (version > 1)
                throw new InvalidOperationException("База создана более новой версией Gamma.");
            if (version == 1)
            {
                // SQL exports intentionally omit the practice table.
                await EnsureLocalSchemaAsync(context, token);
                return;
            }

            var existing = await context.Scales.AnyAsync(token);
            if (existing && connection.DataSource is { Length: > 0 } path && path != ":memory:")
            {
                var file = $"{path}.{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bak";
                await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder
                    { DataSource = file, Pooling = false }.ConnectionString);
                await backup.OpenAsync(token);
                connection.BackupDatabase(backup);
            }

            await using var tx = await db.BeginTransactionAsync(token);
            command.Transaction = (SqliteTransaction)tx.GetDbTransaction();
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('CustomTabSteps') WHERE name='Finger'";
            if (Convert.ToInt32(await command.ExecuteScalarAsync(token)) == 0)
                await db.ExecuteSqlRawAsync("ALTER TABLE CustomTabSteps ADD COLUMN Finger INTEGER", token);
            command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('CustomPositionOverrides') WHERE name='LegacyLimit'";
            if (Convert.ToInt32(await command.ExecuteScalarAsync(token)) == 0)
            {
                await db.ExecuteSqlRawAsync("ALTER TABLE CustomPositionOverrides ADD COLUMN LegacyLimit INTEGER", token);
                await db.ExecuteSqlRawAsync("""
                    UPDATE CustomPositionOverrides SET LegacyLimit =
                      (SELECT FretCount FROM Tunings WHERE IsDefault=1 LIMIT 1)
                    """, token);
            }

            if (existing)
            {
                var tuning = await context.Tunings.SingleAsync(t => t.Id == Fretboard.StandardTuningId, token);
                tuning.FretCount = Fretboard.FretCount;
                tuning.InlayFrets = string.Join(',', Fretboard.InlayFrets);
                var keys = (await context.Positions.Select(p => p.Id).ToListAsync(token)).ToHashSet();
                foreach (var form in PositionCatalog.All.Where(p => !keys.Contains(p.Id)))
                    context.Positions.Add(new PositionRow
                    {
                        Id = form.Id, NameRu = form.NameRu, SortOrder = form.SortOrder, BoxIndex = form.BoxIndex,
                    });

                foreach (var seed in TheorySeed.Scales.Where(s => s.Id is "blues-minor" or "blues-major"))
                {
                    var previous = seed.Id == "blues-minor"
                        ? "Относительная мажорная пентатоника — {note} (те же ноты, тоника на b3)."
                        : "Относительная минорная пентатоника — {note} (те же ноты, тоника на 6).";
                    var row = await context.Scales.SingleOrDefaultAsync(s => s.Id == seed.Id, token);
                    if (row?.RelativeHintTemplate == previous)
                        row.RelativeHintTemplate = seed.RelativeHintTemplate;
                }
                await context.SaveChangesAsync(token);
            }
            await EnsureLocalSchemaAsync(context, token);
            command.CommandText = "PRAGMA foreign_key_check";
            if (await command.ExecuteScalarAsync(token) != null)
                throw new InvalidOperationException("Нарушена целостность базы Gamma.");
            await db.ExecuteSqlRawAsync("PRAGMA user_version = 1", token);
            await tx.CommitAsync(token);
            context.ChangeTracker.Clear();
        }
        finally
        {
            await db.CloseConnectionAsync();
        }
    }
}
