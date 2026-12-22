using Gamma.Data.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data;

public static class GammaPaths
{
    public static string SolutionDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Gamma.sln")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Gamma.sln from the application base directory.");
    }

    public static string DataDirectory => Path.Combine(SolutionDirectory(), "Data");

    public static string DatabaseFile => Path.Combine(DataDirectory, "gamma.db");

    public static string SeedSqlFile => Path.Combine(DataDirectory, "seed.sql");
}

public static class GammaDatabase
{
    public static string InMemoryConnectionString { get; } = new SqliteConnectionStringBuilder
    {
        DataSource = ":memory:",
        ForeignKeys = true,
        Pooling = false,
    }.ConnectionString;

    public static string FileConnectionString(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        return new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
        }.ConnectionString;
    }

    public static async Task<GammaDbContext> OpenAndSeedAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var context = await CreateContextAsync(connectionString, cancellationToken).ConfigureAwait(false);
        try
        {
            await context.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
            await EnsureCustomTabKeyIndexAsync(context, cancellationToken).ConfigureAwait(false);
            await Seeding.DatabaseSeeder.SeedIfEmptyAsync(context, cancellationToken).ConfigureAwait(false);
            return context;
        }
        catch
        {
            await context.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public static async Task<GammaDbContext> OpenProjectDatabaseAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(GammaPaths.DataDirectory);
        return await OpenAndSeedAsync(FileConnectionString(GammaPaths.DatabaseFile), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<GammaDbContext> CreateContextAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        if (!UsesMemoryDataSource(connectionString))
        {
            var options = new DbContextOptionsBuilder<GammaDbContext>().UseSqlite(connectionString).Options;
            return new GammaDbContext(options);
        }

        var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        var memoryOptions = new DbContextOptionsBuilder<GammaDbContext>().UseSqlite(connection).Options;
        return new GammaDbContext(memoryOptions, connection);
    }

    private static bool UsesMemoryDataSource(string connectionString) =>
        connectionString.Contains("Data Source=:memory:", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// SQLite unique indexes treat NULL as distinct, so the tab key is the expression IFNULL(RootId, '').
    /// Fluent API cannot declare that expression index.
    /// </summary>
    private static Task EnsureCustomTabKeyIndexAsync(GammaDbContext context, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS UX_CustomTabSequences_Key
            ON CustomTabSequences(ScaleId, PositionId, IFNULL(RootId, ''))
            """,
            cancellationToken);
}
