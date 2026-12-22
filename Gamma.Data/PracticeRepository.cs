using System.Text.Json;
using Gamma.Core.Training;
using Gamma.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data;

/// <summary>Local-only history. Never part of the portable catalog or seed SQL.</summary>
public sealed class PracticeRepository(GammaDbContext context)
{
    private static readonly JsonSerializerOptions Storage = new() { IgnoreReadOnlyProperties = true };

    internal static Task InitializeAsync(GammaDbContext db, CancellationToken token) =>
        db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS PracticeRounds (
                Id INTEGER PRIMARY KEY,
                Payload TEXT NOT NULL
            )
            """, token);

    public Task AppendAsync(PracticeEntry entry, CancellationToken token = default)
    {
        var payload = JsonSerializer.Serialize(entry, Storage);
        return context.Database.ExecuteSqlAsync($"INSERT INTO PracticeRounds(Payload) VALUES ({payload})", token);
    }

    public async Task<IReadOnlyList<PracticeEntry>> ReadAsync(CancellationToken token = default)
    {
        var rows = await context.Database.SqlQueryRaw<string>("SELECT Payload AS Value FROM PracticeRounds ORDER BY Id DESC")
            .ToListAsync(token).ConfigureAwait(false);
        return rows.Select(s => JsonSerializer.Deserialize<PracticeEntry>(s)!).ToArray();
    }
}
