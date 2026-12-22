using Gamma.Core.Theory;
using Gamma.Data.Persistence;

namespace Gamma.Data;

public sealed class TheorySession : IAsyncDisposable
{
    private readonly GammaDbContext context;

    private TheorySession(GammaDbContext context)
    {
        this.context = context;
        Repository = new TheoryRepository(context);
        Practice = new PracticeRepository(context);
        Calculator = new TheoryCalculator(Repository);
    }

    public PracticeRepository Practice { get; }

    public ITheoryRepository Repository { get; }

    public TheoryCalculator Calculator { get; }

    public static async Task<TheorySession> OpenAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        var context = await GammaDatabase.OpenAndSeedAsync(connectionString, cancellationToken).ConfigureAwait(false);
        return new TheorySession(context);
    }

    public static Task<TheorySession> OpenMemoryAsync(CancellationToken cancellationToken = default) =>
        OpenAsync(GammaDatabase.InMemoryConnectionString, cancellationToken);

    public static async Task<TheorySession> OpenProjectAsync(CancellationToken cancellationToken = default)
    {
        var context = await GammaDatabase.OpenProjectDatabaseAsync(cancellationToken).ConfigureAwait(false);
        return new TheorySession(context);
    }

    public Task ExportSeedAsync(string path, CancellationToken cancellationToken = default) =>
        Seeding.SeedSqlExporter.ExportToFileAsync(context, path, cancellationToken);

    public ValueTask DisposeAsync() => context.DisposeAsync();
}
