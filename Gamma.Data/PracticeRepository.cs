using System.Globalization;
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
            );
            CREATE TABLE IF NOT EXISTS RhythmRounds (
                Id INTEGER PRIMARY KEY,
                Payload TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ChordPractice (
                UtcDay INTEGER PRIMARY KEY,
                FirstUtc INTEGER NOT NULL,
                LastUtc INTEGER NOT NULL
            );
            INSERT OR IGNORE INTO UserSettings ("Key", "Value")
            VALUES ('local.xpTrackingSince', strftime('%s', 'now'));
            """, token);

    // Keep the first launch of the decay rules local. Never deduct for earlier
    // time off or rewrite old rhythm payloads that did not have a timestamp.
    public async Task<DateTimeOffset> ReadTrackingSinceAsync(CancellationToken token = default)
    {
        var value = await context.UserSettings.Where(s => s.Key == "local.xpTrackingSince")
            .Select(s => s.Value).SingleAsync(token).ConfigureAwait(false);
        return DateTimeOffset.FromUnixTimeSeconds(long.Parse(value, CultureInfo.InvariantCulture));
    }

    // Chord checks don't award XP. Keeping the first and last check per day
    // preserves all multi-day gaps without storing each individual strum.
    public Task AppendChordCheckAsync(DateTimeOffset played, CancellationToken token = default)
    {
        var time = played.ToUnixTimeSeconds();
        return context.Database.ExecuteSqlAsync($"""
            INSERT INTO ChordPractice(UtcDay, FirstUtc, LastUtc) VALUES ({time / 86400}, {time}, {time})
            ON CONFLICT(UtcDay) DO UPDATE SET
                FirstUtc = MIN(FirstUtc, excluded.FirstUtc), LastUtc = MAX(LastUtc, excluded.LastUtc)
            """, token);
    }

    public async Task<IReadOnlyList<DateTimeOffset>> ReadChordChecksAsync(CancellationToken token = default)
    {
        var times = await context.Database.SqlQueryRaw<long>("""
            SELECT FirstUtc AS Value FROM ChordPractice UNION SELECT LastUtc AS Value FROM ChordPractice
            ORDER BY Value
            """).ToListAsync(token).ConfigureAwait(false);
        return times.Select(DateTimeOffset.FromUnixTimeSeconds).ToArray();
    }

    public Task AppendAsync(PracticeEntry entry, CancellationToken token = default)
    {
        var payload = JsonSerializer.Serialize(entry, Storage);
        return context.Database.ExecuteSqlAsync($"INSERT INTO PracticeRounds(Payload) VALUES ({payload})", token);
    }

    public Task AppendRhythmAsync(RhythmRound round, CancellationToken token = default)
    {
        var payload = JsonSerializer.Serialize(round with { Date = round.Date ?? DateTimeOffset.UtcNow }, Storage);
        return context.Database.ExecuteSqlAsync($"INSERT INTO RhythmRounds(Payload) VALUES ({payload})", token);
    }

    public async Task<IReadOnlyList<RhythmRound>> ReadRhythmAsync(CancellationToken token = default)
    {
        var rows = await context.Database.SqlQueryRaw<string>("SELECT Payload AS Value FROM RhythmRounds ORDER BY Id DESC")
            .ToListAsync(token).ConfigureAwait(false);
        return rows.Select(s => JsonSerializer.Deserialize<RhythmRound>(s)!).ToArray();
    }

    public async Task<IReadOnlyList<PracticeEntry>> ReadAsync(CancellationToken token = default)
    {
        var rows = await context.Database.SqlQueryRaw<string>("SELECT Payload AS Value FROM PracticeRounds ORDER BY Id DESC")
            .ToListAsync(token).ConfigureAwait(false);
        return rows.Select(s => JsonSerializer.Deserialize<PracticeEntry>(s)!).ToArray();
    }
}
