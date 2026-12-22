using System.Globalization;
using Gamma.Core.Themes;
using Gamma.Core.Theory;
using Gamma.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data.Seeding;

public static class DatabaseSeeder
{
    public static async Task SeedIfEmptyAsync(GammaDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await context.Scales.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            // Install only missing chord lessons. Existing titles, text and ordering belong to the user.
            var ids = await context.Lessons.Select(l => l.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            int first = TheorySeed.Lessons.Length - TheorySeed.ChordLessons.Length;
            var missing = TheorySeed.ChordLessons.Select((lesson, i) => CreateLesson(lesson, first + i))
                .Where(row => !ids.Contains(row.Id)).ToArray();
            if (missing.Length == 0)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            context.Lessons.AddRange(missing);
        }
        else AddSeed(context);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        context.ChangeTracker.Clear();
    }

    private static void AddSeed(GammaDbContext context)
    {
        var inlays = string.Join(',', Fretboard.InlayFrets);
        context.Tunings.Add(new TuningRow
        {
            Id = Fretboard.StandardTuningId,
            Name = "Standard",
            FretCount = Fretboard.FretCount,
            InlayFrets = inlays,
            IsDefault = true,
            Strings = Fretboard.StandardStrings
                .Select((guitarString, index) => new GuitarStringRow
                {
                    StringIndex = index,
                    StringId = guitarString.Id,
                    Name = guitarString.Name,
                    Midi = guitarString.Midi,
                })
                .ToList(),
        });

        context.Roots.AddRange(RootCatalog.All.Select(root => new RootRow
        {
            Id = root.Id,
            PitchClass = root.PitchClass.Value,
            UseFlats = root.UseFlats,
            SortOrder = root.SortOrder,
        }));

        context.ScaleCategories.AddRange(TheorySeed.Categories.Select((category, index) => new ScaleCategoryRow
        {
            Id = category.Id,
            NameRu = category.NameRu,
            SortOrder = index,
        }));

        for (var index = 0; index < TheorySeed.Scales.Count; index++)
        {
            var scale = TheorySeed.Scales[index];
            context.Scales.Add(new ScaleRow
            {
                Id = scale.Id,
                CategoryId = scale.CategoryId,
                NameRu = scale.NameRu,
                NameEn = scale.NameEn,
                Character = scale.Character,
                GuitarUse = scale.GuitarUse,
                Source = scale.Source,
                RelativeHintTemplate = scale.RelativeHintTemplate,
                RelativePcOffset = scale.RelativePcOffset,
                SortOrder = index,
                Steps = scale.Steps
                    .Select((step, stepOrder) => new ScaleStepRow
                    {
                        StepOrder = stepOrder,
                        SemitoneOffset = step.SemitoneOffset,
                        DegreeLabel = step.DegreeLabel,
                    })
                    .ToList(),
            });
        }

        context.ScaleAliases.AddRange(TheorySeed.Aliases.Select(alias => new ScaleAliasRow
        {
            Alias = alias.Alias,
            ScaleId = alias.ScaleId,
        }));

        context.Positions.AddRange(PositionCatalog.All.Select(position => new PositionRow
        {
            Id = position.Id,
            NameRu = position.NameRu,
            SortOrder = position.SortOrder,
            BoxIndex = position.BoxIndex,
        }));

        for (var box = 0; box < TheorySeed.PentBoxes.Length; box++)
        {
            var positionId = (box + 1).ToString(CultureInfo.InvariantCulture);
            var shape = TheorySeed.PentBoxes[box];
            for (var lowString = 0; lowString < shape.Length; lowString++)
            {
                var offsets = shape[lowString];
                var stringIndex = Fretboard.LowStringToTabIndex[lowString];
                for (var order = 0; order < offsets.Length; order++)
                {
                    context.PositionBoxCells.Add(new PositionBoxCellRow
                    {
                        PositionId = positionId,
                        LowStringIndex = lowString,
                        StringIndex = stringIndex,
                        FretOffset = offsets[order],
                        SortOrder = order,
                    });
                }
            }
        }

        context.Lessons.AddRange(TheorySeed.Lessons.Select(CreateLesson));

        context.IntervalNames.AddRange(TheorySeed.IntervalNames.Select((name, offset) => new IntervalNameRow
        {
            SemitoneOffset = offset,
            Name = name,
        }));

        AddSetting(context, UserSettingKeys.Theme, ThemeCatalog.DefaultId);
        AddSetting(context, UserSettingKeys.Bpm, UserSettingDefaults.Bpm.ToString(CultureInfo.InvariantCulture));
        AddSetting(context, UserSettingKeys.Loop, "true");
        AddSetting(context, UserSettingKeys.Metronome, "false");
        AddSetting(context, UserSettingKeys.MusicVolume, UserSettingDefaults.MusicVolume.ToString(CultureInfo.InvariantCulture));
        AddSetting(context, UserSettingKeys.ClickSounds, UserSettingDefaults.ClickSounds);
    }

    private static LessonRow CreateLesson(LessonSeed lesson, int index) =>
        new() { Id = lesson.Id, Title = lesson.Title, Body = lesson.Body, SortOrder = index };

    private static void AddSetting(GammaDbContext context, string key, string value) =>
        context.UserSettings.Add(new UserSettingRow { Key = key, Value = value });
}
