using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gamma.Data.Persistence;

internal sealed class TuningRowConfiguration : IEntityTypeConfiguration<TuningRow>
{
    public void Configure(EntityTypeBuilder<TuningRow> builder)
    {
        builder.ToTable("Tunings");
        builder.HasKey(row => row.Id);
        builder.HasMany(row => row.Strings)
            .WithOne(row => row.Tuning)
            .HasForeignKey(row => row.TuningId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class GuitarStringRowConfiguration : IEntityTypeConfiguration<GuitarStringRow>
{
    public void Configure(EntityTypeBuilder<GuitarStringRow> builder)
    {
        builder.ToTable("GuitarStrings");
        builder.HasKey(row => new { row.TuningId, row.StringIndex });
    }
}

internal sealed class RootRowConfiguration : IEntityTypeConfiguration<RootRow>
{
    public void Configure(EntityTypeBuilder<RootRow> builder)
    {
        builder.ToTable("Roots");
        builder.HasKey(row => row.Id);
    }
}

internal sealed class ScaleCategoryRowConfiguration : IEntityTypeConfiguration<ScaleCategoryRow>
{
    public void Configure(EntityTypeBuilder<ScaleCategoryRow> builder)
    {
        builder.ToTable("ScaleCategories");
        builder.HasKey(row => row.Id);
        builder.HasMany(row => row.Scales)
            .WithOne(row => row.Category)
            .HasForeignKey(row => row.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ScaleRowConfiguration : IEntityTypeConfiguration<ScaleRow>
{
    public void Configure(EntityTypeBuilder<ScaleRow> builder)
    {
        builder.ToTable("Scales");
        builder.HasKey(row => row.Id);
        builder.HasMany(row => row.Steps)
            .WithOne(row => row.Scale)
            .HasForeignKey(row => row.ScaleId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(row => row.Aliases)
            .WithOne(row => row.Scale)
            .HasForeignKey(row => row.ScaleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ScaleStepRowConfiguration : IEntityTypeConfiguration<ScaleStepRow>
{
    public void Configure(EntityTypeBuilder<ScaleStepRow> builder)
    {
        builder.ToTable("ScaleSteps");
        builder.HasKey(row => new { row.ScaleId, row.StepOrder });
    }
}

internal sealed class ScaleAliasRowConfiguration : IEntityTypeConfiguration<ScaleAliasRow>
{
    public void Configure(EntityTypeBuilder<ScaleAliasRow> builder)
    {
        builder.ToTable("ScaleAliases");
        builder.HasKey(row => row.Alias);
    }
}

internal sealed class PositionRowConfiguration : IEntityTypeConfiguration<PositionRow>
{
    public void Configure(EntityTypeBuilder<PositionRow> builder)
    {
        builder.ToTable("Positions");
        builder.HasKey(row => row.Id);
        builder.HasMany(row => row.BoxCells)
            .WithOne(row => row.Position)
            .HasForeignKey(row => row.PositionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PositionBoxCellRowConfiguration : IEntityTypeConfiguration<PositionBoxCellRow>
{
    public void Configure(EntityTypeBuilder<PositionBoxCellRow> builder)
    {
        builder.ToTable("PositionBoxCells");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedOnAdd();
    }
}

internal sealed class FretOverrideRowConfiguration : IEntityTypeConfiguration<FretOverrideRow>
{
    public void Configure(EntityTypeBuilder<FretOverrideRow> builder)
    {
        builder.ToTable("CustomPositionOverrides");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedOnAdd();
        builder.Property(row => row.Accent).HasDefaultValue(false);
        builder.HasOne<ScaleRow>()
            .WithMany()
            .HasForeignKey(row => row.ScaleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PositionRow>()
            .WithMany()
            .HasForeignKey(row => row.PositionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RootRow>()
            .WithMany()
            .HasForeignKey(row => row.RootId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomTabSequenceRowConfiguration : IEntityTypeConfiguration<CustomTabSequenceRow>
{
    public void Configure(EntityTypeBuilder<CustomTabSequenceRow> builder)
    {
        builder.ToTable("CustomTabSequences");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedOnAdd();
        builder.HasMany(row => row.Steps)
            .WithOne(row => row.Sequence)
            .HasForeignKey(row => row.SequenceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ScaleRow>()
            .WithMany()
            .HasForeignKey(row => row.ScaleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PositionRow>()
            .WithMany()
            .HasForeignKey(row => row.PositionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RootRow>()
            .WithMany()
            .HasForeignKey(row => row.RootId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CustomTabStepRowConfiguration : IEntityTypeConfiguration<CustomTabStepRow>
{
    public void Configure(EntityTypeBuilder<CustomTabStepRow> builder)
    {
        builder.ToTable("CustomTabSteps");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedOnAdd();
    }
}

internal sealed class LessonRowConfiguration : IEntityTypeConfiguration<LessonRow>
{
    public void Configure(EntityTypeBuilder<LessonRow> builder)
    {
        builder.ToTable("TheoryLessons");
        builder.HasKey(row => row.Id);
    }
}

internal sealed class IntervalNameRowConfiguration : IEntityTypeConfiguration<IntervalNameRow>
{
    public void Configure(EntityTypeBuilder<IntervalNameRow> builder)
    {
        builder.ToTable("IntervalNames");
        builder.HasKey(row => row.SemitoneOffset);
        builder.Property(row => row.SemitoneOffset).ValueGeneratedNever();
    }
}

internal sealed class UserSettingRowConfiguration : IEntityTypeConfiguration<UserSettingRow>
{
    public void Configure(EntityTypeBuilder<UserSettingRow> builder)
    {
        builder.ToTable("UserSettings");
        builder.HasKey(row => row.Key);
        builder.Property(row => row.Key).HasColumnName("Key");
    }
}
