namespace Gamma.Core.Theory;

public interface ITheoryRepository
{
    Task SaveExerciseAsync(ExerciseEdit edit, CancellationToken cancellationToken = default);

    Task<ScaleEntity> GetScaleAsync(string scaleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScaleEntity>> GetScalesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RootEntity>> GetRootsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScaleCategoryEntity>> GetScaleCategoriesAsync(CancellationToken cancellationToken = default);

    Task<TuningEntity> GetDefaultTuningAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PositionEntity>> GetPositionsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PositionBoxCellEntity>> GetPositionBoxCellsAsync(string positionId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<IntervalNameEntity>> GetIntervalNamesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LessonEntity>> GetLessonsAsync(CancellationToken cancellationToken = default);

    Task<LessonEntity> GetLessonAsync(string lessonId, CancellationToken cancellationToken = default);

    Task<UserSettingsEntity> GetUserSettingsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FretOverrideEntity>> GetFretOverridesAsync(
        string scaleId,
        string positionId,
        string? rootId,
        CancellationToken cancellationToken = default);

    Task<CustomTabSequenceEntity?> GetCustomTabAsync(
        string scaleId,
        string positionId,
        string? rootId,
        CancellationToken cancellationToken = default);

    Task<PositionWorkspaceData> GetPositionWorkspaceDataAsync(
        string scaleId,
        string? rootId,
        string positionId,
        CancellationToken cancellationToken = default);

    Task UpdateScaleTextAsync(string scaleId, ScaleTextUpdate update, CancellationToken cancellationToken = default);

    Task UpdateScaleStepAsync(
        string scaleId,
        int stepOrder,
        int semitoneOffset,
        string degreeLabel,
        CancellationToken cancellationToken = default);

    Task ReplaceScaleStepsAsync(
        string scaleId,
        IReadOnlyList<ScaleStepWrite> steps,
        CancellationToken cancellationToken = default);

    Task UpdateLessonAsync(string lessonId, string title, string body, CancellationToken cancellationToken = default);

    Task UpdateUserSettingAsync(string key, string value, CancellationToken cancellationToken = default);

    Task<FretOverrideEntity> UpsertFretOverrideAsync(FretOverrideWrite write, CancellationToken cancellationToken = default);

    Task<CustomTabSequenceEntity> SaveCustomTabAsync(CustomTabWrite write, CancellationToken cancellationToken = default);

    Task<CustomTabStepEntity> UpdateCustomTabStepAsync(
        long stepId,
        int stringIndex,
        int fret,
        string? duration,
        CancellationToken cancellationToken = default);
}
