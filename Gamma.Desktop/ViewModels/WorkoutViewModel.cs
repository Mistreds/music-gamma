using Gamma.Core.Theory;
using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class WorkoutViewModel : ViewModelBase, IDisposable
{
    private readonly MusicianProfileViewModel profile;
    private readonly Func<int, Task> open;
    private readonly bool[] passed;
    private readonly List<PracticeEntry> rounds = [];
    private MusicianProgress progress;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? countdown;
    private int index;
    private int remaining;
    private int earned;
    private bool resultVisible;
    private bool busy;
    private bool fingers = true;

    public WorkoutViewModel(TrainingProgram program, int start, PracticeMode mode, MusicianProfileViewModel profile,
        Func<int, Task> open, Action<bool> setLabels)
    {
        Program = program;
        index = start;
        Mode = mode;
        this.profile = profile;
        progress = profile.Progress;
        this.open = open;
        passed = profile.Stages.Select(s => s.Done).ToArray();
        NextCommand = ReactiveCommand.CreateFromTask(() => GoAsync(index + 1));
        RetryCommand = ReactiveCommand.CreateFromTask(() => GoAsync(index));
        WaitCommand = ReactiveCommand.Create(CancelCountdown);
        LabelCommand = ReactiveCommand.Create(() =>
        {
            fingers = !fingers;
            setLabels(fingers);
            this.RaisePropertyChanged(nameof(LabelText));
        });
    }

    public TrainingProgram Program { get; }
    public PracticeMode Mode { get; }
    public CancellationToken Token => lifetime.Token;
    public ProgramStepId StepId => Program.StepId(index);
    public int Index => index;
    public TrainingStep Step => Program.Steps[index];
    public bool Fingers => fingers;
    public string LabelText => fingers ? "Ноты" : "Пальцы";
    public string Heading => Program.Title + (Program.CanChangeRoot ? $" · {Program.Root}" : "") +
        $"   /   {index + 1} из {Program.Steps.Count}";
    public string Title => profile.Title(Step);
    public string Detail => MusicianProfileViewModel.Detail(Step);
    public string Cue { get; private set; } = "";
    public string ModeText => Mode switch
    {
        PracticeMode.Study => "Разбор", PracticeMode.Timed => $"Проверка · старт {Step.Bpm} BPM",
        _ => $"С образцом · старт {Step.Bpm} BPM"
    };
    public bool HasNext => index + 1 < Program.Steps.Count;
    public string NextTitle
    {
        get
        {
            if (!HasNext) return "";
            var next = Program.Steps[index + 1];
            string tempo = Mode == PracticeMode.Study ? "" : $" · {next.Bpm} BPM";
            return $"Далее · {profile.Title(next)} · {MusicianProfileViewModel.Detail(next)}{tempo}";
        }
    }
    public string NextText => remaining > 0 ? $"Дальше через {remaining} с" : "Дальше";
    public bool Counting => remaining > 0;
    public string Summary => $"Пройдено {passed.Count(x => x)} из {passed.Length}   ·   За занятие +{earned} XP";
    public string Unlock { get; private set; } = "";
    public bool HasUnlock => Unlock.Length != 0;
    public double LevelXp => progress.Experience.Level.Percent;
    public string LevelText => $"Уровень {progress.Level}   ·   {progress.Experience.Level.Earned:N0} из {progress.Experience.Level.Required:N0} XP";
    public bool ShowStars => Mode != PracticeMode.Independent;
    public bool BlockInput => Busy || ResultVisible;
    public bool Busy
    {
        get => busy;
        set
        {
            this.RaiseAndSetIfChanged(ref busy, value);
            this.RaisePropertyChanged(nameof(BlockInput));
        }
    }
    public bool ResultVisible
    {
        get => resultVisible;
        private set
        {
            this.RaiseAndSetIfChanged(ref resultVisible, value);
            this.RaisePropertyChanged(nameof(BlockInput));
        }
    }
    public string Stars { get; private set; } = "";
    public string ResultTitle { get; private set; } = "";
    public string ResultDetail { get; private set; } = "";
    public string Reward { get; private set; } = "";
    public bool HasReward => Reward.Length > 0;
    public ReactiveCommand<Unit, Unit> NextCommand { get; }
    public ReactiveCommand<Unit, Unit> RetryCommand { get; }
    public ReactiveCommand<Unit, Unit> WaitCommand { get; }
    public ReactiveCommand<Unit, Unit> LabelCommand { get; }

    public void Describe(PracticeWorkspaceViewModel exercise)
    {
        if (exercise is DrillWorkspaceViewModel drill) Cue = drill.Drill.Cue;
        else if (exercise is PositionWorkspaceViewModel position)
        {
            var scale = position.Data.Scale;
            var root = position.Request.Root;
            var names = scale.Steps.Select(s => Harmony.NoteAt(root.PitchClass, root.UseFlats, scale,
                root.PitchClass.Value + s.SemitoneOffset));
            Cue = $"Ноты  {string.Join("  ", names)}     Ступени  {string.Join("  ", scale.Steps.Select(s => s.DegreeLabel))}";
        }
        this.RaisePropertyChanged(nameof(Cue));
    }

    public async Task GoAsync(int target)
    {
        if (Busy || (uint)target >= Program.Steps.Count || lifetime.IsCancellationRequested) return;
        CancelCountdown();
        Busy = true;
        ResultVisible = false;
        index = target;
        foreach (var name in new[] { nameof(Index), nameof(Heading), nameof(Title), nameof(Detail),
            nameof(ModeText), nameof(HasNext), nameof(NextTitle) })
            this.RaisePropertyChanged(name);
        try { await open(index); }
        finally { Busy = false; }
    }

    public async Task FinishAsync(PracticeEntry? entry, IReadOnlyList<PlaybackNote> notes)
    {
        if (lifetime.IsCancellationRequested) return;
        var rating = entry == null ? default : PracticeRating.For(entry);
        bool success = entry != null && Program.Passed(index, entry);
        bool newPass = success && !passed[index];
        if (success) passed[index] = true;
        bool finished = success && (newPass || !HasNext) && passed.All(x => x);
        earned += rating.Xp;
        Unlock = "";
        var before = progress;
        if (entry?.Result.Complete == true)
        {
            rounds.Add(entry);
            progress = profile.WithSession(rounds);
        }
        if (rating.Xp > 0)
        {
            var newBadges = progress.Badges.Where((b, i) => b.Earned && !before.Badges[i].Earned)
                .Select(b => $"Награда «{b.Title}»").ToList();
            if (progress.Level > before.Level) newBadges.Insert(0, $"Новый уровень {progress.Level}!");
            if (progress.Level > before.Level && progress.Experience.Level.Rank != before.Experience.Level.Rank)
                newBadges.Add($"Новое звание «{progress.Experience.Level.Rank}»");
            Unlock = string.Join("  ·  ", newBadges);
        }
        else if (!success && entry != null && entry.Result.Steps.FirstOrDefault(s => !s.Pitch || !s.OnBeat || s.Extras > 0)
            is { } miss && (uint)miss.Index < notes.Count)
        {
            var target = notes[miss.Index];
            string issue = miss.Unrated ? "звук не распознан" : miss.Missed ? "пропуск" : !miss.Pitch ? "проверьте ноту" :
                !miss.OnBeat ? miss.DeltaMs < 0 ? "слишком рано" : "слишком поздно" : "лишний удар";
            Unlock = $"Шаг {miss.Index + 1} · {target.Pitch}, струна {target.StringIndex + 1}, лад {target.Fret} — {issue}.";
        }
        Stars = Mode == PracticeMode.Independent ? "" : MusicianProfileViewModel.Stars(rating.Stars);
        ResultTitle = !success ? "Ещё одна попытка" :
            finished ? "Программа пройдена!" :
            rating.Stars == 3 ? "Без единой ошибки!" : Mode == PracticeMode.Independent ? "Проход завершён" : "Отличный проход!";
        ResultDetail = entry == null ? "Результат не сохранён. Повторите задание." :
            !entry.Result.Complete ? "Проход прерван. Начните заново, чтобы получить оценку." :
            Mode == PracticeMode.Independent ? "Самостоятельно · без оценки" :
            $"{rating.Percent}% · ноты {entry.Result.Correct}/{entry.Result.Steps.Length}" +
            (Mode == PracticeMode.Timed ? $" · ритм {entry.Result.InTime}/{entry.Result.Steps.Length} · лишних {entry.Result.Extras}" : "") +
            (success ? "" : " · цель 80%");
        Reward = rating.Xp == 0 ? "" : MusicianProfileViewModel.RewardText(rating);
        foreach (var name in new[] { nameof(Stars), nameof(ResultTitle), nameof(ResultDetail), nameof(Summary),
            nameof(Reward), nameof(HasReward), nameof(Unlock), nameof(HasUnlock), nameof(LevelXp), nameof(LevelText) })
            this.RaisePropertyChanged(name);
        ResultVisible = true;
        if (!success || !HasNext || finished) return;
        using var timer = new CancellationTokenSource();
        countdown = timer;
        try
        {
            for (int seconds = 4; seconds > 0; seconds--)
            {
                SetRemaining(seconds);
                await Task.Delay(TimeSpan.FromSeconds(1), timer.Token);
            }
            if (!timer.IsCancellationRequested) await GoAsync(index + 1);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
    }

    private void SetRemaining(int value)
    {
        remaining = value;
        this.RaisePropertyChanged(nameof(NextText));
        this.RaisePropertyChanged(nameof(Counting));
    }

    private void CancelCountdown()
    {
        countdown?.Cancel();
        countdown = null;
        SetRemaining(0);
    }

    public void Dispose()
    {
        CancelCountdown();
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
