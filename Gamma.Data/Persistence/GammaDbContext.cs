using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data.Persistence;

public sealed class GammaDbContext : DbContext
{
    private readonly SqliteConnection? ownedConnection;

    public GammaDbContext(DbContextOptions<GammaDbContext> options, SqliteConnection? ownedConnection = null)
        : base(options)
    {
        this.ownedConnection = ownedConnection;
    }

    internal DbSet<TuningRow> Tunings => Set<TuningRow>();

    internal DbSet<GuitarStringRow> GuitarStrings => Set<GuitarStringRow>();

    internal DbSet<RootRow> Roots => Set<RootRow>();

    internal DbSet<ScaleCategoryRow> ScaleCategories => Set<ScaleCategoryRow>();

    internal DbSet<ScaleRow> Scales => Set<ScaleRow>();

    internal DbSet<ScaleStepRow> ScaleSteps => Set<ScaleStepRow>();

    internal DbSet<ScaleAliasRow> ScaleAliases => Set<ScaleAliasRow>();

    internal DbSet<PositionRow> Positions => Set<PositionRow>();

    internal DbSet<PositionBoxCellRow> PositionBoxCells => Set<PositionBoxCellRow>();

    internal DbSet<FretOverrideRow> FretOverrides => Set<FretOverrideRow>();

    internal DbSet<CustomTabSequenceRow> CustomTabSequences => Set<CustomTabSequenceRow>();

    internal DbSet<CustomTabStepRow> CustomTabSteps => Set<CustomTabStepRow>();

    internal DbSet<LessonRow> Lessons => Set<LessonRow>();

    internal DbSet<IntervalNameRow> IntervalNames => Set<IntervalNameRow>();

    internal DbSet<UserSettingRow> UserSettings => Set<UserSettingRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GammaDbContext).Assembly);
    }

    public override void Dispose()
    {
        base.Dispose();
        ownedConnection?.Dispose();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync().ConfigureAwait(false);
        if (ownedConnection is not null)
            await ownedConnection.DisposeAsync().ConfigureAwait(false);
    }
}
