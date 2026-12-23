using Gamma.Core.Theory;
using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed record ProgramRow(TrainingProgram Program, int Completed, bool Selected, ReactiveCommand<Unit, Unit> Select)
{
    public string Title => Program.CanChangeRoot ? $"{Program.Title} · {Program.Root}" : Program.Title;
    public string Counter => $"{Completed} / {Program.Steps.Count}";
    public double Percent => Completed * 100d / Program.Steps.Count;
}

public sealed record TonicChoice(string Label, string Hint, bool Selected, bool Played, ReactiveCommand<Unit, Unit> Select);

public sealed record StageRow(int Index, string Title, string Detail, StageProgress Result, bool Next, string Tempo,
    ReactiveCommand<Unit, Unit> Start)
{
    public bool Done => Result.Done;
    public string Number => !Done ? (Index + 1).ToString("00") : Result.BestStars == 0 ? "✓" :
        MusicianProfileViewModel.Stars(Result.BestStars);
}

public sealed record SkillRow(string Title, string Detail, SkillProgress Stats, ReactiveCommand<Unit, Unit> Play,
    IReadOnlyList<SkillRow> Variants, int? RhythmXp = null)
{
    public string Stars => MusicianProfileViewModel.Stars(Stats.BestStars);
    public string Accuracy => RhythmXp?.ToString() ?? (Stats.Pitch is int p ? $"{p}%" : "—");
    public string VariantsLabel => RhythmXp.HasValue ? "По размерам ▾" : "По позициям ▾";
    public int Games => RhythmXp.HasValue ? Stats.Rounds : Stats.Checked;
    public string Rhythm => Stats.Rhythm is int r ? $"{r}%" : "—";
    public string Speed => Stats.BestBpm == 0 ? "—" : $"{Stats.BestBpm}";
    public string Score => Stats.Latest is int value ? $"{value}%" +
        (Stats.Change is int delta and not 0 ? $"  {delta:+0;-0}" : "") : "—";
    public bool HasVariants => Variants.Count > 0;
}

public sealed class MusicianProfileViewModel : ViewModelBase
{
    private readonly Func<TrainingProgram, int, PracticeMode, Task> launch;
    private readonly Func<TrainingStep, Task> practice;
    private IReadOnlyList<PracticeEntry> entries = [];
    private IReadOnlyList<RhythmRound> rhythmRounds = [];
    private DateTimeOffset? trackingSince;
    private IReadOnlyList<DateTimeOffset> chordChecks = [];
    private IReadOnlyList<ScaleEntity> scales = [];
    private IReadOnlyList<string> roots = [];
    private readonly Dictionary<string, TrainingProgram> programs = TrainingProgram.All.ToDictionary(p => p.Id);
    private TrainingProgram selected = TrainingProgram.All[0];
    private TrainingProgram guitarProgram = TrainingProgram.All[0], rhythmProgram = TrainingProgram.RhythmPrograms[0];
    private int rhythmModeIndex;
    private string? skillRoot;
    private int modeIndex = (int)PracticeMode.Timed;
    private int category;
    private string section = "programs";
    private string name = "";
    private bool initialized;

    public MusicianProfileViewModel(Func<TrainingProgram, int, PracticeMode, Task> launch, Func<TrainingStep, Task> practice)
    {
        this.launch = launch;
        this.practice = practice;
        GroupCommand = ReactiveCommand.Create<string>(s => SelectProgram(s == "rhythm" ? rhythmProgram : guitarProgram));
        StartCommand = ReactiveCommand.CreateFromTask(() => launch(selected, NextIndex, (PracticeMode)ModeIndex));
        TabCommand = ReactiveCommand.Create<string>(s =>
        {
            section = s;
            Notify(nameof(ProgramsTab), nameof(SkillsTab), nameof(BadgesTab));
        });
    }

    public ReactiveCommand<string, Unit> TabCommand { get; }
    public ReactiveCommand<string, Unit> GroupCommand { get; }
    public bool IsRhythm => selected.IsRhythm;
    public void ShowRhythmPrograms()
    {
        section = "programs";
        Notify(nameof(ProgramsTab), nameof(SkillsTab), nameof(BadgesTab));
        SelectProgram(rhythmProgram);
    }
    public ReactiveCommand<Unit, Unit> StartCommand { get; }
    public bool ProgramsTab => section == "programs";
    public bool SkillsTab => section == "skills";
    public bool BadgesTab => section == "badges";
    public MusicianProgress Progress { get; private set; } = MusicianProgress.Calculate([]);
    public string Name
    {
        get => name;
        set
        {
            this.RaiseAndSetIfChanged(ref name, value ?? "");
            this.RaisePropertyChanged(nameof(Level));
        }
    }

    public string Level => $"{(string.IsNullOrWhiteSpace(Name) ? "Гитарист" : Name.Trim())}   ·   Уровень {Progress.Level}";
    public string Rank => Progress.Experience.Level.Rank;
    public double LevelXp => Progress.Experience.Level.Percent;
    public string ToNext => $"{Rank}   ·   До уровня {Progress.Level + 1} ещё {Progress.Experience.Level.Remaining:N0} XP";
    public string XpText => $"{Progress.Xp:N0} XP ▾";
    public string XpSummary => $"Заработано {Progress.Experience.Earned:N0} XP\nСписано за перерывы {Progress.Experience.Lost:N0} XP";
    public string XpSchedule => Progress.Experience.NextLoss is { } next
        ? $"Следующее списание — {next.LocalDateTime:dd.MM.yyyy в HH:mm}."
        : "При нулевом балансе списаний нет.";
    public bool HasLoss => Progress.Experience.CurrentLoss > 0;
    public string LossNotice => $"Перерыв {Progress.Experience.DaysAway} дн.   ·   −{Progress.Experience.CurrentLoss:N0} XP";
    public string LevelRules => $"До второго уровня нужно {MusicianLevel.FirstCost:N0} XP. Каждый следующий переход дороже на {MusicianLevel.Increase:N0} XP.";
    public string RankList => string.Join("\n", MusicianLevel.Ranks.Select(r => $"Уровень {r.Level}   ·   {r.Title}"));
    public string BadgeCount => $"Награды  {Progress.Badges.Count(b => b.Earned)} / {Progress.Badges.Count}";
    public IReadOnlyList<ProgramRow> Programs { get; private set; } = [];
    public IReadOnlyList<StageRow> Stages { get; private set; } = [];
    public TrainingProgram Selected => selected;
    public IReadOnlyList<TonicChoice> ProgramRoots { get; private set; } = [];
    public IReadOnlyList<string> PentatonicNames { get; private set; } = [];
    public int PentatonicIndex
    {
        get => TrainingProgram.Pentatonics.IndexOf(selected.Pentatonic);
        set
        {
            if (!selected.CanChangePentatonic || (uint)value >= TrainingProgram.Pentatonics.Length || value == PentatonicIndex) return;
            SelectProgram(selected.InKey(selected.Root, TrainingProgram.Pentatonics[value]));
        }
    }
    public int NextIndex { get; private set; }
    public string StartText => Stages.All(s => s.Done) ? "Пройти заново" :
        Stages.Any(s => s.Done) ? $"Продолжить с задания {NextIndex + 1}" : "Начать программу";
    public int RhythmModeIndex
    {
        get => rhythmModeIndex;
        set
        {
            if (value is < 0 or > 2 || value == rhythmModeIndex) return;
            this.RaiseAndSetIfChanged(ref rhythmModeIndex, value);
            RefreshPrograms();
        }
    }
    public string ModeHint => IsRhythm ? RhythmModeIndex == 0
        ? "Нужен аудиовход. Попадите в ритм на 80% за 4 такта, чтобы перейти дальше. Перед стартом — такт отсчёта."
        : "Через 4 такта начнётся переход к следующему рисунку. Прогресс сохраняется без оценок и XP."
        : (PracticeMode)ModeIndex switch
    {
        PracticeMode.Independent => "Играйте с образцом. Прохождение сохраняется отдельно, без оценок и XP.",
        PracticeMode.Study => "Нужен аудиовход. Сыграйте 80% нот с первой попытки, темп свободный.",
        _ => "Нужен аудиовход. Попадите в ноты и ритм минимум на 80%. Перед стартом — четыре щелчка."
    };
    public int ModeIndex
    {
        get => modeIndex;
        set
        {
            if (value is < 0 or > 2 || value == modeIndex) return;
            this.RaiseAndSetIfChanged(ref modeIndex, value);
            RefreshPrograms();
        }
    }
    public IReadOnlyList<string> Groups { get; } = ["Техника", "Пентатоники", "Лады", "Другие гаммы", "Ритмика"];
    public IReadOnlyList<SkillRow> Skills { get; private set; } = [];
    public IReadOnlyList<TonicChoice> SkillRoots { get; private set; } = [];
    public bool CanFilterSkills => Category is 1 or 2 or 3;
    public string AccuracyLabel => Category == 4 ? "XP" : "Ноты";
    public string SkillsHint => Category == 4
        ? "Одна игра — 4 такта. Ритм — точность за 5 последних проверок, итог — за последнюю. BPM — лучший чистый темп."
        : "Ноты и ритм за 5 последних проверок. Звёзды и чистый темп — лучшие за всё время. Разверните строку, чтобы сравнить позиции.";
    public int Category
    {
        get => category;
        set
        {
            if ((uint)value >= Groups.Count || value == category) return;
            this.RaiseAndSetIfChanged(ref category, value);
            Notify(nameof(CanFilterSkills), nameof(AccuracyLabel), nameof(SkillsHint));
            RefreshSkills();
        }
    }

    public void Load(IReadOnlyList<PracticeEntry> history, IReadOnlyList<ScaleEntity> catalog, IReadOnlyList<string> rootNames,
        IReadOnlyList<RhythmRound> rhythm, DateTimeOffset? since = null, IReadOnlyList<DateTimeOffset>? chords = null)
    {
        entries = history;
        rhythmRounds = rhythm;
        trackingSince = since;
        chordChecks = chords ?? [];
        scales = catalog;
        roots = rootNames;
        if (!initialized)
        {
            // PracticeRepository returns newest first. Restore the last variant of each program,
            // even if the latest step was a drill or the final change of key.
            bool first = true;
            foreach (var recent in history.Where(e => e.ProgramStep != null).DistinctBy(e => e.ProgramStep!.ProgramId))
            {
                if (TrainingProgram.Restore(recent.ProgramStep!) is not { } program || !roots.Contains(program.Root)) continue;
                programs[program.Id] = program;
                if (first)
                {
                    guitarProgram = program;
                    modeIndex = (int)recent.Result.Mode;
                    first = false;
                }
            }
            if (rhythm.FirstOrDefault(r => r.ProgramStep != null) is { } last &&
                TrainingProgram.RhythmPrograms.FirstOrDefault(p => p.Id == last.ProgramStep!.ProgramId) is { } recentProgram)
            {
                rhythmProgram = recentProgram;
                rhythmModeIndex = (int)last.Mode;
                Notify(nameof(RhythmModeIndex));
            }
            selected = IsRhythm ? rhythmProgram : guitarProgram;
            initialized = true;
            PentatonicNames = TrainingProgram.Pentatonics.Select(id =>
                catalog.FirstOrDefault(s => s.Id == id)?.NameRu.Split(" / ")[0] ?? id).ToArray();
            Notify(nameof(PentatonicNames), nameof(ModeIndex));
        }
        RefreshExperience(DateTimeOffset.UtcNow);
        RefreshPrograms();
        RefreshSkills();
    }

    internal void RefreshExperienceIfDue(DateTimeOffset now)
    {
        if (Progress.Experience.NextLoss <= now) RefreshExperience(now);
    }

    private void RefreshExperience(DateTimeOffset now)
    {
        Progress = MusicianProgress.Calculate(entries, rhythmRounds, now, trackingSince, chordChecks);
        Notify(nameof(Progress), nameof(Rank), nameof(Level), nameof(LevelXp), nameof(ToNext), nameof(BadgeCount),
            nameof(XpText), nameof(XpSummary), nameof(XpSchedule), nameof(HasLoss), nameof(LossNotice));
    }

    public static string Stars(int count) => new string('★', count) + new string('☆', 3 - count);

    public static string RewardText(PracticeRating rating) => rating.Stars == 0 ? $"{rating.Percent}% · цель 80%" :
        $"+{rating.Xp} XP   ·   {rating.AccuracyXp} за точность + {rating.TempoXp} за темп";

    internal MusicianProgress WithSession(IReadOnlyList<PracticeEntry> rounds) =>
        MusicianProgress.Calculate([.. entries, .. rounds], rhythmRounds, trackingSince: trackingSince, chordChecks: chordChecks);

    public string Title(TrainingStep step) => step.Pattern is { } pattern ? RhythmViewModel.PatternNames[(int)pattern] : step.Drill is { } d
        ? TechniqueDrill.All.First(x => x.Id == d.Id).Name
        : $"{step.Root} · {scales.FirstOrDefault(s => s.Id == step.Scale)?.NameRu ?? step.Scale}";

    public static string Detail(TrainingStep step)
    {
        if (step.Pattern.HasValue) return $"{step.Beats}/4 · 4 такта";
        if (step.Drill is { } d) return $"с лада {d.StartFret}";
        string position = PositionCatalog.All.FirstOrDefault(p => p.Id == step.Position)?.NameRu ?? step.Position;
        return position + (step.Direction switch { RunDirection.Up => " ↑", RunDirection.Down => " ↓", _ => " ↑↓" });
    }

    private void SelectProgram(TrainingProgram program)
    {
        if (selected == program) return;
        if (program.IsRhythm) rhythmProgram = program;
        else guitarProgram = programs[program.Id] = program;
        selected = program;
        RefreshPrograms();
    }

    private void RefreshPrograms()
    {
        var mode = (PracticeMode)modeIndex;
        StageProgress[] Results(TrainingProgram p) => p.IsRhythm
            ? p.RhythmProgress(rhythmRounds, (RhythmMode)rhythmModeIndex) : p.Progress(entries, mode);
        var choices = IsRhythm ? TrainingProgram.RhythmPrograms : TrainingProgram.All.Select(template => programs[template.Id]);
        Programs = choices.Select(p => new ProgramRow(p, Results(p).Count(x => x.Done),
                p == selected, ReactiveCommand.Create(() => SelectProgram(p)))).ToArray();
        var perRoot = entries.Where(e => e.ProgramStep?.ProgramId == selected.Id && e.Result.Mode == mode)
            .ToLookup(e => e.ProgramStep!.Root);
        ProgramRoots = !selected.CanChangeRoot ? [] : roots.Select(root =>
        {
            var variant = selected.InKey(root);
            var passed = variant.Progress(perRoot[root], mode).Count(x => x.Done);
            return new TonicChoice(root, $"{root} · пройдено {passed} из {variant.Steps.Count}",
                root == selected.Root, passed > 0, ReactiveCommand.Create(() => SelectProgram(variant)));
        }).ToArray();
        var done = Results(selected);
        NextIndex = Math.Max(0, Array.FindIndex(done, x => !x.Done));
        Stages = selected.Steps.Select((s, i) => new StageRow(i, Title(s), Detail(s), done[i], !done[i].Done && i == NextIndex,
            !IsRhythm && mode == PracticeMode.Study ? "Свободно" : $"{s.Bpm} BPM",
            ReactiveCommand.CreateFromTask(() => launch(selected, i, mode)))).ToArray();
        Notify(nameof(Programs), nameof(Stages), nameof(Selected), nameof(ProgramRoots), nameof(PentatonicIndex),
            nameof(StartText), nameof(ModeHint), nameof(IsRhythm));
    }

    private void RefreshSkills()
    {
        if (Category == 4)
        {
            SkillRoots = [];
            var history = rhythmRounds.ToLookup(r => r.Pattern);
            Skills = Enum.GetValues<RhythmPattern>().Select(p => CreateRhythmSkill(p, history[p].ToArray())).ToArray();
        }
        else if (Category == 0)
        {
            SkillRoots = [];
            Skills = TechniqueDrill.All.Select(d => CreateSkill(d.Name, d.Group, new(d.Bpm, new(d.Id, 9)),
                entries.Where(e => e.Exercise.Drill?.Id == d.Id))).ToArray();
        }
        else
        {
            var group = scales.Where(s => Category switch
            {
                1 => s.CategoryId == "pentatonic", 2 => s.CategoryId == "mode",
                _ => s.CategoryId is not ("pentatonic" or "mode")
            }).ToArray();
            var ids = group.Select(s => s.Id).ToHashSet();
            var history = entries.Where(e => e.Exercise.Drill == null && ids.Contains(e.Exercise.Scale) &&
                PracticeRating.IsFull(e)).ToArray();
            var perRoot = history.ToLookup(e => e.Exercise.Root);
            var perScale = (skillRoot == null ? history : perRoot[skillRoot]).ToLookup(e => e.Exercise.Scale);
            SkillRoots = [Choice(null, history.Length), .. roots.Select(r => Choice(r, perRoot[r].Count()))];
            Skills = group.Select(s => CreateSkill(skillRoot == null ? s.NameRu : $"{skillRoot} · {s.NameRu}", s.NameEn,
                new(60, null, s.Id, skillRoot ?? "A", PositionBuilder.IsSeven(s) ? "caged-e" : PositionIds.One),
                perScale[s.Id])).ToArray();
        }
        Notify(nameof(SkillRoots), nameof(Skills));

        TonicChoice Choice(string? root, int count) => new(root ?? "Все", $"{root ?? "Все тоники"} · проходов {count}",
            root == skillRoot, root != null && count > 0, ReactiveCommand.Create(() =>
            {
                if (skillRoot == root) return;
                skillRoot = root;
                RefreshSkills();
            }));
    }

    private SkillRow CreateRhythmSkill(RhythmPattern pattern, RhythmRound[] rounds, int? beats = null)
    {
        var last = rounds.FirstOrDefault();
        var step = new TrainingStep(last?.Bpm ?? 80, null, Pattern: pattern, Beats: last?.Beats ?? 4);
        var variants = beats.HasValue ? [] : rounds.GroupBy(r => r.Beats)
            .Select(g => CreateRhythmSkill(pattern, g.ToArray(), g.Key)).ToArray();
        return new(beats.HasValue ? $"{beats}/4" : Title(step),
            last == null ? "Ещё не сыграно" : $"Последний раз · {last.Beats}/4 · {last.Bpm} BPM",
            SkillProgress.CalculateRhythm(rounds), ReactiveCommand.CreateFromTask(() => practice(step)),
            variants, rounds.Sum(r => PracticeRating.For(r).Xp));
    }

    private SkillRow CreateSkill(string name, string detail, TrainingStep first, IEnumerable<PracticeEntry> history)
    {
        var rounds = history.Where(PracticeRating.IsFull).ToArray();
        var variants = rounds.GroupBy(e => (e.Exercise.Drill, e.Exercise.Root, e.Exercise.Position, e.Exercise.Direction))
            .Select(g =>
            {
                var entry = g.First();
                var key = entry.Exercise;
                Enum.TryParse<RunDirection>(key.Direction, out var direction);
                var step = new TrainingStep(entry.Result.Bpm, key.Drill, key.Scale, key.Root, key.Position, direction);
                string title = key.Drill == null ? $"{key.Root} · {Detail(step)}" : $"С лада {key.Drill.StartFret}";
                return new SkillRow(title, $"Проходов · {g.Count()}", SkillProgress.Calculate(g),
                    ReactiveCommand.CreateFromTask(() => practice(step)), []);
            }).ToArray();
        return new(name, detail, SkillProgress.Calculate(rounds),
            variants.FirstOrDefault()?.Play ?? ReactiveCommand.CreateFromTask(() => practice(first)), variants);
    }

    private void Notify(params string[] properties)
    {
        foreach (var name in properties) this.RaisePropertyChanged(name);
    }
}
