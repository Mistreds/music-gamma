namespace Gamma.Core.Training;

public readonly record struct PracticeRating(int Percent, int Stars, int TempoXp = 0)
{
    public int AccuracyXp => Stars == 0 ? 0 : Percent - 70 + (Stars == 3 ? 5 : 0);
    public int Xp => AccuracyXp + TempoXp;

    public static bool IsFull(PracticeEntry entry) =>
        entry.Exercise is { Fragment: false, Range: 0, Start: 0, Length: > 0 } && entry.Result.Complete;

    public static bool IsChecked(PracticeEntry entry) => IsFull(entry) && entry.Exercise.Length >= 4 &&
        entry.Result.Mode != PracticeMode.Independent && entry.Result.Steps.Length == entry.Exercise.Length;

    public static PracticeRating For(PracticeEntry entry)
    {
        if (!IsChecked(entry)) return default;
        var result = entry.Result;
        int hits = result.Steps.Count(s => s.Pitch && (result.Mode == PracticeMode.Study || s.OnBeat));
        // Study waits for the player. Only the active time per note counts, not the slider.
        double bonus = result.Mode == PracticeMode.Study
            ? Math.Min(.5, StudyBpm(result) / 320)
            : TempoMultiplier(result.Bpm);
        return Grade(hits, result.Steps.Length + result.Extras, result.Clean, bonus);
    }

    private static double StudyBpm(RoundResult result) =>
        result.Seconds > 0 ? result.Steps.Length * 30d / result.Seconds : 0;

    public static PracticeRating For(RhythmRound round) => round.Mode != RhythmMode.Checked ? default :
        Grade(round.OnTime, round.Total + round.Extra,
        round.OnTime == round.Total && round.Extra == 0, TempoMultiplier(round.Bpm));

    private static double TempoMultiplier(int bpm) => (Math.Clamp(bpm, 48, 160) - 48) / 112d;

    private static PracticeRating Grade(int hits, int attempts, bool clean, double multiplier)
    {
        if (attempts < 4) return default;
        int percent = 100 * hits / attempts;
        int stars = clean ? 3 : percent >= 95 ? 2 : percent >= 80 ? 1 : 0;
        var grade = new PracticeRating(percent, stars);
        return grade with { TempoXp = (int)Math.Round(grade.AccuracyXp * multiplier, MidpointRounding.AwayFromZero) };
    }
}

public sealed record SkillProgress(int Rounds, int Checked, int BestStars, int BestBpm, int? Pitch,
    int? Rhythm, int? Latest, int? Change)
{
    // Rhythm history is stored newest first, including records predating programs.
    public static SkillProgress CalculateRhythm(IReadOnlyList<RhythmRound> rounds)
    {
        var scored = rounds.Where(r => r.Mode == RhythmMode.Checked && r.Total > 0).ToArray();
        var recent = scored.Take(5).ToArray();
        var previous = scored.Skip(1).FirstOrDefault(r => r.Beats == scored[0].Beats && r.Bpm == scored[0].Bpm);
        int? latest = scored.Length == 0 ? null : PracticeRating.For(scored[0]).Percent;
        return new(rounds.Count, scored.Length, scored.Select(r => PracticeRating.For(r).Stars).DefaultIfEmpty().Max(),
            scored.Where(r => PracticeRating.For(r).Stars == 3).Select(r => r.Bpm).DefaultIfEmpty().Max(), null,
            recent.Length == 0 ? null : 100 * recent.Sum(r => r.OnTime) / recent.Sum(r => r.Total + r.Extra),
            latest, previous == null ? null : latest - PracticeRating.For(previous).Percent);
    }

    public static SkillProgress Calculate(IEnumerable<PracticeEntry> entries)
    {
        var rounds = entries.Where(PracticeRating.IsFull).OrderByDescending(e => e.Date).ToArray();
        var scored = rounds.Where(PracticeRating.IsChecked).ToArray();
        var recent = scored.Take(5).Select(e => e.Result).ToArray();
        var timed = recent.Where(r => r.Mode == PracticeMode.Timed).ToArray();
        int? latest = scored.Length == 0 ? null : PracticeRating.For(scored[0]).Percent;
        var previous = scored.Skip(1).FirstOrDefault(e => e.Result.Mode == scored[0].Result.Mode &&
            e.Exercise == scored[0].Exercise && (e.Result.Mode != PracticeMode.Timed || e.Result.Bpm == scored[0].Result.Bpm));
        return new(rounds.Length, scored.Length, scored.Select(e => PracticeRating.For(e).Stars).DefaultIfEmpty().Max(),
            scored.Where(e => e.Result.Clean).Select(e => e.Result.Bpm).DefaultIfEmpty().Max(),
            recent.Length == 0 ? null : 100 * recent.Sum(r => r.Correct) / recent.Sum(r => r.Steps.Length),
            timed.Length == 0 ? null : 100 * timed.Sum(r => r.InTime) / timed.Sum(r => r.Steps.Length),
            latest, previous == null ? null : latest - PracticeRating.For(previous).Percent);
    }
}

public sealed record Milestone(string Title, string Goal, int Value, int Target)
{
    public bool Earned => Value >= Target;
}

public sealed record MusicianProgress(MusicianExperience Experience, int Checked, int Clean, int Stars, IReadOnlyList<Milestone> Badges)
{
    public int Xp => Experience.Balance;
    public int Level => Experience.Level.Number;

    public static MusicianProgress Calculate(IReadOnlyList<PracticeEntry> entries, IReadOnlyList<RhythmRound>? rhythm = null,
        DateTimeOffset? asOf = null, DateTimeOffset? trackingSince = null, IReadOnlyList<DateTimeOffset>? chordChecks = null)
    {
        var now = asOf ?? DateTimeOffset.UtcNow;
        rhythm ??= [];
        var checkedRounds = entries.Where(PracticeRating.IsChecked).ToArray();
        var good = checkedRounds.Where(e => PracticeRating.For(e).Stars > 0).ToArray();
        var drills = good.Where(e => e.Exercise.Drill != null).Select(e => e.Exercise.Drill!.Id).Distinct().Count();
        var scales = good.Where(e => e.Exercise.Drill == null).Select(e => e.Exercise).ToArray();
        var boxes = scales.Where(e => TrainingProgram.Pentatonics.Contains(e.Scale) && e.Position is "1" or "2" or "3" or "4" or "5")
            .GroupBy(e => (e.Root, e.Scale)).Select(g => g.Select(e => e.Position).Distinct().Count()).DefaultIfEmpty().Max();
        var modes = scales.Where(e => e.Scale is "ionian" or "lydian" or "mixolydian" or "aeolian" or "dorian" or "phrygian" or "locrian")
            .Select(e => e.Scale).Distinct().Count();
        var rhythmChecked = rhythm.Where(r => r.Mode == RhythmMode.Checked).ToArray();
        var ratings = good.Select(PracticeRating.For).Concat(rhythmChecked.Select(PracticeRating.For)).ToArray();
        // A completed practice counts even below 80%. A silent input or an
        // interrupted run does not restart the clock. Old rhythm rows had no date.
        var activity = entries.Where(e => e.Result.Complete && e.Exercise.Length > 0 &&
                (e.Result.Mode == PracticeMode.Independent || e.Result.Steps.Any(s => s.Played.HasValue)))
            .Select(e => (e.Date, PracticeRating.For(e).Xp))
            .Concat(rhythm.Where(r => r.Mode != RhythmMode.Checked || r.Played > 0 || r.OnTime > 0 || r.Extra > 0)
                .Select(r => (r.Date ?? trackingSince ?? now, PracticeRating.For(r).Xp)))
            .Concat((chordChecks ?? []).Select(date => (date, 0)));
        var experience = MusicianExperience.Calculate(activity, now, trackingSince);
        int clean = ratings.Count(r => r.Stars == 3);
        int programs = good.Where(e => e.ProgramStep != null)
            .GroupBy(e => (e.ProgramStep!.ProgramId, e.ProgramStep.Root, e.ProgramStep.Pentatonic, e.Result.Mode))
            .Count(g => TrainingProgram.Restore(g.First().ProgramStep!) is { } p && p.Progress(g, g.Key.Mode).All(x => x.Done));
        programs += TrainingProgram.RhythmPrograms.Count(p => p.RhythmProgress(rhythmChecked, RhythmMode.Checked).All(x => x.Done));
        return new(experience, checkedRounds.Length + rhythmChecked.Length, clean,
            ratings.Sum(r => r.Stars),
        [
            new("Первая звезда", "Сыграйте полный проход на 80% или выше.", ratings.Count(r => r.Stars > 0), 1),
            new("Чистый звук", "Сыграйте без ошибок в темпе.", clean, 1),
            new("Обе руки", "Получите звёзды в пяти разных упражнениях.", drills, 5),
            new("Весь гриф", "Освойте пять боксов одной пентатоники от одной тоники.", boxes, 5),
            new("Семь красок", "Заработайте звёзды во всех семи ладах.", modes, 7),
            new("До финала", "Завершите программу в одном режиме с проверкой.", programs, 1)
        ]);
    }
}
