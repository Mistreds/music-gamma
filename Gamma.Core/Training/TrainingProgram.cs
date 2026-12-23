using System.Collections.Immutable;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Core.Training;

// Program ids and step order are stable identifiers in the local practice history.
// The defaults also identify rounds saved before key selection was available.
public sealed record ProgramStepId(string ProgramId, int Index, string Root = "A", string Pentatonic = "minor-pentatonic");
public readonly record struct StageProgress(bool Done, int BestStars);

public sealed record TrainingStep(int Bpm, DrillSelection? Drill, string Scale = "", string Root = "",
    string Position = "", RunDirection Direction = RunDirection.Both, RhythmPattern? Pattern = null, int Beats = 4)
{
    public bool Matches(ExerciseKey key) => Pattern == null && !key.Fragment && key.Range == 0 && key.Start == 0 && key.Length > 0 &&
        (Drill != null ? key.Drill == Drill : key.Drill == null && key.Scale == Scale && key.Root == Root &&
            key.Position == Position && key.Direction == Direction.ToString());
}

public sealed record TrainingProgram(string Id, string Title, string Goal, IReadOnlyList<TrainingStep> Steps,
    string Root = "A", string Pentatonic = "minor-pentatonic")
{
    public bool IsRhythm => Steps[0].Pattern.HasValue;
    public bool CanChangeRoot => !IsRhythm && Steps.Any(s => s.Drill == null);
    public bool CanChangePentatonic => Id is "boxes" or "foundation";
    public static ImmutableArray<string> Pentatonics { get; } =
        ["minor-pentatonic", "major-pentatonic", "egyptian", "man-gong", "ritusen"];

    private static TrainingStep D(string id, int fret, int bpm) => new(bpm, new(id, fret));
    private static TrainingStep S(string scale, string root, string position, int bpm, RunDirection direction = RunDirection.Both)
        => new(bpm, null, scale, root, position, direction);

    public static IReadOnlyList<TrainingProgram> All { get; } =
    [
        new("foundation", "Две руки вместе", "Совместите удар и постановку пальца. В финале сыграйте первую позицию в обе стороны.",
        [
            D("fan", 9, 48), D("chromatic", 9, 50), S("minor-pentatonic", "A", "1", 52, RunDirection.Up),
            D("permutation", 8, 54), D("ring-pinky", 8, 56), S("minor-pentatonic", "A", "1", 58, RunDirection.Down),
            D("spider", 7, 60), D("shift", 7, 62), S("minor-pentatonic", "A", "1", 64)
        ]),
        new("reach", "Свободная кисть", "От соседних ладов к широкому шагу. Освобождайте кисть после каждой ноты. При дискомфорте остановитесь.",
        [
            D("fan", 12, 48), D("ring-pinky", 12, 48), D("whole-tones", 12, 48),
            D("fan", 10, 50), D("pinky-reach", 11, 50), D("index-reach", 11, 50),
            D("whole-tones", 10, 52), D("diagonals", 10, 52), D("whole-tones", 9, 54)
        ]),
        new("picking", "Точный штрих", "Сохраняйте чередование ударов на переходах. В конце проверьте себя на трёх нотах на струне.",
        [
            D("chromatic", 7, 56), D("permutation", 7, 58), D("pedal", 7, 60),
            D("spider", 7, 62), D("diagonals", 7, 64), D("string-skip", 7, 66),
            D("three-per-string", 7, 68), D("pedal", 5, 72), S("aeolian", "A", "3nps-1", 76)
        ]),
        Boxes(RootCatalog.All.Single(r => r.Id == "A"), "minor-pentatonic"),
        new("modes", "Семь ладов", "Слушайте, как меняется окраска при одной тонике. Сравните мажорные и минорные лады в одной форме.",
        [
            S("ionian", "A", "caged-e", 52, RunDirection.Up), S("ionian", "A", "caged-e", 54),
            S("lydian", "A", "caged-e", 56), S("mixolydian", "A", "caged-e", 58),
            S("aeolian", "A", "caged-e", 60), S("dorian", "A", "caged-e", 62),
            S("phrygian", "A", "caged-e", 64), S("locrian", "A", "caged-e", 66), S("dorian", "A", "3nps-1", 70)
        ])
    ];

    private static TrainingStep R(RhythmPattern pattern, int bpm, int beats = 4) => new(bpm, null, Pattern: pattern, Beats: beats);

    public static IReadOnlyList<TrainingProgram> RhythmPrograms { get; } =
    [
        new("pulse", "Ровный пульс", "Удерживайте сильную долю при смене размера. Затем соедините восьмые и пропуски в бою «шестёрка».",
        [
            R(RhythmPattern.Quarters, 60), R(RhythmPattern.Eighths, 64), R(RhythmPattern.Quarters, 68, 3),
            R(RhythmPattern.Eighths, 72, 3), R(RhythmPattern.Quarters, 76, 2), R(RhythmPattern.Strum, 80),
            R(RhythmPattern.Eighths, 84), R(RhythmPattern.Strum, 88)
        ]),
        new("gallop", "Галоп и штрих", "Чередуйте длинный и короткий штрих. В финале меняйте рисунок в каждом такте.",
        [
            R(RhythmPattern.Eighths, 56), R(RhythmPattern.Gallop, 60), R(RhythmPattern.ReverseGallop, 64),
            R(RhythmPattern.Sixteenths, 68), R(RhythmPattern.Gallop, 72, 2), R(RhythmPattern.ReverseGallop, 76, 2),
            R(RhythmPattern.Sixteenths, 80), R(RhythmPattern.Changes, 84)
        ]),
        new("swing", "Триоли и шаффл", "Разделите долю на три равные части. Сохраняйте пульс при переходе от восьмых к триолям.",
        [
            R(RhythmPattern.QuarterTriplets, 52), R(RhythmPattern.EighthTriplets, 56), R(RhythmPattern.Shuffle, 60),
            R(RhythmPattern.EighthsAndTriplets, 64), R(RhythmPattern.QuarterTriplets, 68, 3),
            R(RhythmPattern.EighthTriplets, 72, 3), R(RhythmPattern.Shuffle, 76), R(RhythmPattern.SixteenthTriplets, 80)
        ])
    ];

    public bool Passed(int index, RhythmRound round) =>
        round.ProgramStep == StepId(index) && Steps[index].Pattern == round.Pattern &&
        Steps[index].Beats == round.Beats && Steps[index].Bpm == round.Bpm &&
        (round.Mode != RhythmMode.Checked || PracticeRating.For(round).Stars > 0);

    public StageProgress[] RhythmProgress(IEnumerable<RhythmRound> rounds, RhythmMode mode)
    {
        var stages = new StageProgress[Steps.Count];
        foreach (var round in rounds)
            if (round.ProgramStep is { } step && step.ProgramId == Id && (uint)step.Index < (uint)Steps.Count &&
                round.Mode == mode && Passed(step.Index, round))
                stages[step.Index] = new(true, Math.Max(stages[step.Index].BestStars, PracticeRating.For(round).Stars));
        return stages;
    }

    private static TrainingProgram Boxes(RootEntity tonic, string scale)
    {
        string Transpose(int offset)
        {
            int pitch = NoteSpelling.Wrap(tonic.PitchClass.Value + offset);
            return RootCatalog.All.Where(r => r.PitchClass.Value == pitch)
                .OrderByDescending(r => r.UseFlats == tonic.UseFlats).First().Id;
        }

        string root = tonic.Id;
        int fret = NoteSpelling.RootFretOnLowE(tonic.PitchClass.Value);
        string related = scale == "minor-pentatonic" ? "major-pentatonic" : "minor-pentatonic";
        string relativeRoot = Transpose(PositionBuilder.PentatonicOffset(related) - PositionBuilder.PentatonicOffset(scale));
        string lower = Transpose(-2);
        return new("boxes", "Пять боксов",
            $"Пройдите пять позиций от {root}. Затем сыграйте те же ноты от {relativeRoot} и перенесите исходный рисунок на тон ниже, в {lower}.",
        [
            D("shift", fret == 0 ? 12 : fret, 50), S(scale, root, "1", 52, RunDirection.Up), S(scale, root, "1", 54),
            S(scale, root, "2", 56), S(scale, root, "3", 58), S(scale, root, "4", 60), S(scale, root, "5", 62),
            S(related, relativeRoot, "1", 64), S(scale, lower, "1", 68)
        ], root, scale);
    }

    public TrainingProgram InKey(string root, string? pentatonic = null)
    {
        if (!CanChangeRoot) return this;
        var tonic = RootCatalog.All.Single(r => r.Id == root);
        pentatonic = CanChangePentatonic ? pentatonic ?? Pentatonic : "minor-pentatonic";
        if (!Pentatonics.Contains(pentatonic)) throw new ArgumentOutOfRangeException(nameof(pentatonic));
        if (root == Root && pentatonic == Pentatonic) return this;
        if (Id == "boxes") return Boxes(tonic, pentatonic);
        return this with
        {
            Root = root, Pentatonic = pentatonic,
            Steps = Steps.Select(s => s.Drill != null ? s : s with
            {
                Root = root, Scale = CanChangePentatonic ? pentatonic : s.Scale
            }).ToArray()
        };
    }

    public static TrainingProgram? Restore(ProgramStepId step)
    {
        var program = All.FirstOrDefault(p => p.Id == step.ProgramId);
        if (program == null || !RootCatalog.All.Any(r => r.Id == step.Root) || !Pentatonics.Contains(step.Pentatonic))
            return null;
        return program.InKey(step.Root, step.Pentatonic);
    }

    public ProgramStepId StepId(int index) => new(Id, index, Root, Pentatonic);

    public bool Passed(int index, PracticeEntry entry) =>
        entry.ProgramStep == StepId(index) && Steps[index].Matches(entry.Exercise) &&
        entry.Result.Complete && (entry.Result.Mode == PracticeMode.Independent ||
            (PracticeRating.For(entry).Stars > 0 && (entry.Result.Mode != PracticeMode.Timed || entry.Result.Bpm >= Steps[index].Bpm)));

    public StageProgress[] Progress(IEnumerable<PracticeEntry> entries, PracticeMode mode)
    {
        var stages = new StageProgress[Steps.Count];
        foreach (var e in entries)
            if (e.ProgramStep is { } step && step.ProgramId == Id && (uint)step.Index < (uint)Steps.Count &&
                e.Result.Mode == mode && Passed(step.Index, e))
                stages[step.Index] = new(true, Math.Max(stages[step.Index].BestStars, PracticeRating.For(e).Stars));
        return stages;
    }
}
