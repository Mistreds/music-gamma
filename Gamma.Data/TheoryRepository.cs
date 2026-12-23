using System.Globalization;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Data;

public sealed partial class TheoryRepository(GammaDbContext context) : ITheoryRepository
{
    public async Task<ScaleEntity> GetScaleAsync(string scaleId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        var resolved = await FindScaleIdAsync(scaleId, cancellationToken).ConfigureAwait(false)
            ?? await FirstScaleIdAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The theory database has no scales.");
        return await LoadScaleAsync(resolved, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Scale '{resolved}' was not found.");
    }

    public async Task<IReadOnlyList<ScaleEntity>> GetScalesAsync(CancellationToken cancellationToken = default)
    {
        var scales = await context.Scales.AsNoTracking()
            .Include(scale => scale.Steps)
            .OrderBy(scale => scale.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return scales.Select(MapScale).ToArray();
    }

    public async Task<IReadOnlyList<RootEntity>> GetRootsAsync(CancellationToken cancellationToken = default)
    {
        var roots = await context.Roots.AsNoTracking()
            .OrderBy(root => root.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return roots.Select(static root => new RootEntity(root.Id, new PitchClass(root.PitchClass), root.UseFlats, root.SortOrder)).ToArray();
    }

    public async Task<IReadOnlyList<ScaleCategoryEntity>> GetScaleCategoriesAsync(CancellationToken cancellationToken = default)
    {
        var categories = await context.ScaleCategories.AsNoTracking()
            .OrderBy(category => category.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return categories.Select(static category => new ScaleCategoryEntity(category.Id, category.NameRu, category.SortOrder)).ToArray();
    }

    public async Task<TuningEntity> GetDefaultTuningAsync(CancellationToken cancellationToken = default)
    {
        var tuning = await context.Tunings.AsNoTracking()
            .Include(item => item.Strings)
            .Where(item => item.IsDefault)
            .OrderBy(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (tuning is null)
            throw new InvalidOperationException("The theory database has no default tuning.");

        return MapTuning(tuning);
    }

    public async Task<IReadOnlyList<PositionEntity>> GetPositionsAsync(CancellationToken cancellationToken = default)
    {
        var positions = await context.Positions.AsNoTracking()
            .OrderBy(position => position.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return positions.Select(static position => new PositionEntity(position.Id, position.NameRu, position.SortOrder, position.BoxIndex)).ToArray();
    }

    public async Task<IReadOnlyList<PositionBoxCellEntity>> GetPositionBoxCellsAsync(
        string positionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(positionId);
        var cells = await context.PositionBoxCells.AsNoTracking()
            .Where(cell => cell.PositionId == positionId)
            .OrderBy(cell => cell.LowStringIndex)
            .ThenBy(cell => cell.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return cells.Select(static cell => new PositionBoxCellEntity(
            cell.PositionId,
            cell.LowStringIndex,
            cell.StringIndex,
            cell.FretOffset,
            cell.SortOrder)).ToArray();
    }

    public async Task<IReadOnlyList<IntervalNameEntity>> GetIntervalNamesAsync(CancellationToken cancellationToken = default)
    {
        var names = await context.IntervalNames.AsNoTracking()
            .OrderBy(name => name.SemitoneOffset)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return names.Select(static name => new IntervalNameEntity(name.SemitoneOffset, name.Name)).ToArray();
    }

    public async Task<IReadOnlyList<LessonEntity>> GetLessonsAsync(CancellationToken cancellationToken = default)
    {
        var lessons = await context.Lessons.AsNoTracking()
            .OrderBy(lesson => lesson.SortOrder)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return lessons.Select(MapLesson).ToArray();
    }

    public async Task<LessonEntity> GetLessonAsync(string lessonId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lessonId);
        var lesson = await context.Lessons.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == lessonId, cancellationToken)
            .ConfigureAwait(false);
        return lesson is null
            ? throw new InvalidOperationException($"Lesson '{lessonId}' was not found.")
            : MapLesson(lesson);
    }

    public async Task<UserSettingsEntity> GetUserSettingsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await context.UserSettings.AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var values = rows.ToDictionary(row => row.Key, row => row.Value, StringComparer.Ordinal);
        return new UserSettingsEntity(
            ReadString(values, UserSettingKeys.Theme, UserSettingDefaults.ThemeId),
            ReadInt(values, UserSettingKeys.Bpm, UserSettingDefaults.Bpm),
            ReadBool(values, UserSettingKeys.Loop, UserSettingDefaults.Loop),
            ReadBool(values, UserSettingKeys.Metronome, UserSettingDefaults.Metronome),
            ReadDouble(values, UserSettingKeys.MusicVolume, UserSettingDefaults.MusicVolume),
            ParseClicks(ReadString(values, UserSettingKeys.ClickSounds, UserSettingDefaults.ClickSounds)),
            ReadString(values, "simpleNames", "false") == "true",
            ReadString(values, "local.input", ""),
            ReadBool(values, UserSettingKeys.MetronomeEighths, false),
            ReadInt(values, UserSettingKeys.PauseBars, 0),
            ReadString(values, UserSettingKeys.Chords, ""),
            ReadDouble(values, UserSettingKeys.ClickVolume, UserSettingDefaults.ClickVolume),
            ReadString(values, UserSettingKeys.Output, ""),
            ReadString(values, UserSettingKeys.Musician, ""));
    }

    public async Task<IReadOnlyList<FretOverrideEntity>> GetFretOverridesAsync(
        string scaleId,
        string positionId,
        string? rootId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(positionId);
        var resolved = await FindScaleIdAsync(scaleId, cancellationToken).ConfigureAwait(false) ?? scaleId;
        var rootKey = rootId ?? "";
        var rows = await context.FretOverrides.AsNoTracking()
            .Where(row => row.ScaleId == resolved && row.PositionId == positionId && (row.RootId ?? "") == rootKey)
            .OrderBy(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Select(MapOverride).ToArray();
    }

    public async Task<CustomTabSequenceEntity?> GetCustomTabAsync(
        string scaleId,
        string positionId,
        string? rootId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scaleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(positionId);
        var resolved = await FindScaleIdAsync(scaleId, cancellationToken).ConfigureAwait(false) ?? scaleId;
        var rootKey = rootId ?? "";
        var header = await context.CustomTabSequences.AsNoTracking()
            .Where(row => row.ScaleId == resolved && row.PositionId == positionId && (row.RootId ?? "") == rootKey)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (header is null)
            return null;

        var steps = await LoadTabStepsAsync(header.Id, cancellationToken).ConfigureAwait(false);
        return new CustomTabSequenceEntity(header.Id, header.ScaleId, header.PositionId, header.RootId, steps);
    }

    public async Task<PositionWorkspaceData> GetPositionWorkspaceDataAsync(
        string scaleId,
        string? rootId,
        string positionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(positionId);
        var scale = await GetScaleAsync(scaleId, cancellationToken).ConfigureAwait(false);
        var positions = await GetPositionsAsync(cancellationToken).ConfigureAwait(false);
        var position = positions.FirstOrDefault(item => item.Id == positionId)
            ?? throw new InvalidOperationException($"Position '{positionId}' was not found.");
        var boxCells = position.BoxIndex is null
            ? []
            : await GetPositionBoxCellsAsync(position.Id, cancellationToken).ConfigureAwait(false);

        var overrides = new List<FretOverrideEntity>();
        if (rootId is not null)
            overrides.AddRange(await GetFretOverridesAsync(scale.Id, position.Id, null, cancellationToken).ConfigureAwait(false));
        overrides.AddRange(await GetFretOverridesAsync(scale.Id, position.Id, rootId, cancellationToken).ConfigureAwait(false));

        var tab = await GetCustomTabAsync(scale.Id, position.Id, rootId, cancellationToken).ConfigureAwait(false);
        if (tab is null && rootId is not null)
            tab = await GetCustomTabAsync(scale.Id, position.Id, null, cancellationToken).ConfigureAwait(false);

        var tuning = await GetDefaultTuningAsync(cancellationToken).ConfigureAwait(false);
        return new PositionWorkspaceData(scale, position, boxCells, overrides, tab?.Steps ?? [], tuning);
    }

    private async Task<ScaleEntity?> LoadScaleAsync(string scaleId, CancellationToken cancellationToken)
    {
        var scale = await context.Scales.AsNoTracking()
            .Include(item => item.Steps)
            .FirstOrDefaultAsync(item => item.Id == scaleId, cancellationToken)
            .ConfigureAwait(false);
        return scale is null ? null : MapScale(scale);
    }

    private async Task<string?> FindScaleIdAsync(string scaleId, CancellationToken cancellationToken)
    {
        var alias = await context.ScaleAliases.AsNoTracking()
            .Where(item => item.Alias == scaleId)
            .Select(item => item.ScaleId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var candidate = alias ?? scaleId;
        return await context.Scales.AsNoTracking()
            .Where(item => item.Id == candidate)
            .Select(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private Task<string?> FirstScaleIdAsync(CancellationToken cancellationToken) =>
        context.Scales.AsNoTracking()
            .OrderBy(scale => scale.SortOrder)
            .Select(scale => scale.Id)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<string> RequireScaleIdAsync(string scaleId, CancellationToken cancellationToken) =>
        await FindScaleIdAsync(scaleId, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"Scale '{scaleId}' was not found.");

    private async Task<IReadOnlyList<CustomTabStepEntity>> LoadTabStepsAsync(long sequenceId, CancellationToken cancellationToken)
    {
        var steps = await context.CustomTabSteps.AsNoTracking()
            .Where(step => step.SequenceId == sequenceId)
            .OrderBy(step => step.StepOrder)
            .ThenBy(step => step.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return steps.Select(MapTabStep).ToArray();
    }

    private static ScaleEntity MapScale(ScaleRow scale) =>
        new(
            scale.Id,
            scale.CategoryId,
            scale.NameRu,
            scale.NameEn,
            scale.Character,
            scale.GuitarUse,
            scale.Source,
            scale.RelativeHintTemplate,
            scale.RelativePcOffset,
            scale.SortOrder,
            scale.Steps
                .OrderBy(step => step.StepOrder)
                .Select(step => new ScaleStepEntity(step.StepOrder, step.SemitoneOffset, step.DegreeLabel))
                .ToArray());

    private static TuningEntity MapTuning(TuningRow tuning) =>
        new(
            tuning.Id,
            tuning.Name,
            tuning.FretCount,
            ParseInlays(tuning.InlayFrets),
            tuning.IsDefault,
            tuning.Strings
                .OrderBy(item => item.StringIndex)
                .Select(item => new GuitarStringEntity(item.StringIndex, item.StringId, item.Name, item.Midi))
                .ToArray());

    private static LessonEntity MapLesson(LessonRow lesson) =>
        new(lesson.Id, lesson.Title, lesson.Body, lesson.SortOrder);

    private static FretOverrideEntity MapOverride(FretOverrideRow row) =>
        new(row.Id, row.ScaleId, row.PositionId, row.RootId, row.StringIndex, row.Fret, row.FretOffset, row.IsEnabled, row.Finger, row.Accent, row.LegacyLimit);

    private static CustomTabStepEntity MapTabStep(CustomTabStepRow row) =>
        new(row.Id, row.SequenceId, row.StepOrder, row.StringIndex, row.Fret, row.Duration, row.Finger);

    private static IReadOnlyList<int> ParseInlays(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static value => int.Parse(value, CultureInfo.InvariantCulture))
            .ToArray();

    private static string ReadString(IReadOnlyDictionary<string, string> values, string key, string fallback) =>
        values.TryGetValue(key, out var value) ? value : fallback;

    private static int ReadInt(IReadOnlyDictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    private static double ReadDouble(IReadOnlyDictionary<string, string> values, string key, double fallback) =>
        values.TryGetValue(key, out var raw) && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            && double.IsFinite(parsed)
            ? parsed
            : fallback;

    private static bool ReadBool(IReadOnlyDictionary<string, string> values, string key, bool fallback)
    {
        if (!values.TryGetValue(key, out var raw))
            return fallback;
        return raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw == "1";
    }

    private static IReadOnlyList<string> ParseClicks(string raw)
    {
        var parts = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? [UserSettingDefaults.ClickSounds] : parts;
    }
}
