using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public enum TriadQuality
{
    Maj,
    Min,
    Dim,
    Aug,
}

public sealed record Triad(
    string Degree,
    string Roman,
    string Name,
    TriadQuality Quality,
    IReadOnlyList<string> Notes);

public enum RunDirection
{
    Up,
    Down,
    Both,
}

public sealed record TabEvent(
    string Id,
    int StringIndex,
    int Fret,
    int Midi,
    PitchClass PitchClass,
    string Name,
    string Degree);

public sealed record ScaleTextUpdate(
    string NameRu,
    string NameEn,
    string Character,
    string GuitarUse,
    string Source,
    string? RelativeHintTemplate);

public sealed record ScaleStepWrite(int SemitoneOffset, string DegreeLabel);

public sealed record FretOverrideWrite(
    long? Id,
    string ScaleId,
    string PositionId,
    string? RootId,
    int StringIndex,
    int? Fret,
    int? FretOffset,
    bool IsEnabled,
    int? Finger,
    bool Accent);

public sealed record CustomTabStepWrite(int StepOrder, int StringIndex, int Fret, string? Duration, int? Finger = null);

public sealed record CustomTabWrite(
    string ScaleId,
    string PositionId,
    string? RootId,
    IReadOnlyList<CustomTabStepWrite> Steps);

public sealed record LessonWrite(string Id, string Title, string Body);

// A null tab leaves the stored sequence untouched. An empty one restores the automatic run.
public sealed record ExerciseEdit(
    string ScaleId,
    ScaleTextUpdate? Text,
    IReadOnlyList<ScaleStepWrite>? Formula,
    IReadOnlyList<FretOverrideWrite> Overrides,
    CustomTabWrite? Tab,
    IReadOnlyList<LessonWrite> Lessons);
