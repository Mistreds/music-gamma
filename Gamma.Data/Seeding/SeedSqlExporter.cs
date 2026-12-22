using System.Globalization;
using System.Text;
using Gamma.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data.Seeding;

public static class SeedSqlExporter
{
    private static readonly string[] Tables =
    [
        "Tunings",
        "GuitarStrings",
        "Roots",
        "ScaleCategories",
        "Scales",
        "ScaleSteps",
        "ScaleAliases",
        "Positions",
        "PositionBoxCells",
        "CustomPositionOverrides",
        "CustomTabSequences",
        "CustomTabSteps",
        "TheoryLessons",
        "IntervalNames",
        "UserSettings",
    ];

    public static async Task<string> ExportAsync(GammaDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var builder = new StringBuilder();
        builder.AppendLine("-- GAMMA theory seed. Generated from the live SQLite database.");
        builder.AppendLine("PRAGMA foreign_keys = OFF;");
        builder.AppendLine("BEGIN;");

        for (var index = Tables.Length - 1; index >= 0; index--)
            builder.Append("DROP TABLE IF EXISTS ").Append(QuoteIdent(Tables[index])).AppendLine(";");

        builder.AppendLine(context.Database.GenerateCreateScript().TrimEnd());
        builder.AppendLine(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_CustomTabSequences_Key" ON "CustomTabSequences" ("ScaleId", "PositionId", IFNULL("RootId", ''));
            """);

        await AppendRowsAsync(context, builder, cancellationToken).ConfigureAwait(false);

        builder.AppendLine("PRAGMA user_version = 1;");
        builder.AppendLine("COMMIT;");
        builder.AppendLine("PRAGMA foreign_keys = ON;");
        return builder.ToString();
    }

    public static async Task ExportToFileAsync(
        GammaDbContext context,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var sql = await ExportAsync(context, cancellationToken).ConfigureAwait(false);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, sql, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task AppendRowsAsync(GammaDbContext context, StringBuilder builder, CancellationToken cancellationToken)
    {
        foreach (var tuning in await context.Tunings.AsNoTracking().OrderBy(row => row.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "Tunings",
                ("Id", Text(tuning.Id)),
                ("Name", Text(tuning.Name)),
                ("FretCount", Int(tuning.FretCount)),
                ("InlayFrets", Text(tuning.InlayFrets)),
                ("IsDefault", Bool(tuning.IsDefault)));
        }

        foreach (var row in await context.GuitarStrings.AsNoTracking().OrderBy(row => row.TuningId).ThenBy(row => row.StringIndex).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "GuitarStrings",
                ("TuningId", Text(row.TuningId)),
                ("StringIndex", Int(row.StringIndex)),
                ("StringId", Text(row.StringId)),
                ("Name", Text(row.Name)),
                ("Midi", Int(row.Midi)));
        }

        foreach (var row in await context.Roots.AsNoTracking().OrderBy(row => row.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "Roots",
                ("Id", Text(row.Id)),
                ("PitchClass", Int(row.PitchClass)),
                ("UseFlats", Bool(row.UseFlats)),
                ("SortOrder", Int(row.SortOrder)));
        }

        foreach (var row in await context.ScaleCategories.AsNoTracking().OrderBy(row => row.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "ScaleCategories",
                ("Id", Text(row.Id)),
                ("NameRu", Text(row.NameRu)),
                ("SortOrder", Int(row.SortOrder)));
        }

        foreach (var row in await context.Scales.AsNoTracking().OrderBy(row => row.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "Scales",
                ("Id", Text(row.Id)),
                ("CategoryId", Text(row.CategoryId)),
                ("NameRu", Text(row.NameRu)),
                ("NameEn", Text(row.NameEn)),
                ("Character", Text(row.Character)),
                ("GuitarUse", Text(row.GuitarUse)),
                ("Source", Text(row.Source)),
                ("RelativeHintTemplate", Text(row.RelativeHintTemplate)),
                ("RelativePcOffset", Int(row.RelativePcOffset)),
                ("SortOrder", Int(row.SortOrder)));
        }

        foreach (var row in await context.ScaleSteps.AsNoTracking().OrderBy(row => row.ScaleId).ThenBy(row => row.StepOrder).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "ScaleSteps",
                ("ScaleId", Text(row.ScaleId)),
                ("StepOrder", Int(row.StepOrder)),
                ("SemitoneOffset", Int(row.SemitoneOffset)),
                ("DegreeLabel", Text(row.DegreeLabel)));
        }

        foreach (var row in await context.ScaleAliases.AsNoTracking().OrderBy(row => row.Alias).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "ScaleAliases",
                ("Alias", Text(row.Alias)),
                ("ScaleId", Text(row.ScaleId)));
        }

        foreach (var row in await context.Positions.AsNoTracking().OrderBy(row => row.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "Positions",
                ("Id", Text(row.Id)),
                ("NameRu", Text(row.NameRu)),
                ("SortOrder", Int(row.SortOrder)),
                ("BoxIndex", Int(row.BoxIndex)));
        }

        foreach (var row in await context.PositionBoxCells.AsNoTracking()
                     .OrderBy(row => row.PositionId)
                     .ThenBy(row => row.LowStringIndex)
                     .ThenBy(row => row.SortOrder)
                     .ThenBy(row => row.Id)
                     .ToListAsync(cancellationToken)
                     .ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "PositionBoxCells",
                ("Id", Long(row.Id)),
                ("PositionId", Text(row.PositionId)),
                ("LowStringIndex", Int(row.LowStringIndex)),
                ("StringIndex", Int(row.StringIndex)),
                ("FretOffset", Int(row.FretOffset)),
                ("SortOrder", Int(row.SortOrder)));
        }

        foreach (var row in await context.FretOverrides.AsNoTracking().OrderBy(row => row.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "CustomPositionOverrides",
                ("Id", Long(row.Id)),
                ("ScaleId", Text(row.ScaleId)),
                ("PositionId", Text(row.PositionId)),
                ("RootId", Text(row.RootId)),
                ("StringIndex", Int(row.StringIndex)),
                ("Fret", Int(row.Fret)),
                ("FretOffset", Int(row.FretOffset)),
                ("IsEnabled", Bool(row.IsEnabled)),
                ("Finger", Int(row.Finger)),
                ("LegacyLimit", Int(row.LegacyLimit)),
                ("Accent", Bool(row.Accent)));
        }

        foreach (var row in await context.CustomTabSequences.AsNoTracking().OrderBy(row => row.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "CustomTabSequences",
                ("Id", Long(row.Id)),
                ("ScaleId", Text(row.ScaleId)),
                ("PositionId", Text(row.PositionId)),
                ("RootId", Text(row.RootId)));
        }

        foreach (var row in await context.CustomTabSteps.AsNoTracking().OrderBy(row => row.SequenceId).ThenBy(row => row.StepOrder).ThenBy(row => row.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "CustomTabSteps",
                ("Id", Long(row.Id)),
                ("SequenceId", Long(row.SequenceId)),
                ("StepOrder", Int(row.StepOrder)),
                ("StringIndex", Int(row.StringIndex)),
                ("Fret", Int(row.Fret)),
                ("Finger", Int(row.Finger)),
                ("Duration", Text(row.Duration)));
        }

        foreach (var row in await context.Lessons.AsNoTracking().OrderBy(row => row.SortOrder).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "TheoryLessons",
                ("Id", Text(row.Id)),
                ("Title", Text(row.Title)),
                ("Body", Text(row.Body)),
                ("SortOrder", Int(row.SortOrder)));
        }

        foreach (var row in await context.IntervalNames.AsNoTracking().OrderBy(row => row.SemitoneOffset).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "IntervalNames",
                ("SemitoneOffset", Int(row.SemitoneOffset)),
                ("Name", Text(row.Name)));
        }

        foreach (var row in await context.UserSettings.AsNoTracking().Where(s => !s.Key.StartsWith("local.")).OrderBy(row => row.Key).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            AppendInsert(
                builder,
                "UserSettings",
                ("Key", Text(row.Key)),
                ("Value", Text(row.Value)));
        }
    }

    private static void AppendInsert(StringBuilder builder, string table, params (string Column, string Sql)[] values)
    {
        builder.Append("INSERT INTO ").Append(QuoteIdent(table)).Append(" (");
        builder.Append(string.Join(", ", values.Select(value => QuoteIdent(value.Column))));
        builder.Append(") VALUES (");
        builder.Append(string.Join(", ", values.Select(value => value.Sql)));
        builder.AppendLine(");");
    }

    private static string Text(string? value) =>
        value is null ? "NULL" : "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Int(int? value) => value is null ? "NULL" : Int(value.Value);

    private static string Long(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Bool(bool value) => value ? "1" : "0";

    private static string QuoteIdent(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
