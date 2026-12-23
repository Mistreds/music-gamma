using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public sealed record RootEntity(string Id, PitchClass PitchClass, bool UseFlats, int SortOrder);

public sealed record GuitarStringEntity(int StringIndex, string StringId, string Name, int Midi);

public sealed record TuningEntity(
    string Id,
    string Name,
    int FretCount,
    IReadOnlyList<int> InlayFrets,
    bool IsDefault,
    IReadOnlyList<GuitarStringEntity> Strings);

public sealed record ScaleCategoryEntity(string Id, string NameRu, int SortOrder);

public sealed record ScaleStepEntity(int StepOrder, int SemitoneOffset, string DegreeLabel);

public sealed record ScaleEntity(
    string Id,
    string CategoryId,
    string NameRu,
    string NameEn,
    string Character,
    string GuitarUse,
    string Source,
    string? RelativeHintTemplate,
    int? RelativePcOffset,
    int SortOrder,
    IReadOnlyList<ScaleStepEntity> Steps);

public sealed record PositionEntity(string Id, string NameRu, int SortOrder, int? BoxIndex);

public sealed record PositionBoxCellEntity(
    string PositionId,
    int LowStringIndex,
    int StringIndex,
    int FretOffset,
    int SortOrder);

public sealed record FretOverrideEntity(
    long Id,
    string ScaleId,
    string PositionId,
    string? RootId,
    int StringIndex,
    int? Fret,
    int? FretOffset,
    bool IsEnabled,
    int? Finger,
    bool Accent,
    int? LegacyLimit = null);

public sealed record CustomTabStepEntity(
    long Id,
    long SequenceId,
    int StepOrder,
    int StringIndex,
    int Fret,
    string? Duration,
    int? Finger = null);

public sealed record CustomTabSequenceEntity(
    long Id,
    string ScaleId,
    string PositionId,
    string? RootId,
    IReadOnlyList<CustomTabStepEntity> Steps);

public sealed record LessonEntity(string Id, string Title, string Body, int SortOrder);

public sealed record IntervalNameEntity(int SemitoneOffset, string Name);

public sealed record UserSettingsEntity(
    string ThemeId,
    int Bpm,
    bool Loop,
    bool Metronome,
    double MusicVolume,
    IReadOnlyList<string> ClickSounds,
    bool Simplified = false,
    string Input = "",
    bool MetronomeEighths = false,
    int PauseBars = 0,
    string Chords = "",
    double ClickVolume = UserSettingDefaults.ClickVolume,
    string Output = "",
    string Musician = "");

public sealed record PositionWorkspaceData(
    ScaleEntity Scale,
    PositionEntity Position,
    IReadOnlyList<PositionBoxCellEntity> BoxCells,
    IReadOnlyList<FretOverrideEntity> Overrides,
    IReadOnlyList<CustomTabStepEntity> TabSteps,
    TuningEntity Tuning);
