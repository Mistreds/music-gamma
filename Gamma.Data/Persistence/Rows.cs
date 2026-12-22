namespace Gamma.Data.Persistence;

internal sealed class TuningRow
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public int FretCount { get; set; }

    public string InlayFrets { get; set; } = "";

    public bool IsDefault { get; set; }

    public List<GuitarStringRow> Strings { get; set; } = [];
}

internal sealed class GuitarStringRow
{
    public string TuningId { get; set; } = "";

    public int StringIndex { get; set; }

    public string StringId { get; set; } = "";

    public string Name { get; set; } = "";

    public int Midi { get; set; }

    public TuningRow? Tuning { get; set; }
}

internal sealed class RootRow
{
    public string Id { get; set; } = "";

    public int PitchClass { get; set; }

    public bool UseFlats { get; set; }

    public int SortOrder { get; set; }
}

internal sealed class ScaleCategoryRow
{
    public string Id { get; set; } = "";

    public string NameRu { get; set; } = "";

    public int SortOrder { get; set; }

    public List<ScaleRow> Scales { get; set; } = [];
}

internal sealed class ScaleRow
{
    public string Id { get; set; } = "";

    public string CategoryId { get; set; } = "";

    public string NameRu { get; set; } = "";

    public string NameEn { get; set; } = "";

    public string Character { get; set; } = "";

    public string GuitarUse { get; set; } = "";

    public string Source { get; set; } = "";

    public string? RelativeHintTemplate { get; set; }

    public int? RelativePcOffset { get; set; }

    public int SortOrder { get; set; }

    public ScaleCategoryRow? Category { get; set; }

    public List<ScaleStepRow> Steps { get; set; } = [];

    public List<ScaleAliasRow> Aliases { get; set; } = [];
}

internal sealed class ScaleStepRow
{
    public string ScaleId { get; set; } = "";

    public int StepOrder { get; set; }

    public int SemitoneOffset { get; set; }

    public string DegreeLabel { get; set; } = "";

    public ScaleRow? Scale { get; set; }
}

internal sealed class ScaleAliasRow
{
    public string Alias { get; set; } = "";

    public string ScaleId { get; set; } = "";

    public ScaleRow? Scale { get; set; }
}

internal sealed class PositionRow
{
    public string Id { get; set; } = "";

    public string NameRu { get; set; } = "";

    public int SortOrder { get; set; }

    public int? BoxIndex { get; set; }

    public List<PositionBoxCellRow> BoxCells { get; set; } = [];
}

internal sealed class PositionBoxCellRow
{
    public long Id { get; set; }

    public string PositionId { get; set; } = "";

    public int LowStringIndex { get; set; }

    public int StringIndex { get; set; }

    public int FretOffset { get; set; }

    public int SortOrder { get; set; }

    public PositionRow? Position { get; set; }
}

internal sealed class FretOverrideRow
{
    public long Id { get; set; }

    public string ScaleId { get; set; } = "";

    public string PositionId { get; set; } = "";

    public string? RootId { get; set; }

    public int StringIndex { get; set; }

    public int? Fret { get; set; }

    public int? FretOffset { get; set; }

    public bool IsEnabled { get; set; }

    public int? Finger { get; set; }

    public int? LegacyLimit { get; set; }

    public bool Accent { get; set; }
}

internal sealed class CustomTabSequenceRow
{
    public long Id { get; set; }

    public string ScaleId { get; set; } = "";

    public string PositionId { get; set; } = "";

    public string? RootId { get; set; }

    public List<CustomTabStepRow> Steps { get; set; } = [];
}

internal sealed class CustomTabStepRow
{
    public long Id { get; set; }

    public long SequenceId { get; set; }

    public int StepOrder { get; set; }

    public int StringIndex { get; set; }

    public int Fret { get; set; }

    public int? Finger { get; set; }

    public string? Duration { get; set; }

    public CustomTabSequenceRow? Sequence { get; set; }
}

internal sealed class LessonRow
{
    public string Id { get; set; } = "";

    public string Title { get; set; } = "";

    public string Body { get; set; } = "";

    public int SortOrder { get; set; }
}

internal sealed class IntervalNameRow
{
    public int SemitoneOffset { get; set; }

    public string Name { get; set; } = "";
}

internal sealed class UserSettingRow
{
    public string Key { get; set; } = "";

    public string Value { get; set; } = "";
}
