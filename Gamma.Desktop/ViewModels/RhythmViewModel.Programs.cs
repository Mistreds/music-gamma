using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed record RhythmBarResult(int Number, int Hits, int Total, int Extra)
{
    public string Label => $"Такт {Number}";
    public int Percent => Total == 0 ? 0 : 100 * Hits / (Total + Extra);
    public string Detail => $"{Hits} из {Total}" + (Extra > 0 ? $" · лишних {Extra}" : "");
}

public sealed partial class RhythmViewModel
{
    private TrainingProgram? program;
    private int stage;
    private bool[] passed = [];
    private (int Meter, int Pattern, int Bpm, int Mode) previous;
    private RhythmRound? completedRound;
    private CancellationTokenSource? advance;
    private bool saving, finished;
    private readonly (int Hits, int Total, int Extra)[] bars = new (int, int, int)[RhythmPlan.RoundBars];
    public IReadOnlyList<RhythmBarResult> BarResults { get; private set; } = [];
    public bool ResultVisible => InProgram && finished;
    public int PassedCount => passed.Count(done => done);
    public int StageCount => program?.Steps.Count ?? 1;
    public string PassedText => $"Пройдено {PassedCount} из {StageCount}";
    public string ResultHeading => saving ? "Сохраняем результат…" : Feedback;
    public string ResultTip
    {
        get
        {
            if (!Checking) return "Четыре такта без проверки";
            if (judge.Total == judge.Missed && judge.Extra == 0) return "Ударов не слышно. Проверьте вход и уровень сигнала.";
            if (judge.OnTime == judge.Total && judge.Extra == 0) return "Все удары вовремя";
            if (judge.Extra > judge.Total - judge.OnTime) return "Следите за паузами между ударами";
            if (judge.Early > judge.Late + judge.Missed) return "Вы опережаете метроном";
            if (judge.Late > judge.Early + judge.Missed) return "Вы отстаёте от метронома";
            return $"Разберите такт {BarResults.MinBy(b => b.Percent)?.Number} с образцом";
        }
    }

    public event Action? ProgramsRequested;
    public ReactiveCommand<Unit, Unit> ProgramsCommand { get; }
    public ReactiveCommand<Unit, Unit> NextCommand { get; }
    public bool InProgram => program != null;
    public bool CanPlay => !saving && !opening;
    public bool CanStop => HasSession || advance != null;
    public bool HasNext => program != null && stage + 1 < program.Steps.Count;
    public string ProgramsText => InProgram ? "К программе" : "Программы";
    public string StopText => advance == null ? "Стоп" : "Отменить переход";
    public string NextText => finished && (!Checking || completedRound != null && PracticeRating.For(completedRound).Stars > 0)
        ? "Дальше" : "Пропустить";
    public string StageTitle => program == null ? "" : $"{program.Title}   ·   {stage + 1} из {program.Steps.Count}   ·   {Plan.Beats}/4   ·   {Bpm} BPM";
    public string StageHint => !InProgram ? "" :
        $"{Modes[modeIndex]}   ·   {Styles[styleIndex]}   ·   {Sounds[soundIndex]}   ·   " +
        (HasNext ? $"Далее — {Patterns[(int)program!.Steps[stage + 1].Pattern!.Value]}, {program.Steps[stage + 1].Beats}/4, {program.Steps[stage + 1].Bpm} BPM" : "Последнее задание");

    private void PublishStage()
    {
        this.RaisePropertyChanged(nameof(InProgram));
        this.RaisePropertyChanged(nameof(CanPlay));
        this.RaisePropertyChanged(nameof(CanStop));
        this.RaisePropertyChanged(nameof(HasNext));
        this.RaisePropertyChanged(nameof(ProgramsText));
        this.RaisePropertyChanged(nameof(StopText));
        this.RaisePropertyChanged(nameof(NextText));
        this.RaisePropertyChanged(nameof(StageTitle));
        this.RaisePropertyChanged(nameof(StageHint));
        this.RaisePropertyChanged(nameof(ResultVisible));
        this.RaisePropertyChanged(nameof(ResultHeading));
        this.RaisePropertyChanged(nameof(ResultTip));
        this.RaisePropertyChanged(nameof(BarResults));
        this.RaisePropertyChanged(nameof(StageCount));
        this.RaisePropertyChanged(nameof(PassedCount));
        this.RaisePropertyChanged(nameof(PassedText));
    }

    public Task StartProgramAsync(TrainingProgram selected, int index, int mode, IReadOnlyList<StageRow> stages)
    {
        previous = (meterIndex, patternIndex, bpm, modeIndex);
        passed = stages.Select(s => s.Done).ToArray();
        program = selected;
        modeIndex = mode;
        return PlayStageAsync(index);
    }

    private async Task PlayStageAsync(int index)
    {
        CancelAdvance();
        Pause();
        stage = index;
        OpenPattern(program!.Steps[index]);
        await ToggleAsync();
    }

    public void OpenPattern(TrainingStep step)
    {
        meterIndex = 4 - step.Beats;
        patternIndex = (int)step.Pattern!.Value;
        bpm = step.Bpm;
        RefreshSettings();
    }

    private void RefreshSettings()
    {
        Rebuild();
        this.RaisePropertyChanged(nameof(MeterIndex));
        this.RaisePropertyChanged(nameof(PatternIndex));
        this.RaisePropertyChanged(nameof(Bpm));
        this.RaisePropertyChanged(nameof(ModeIndex));
    }

    private Task NextStageAsync() => HasNext && CanPlay ? PlayStageAsync(stage + 1) : Task.CompletedTask;

    private async Task FinishStageAsync()
    {
        var current = program!;
        var round = (completedRound ?? new(Plan.Pattern, Plan.Beats, bpm, 0, 0, 0)) with
        {
            ProgramStep = current.StepId(stage), Mode = (RhythmMode)modeIndex
        };
        saving = true;
        Pause();
        paused = false;
        BarResults = Checking ? bars.Select((b, i) => new RhythmBarResult(i + 1, b.Hits, b.Total, b.Extra)).ToArray() : [];
        finished = true;
        int run = generation;
        Counter = "4 такта сыграны";
        Publish();
        try { await saveRound(round); }
        catch (Exception ex)
        {
            if (generation == run) Feedback = "Не удалось сохранить результат. " + ex.Message;
            return;
        }
        finally
        {
            if (generation == run) { saving = false; Publish(); }
        }
        if (generation != run) return;
        var rating = PracticeRating.For(round);
        if (Checking) Reward = $"{MusicianProfileViewModel.Stars(rating.Stars)}\n{MusicianProfileViewModel.RewardText(rating)}";
        if (!current.Passed(stage, round))
        {
            Feedback = "Попробуйте ещё раз. Для перехода нужно 80%.";
            Publish();
            return;
        }

        passed[stage] = true;
        Feedback = !HasNext && passed.All(done => done) ? "Программа пройдена!" : "Задание пройдено";
        if (!HasNext) { Publish(); return; }

        using var countdown = new CancellationTokenSource();
        advance = countdown;
        Publish();
        try
        {
            for (int seconds = 4; seconds > 0; seconds--)
            {
                Counter = $"Следующее задание через {seconds} с";
                await Task.Delay(1000, countdown.Token);
                countdown.Token.ThrowIfCancellationRequested();
            }
            advance = null;
            await NextStageAsync();
        }
        catch (OperationCanceledException) when (countdown.IsCancellationRequested) { }
    }

    private void CancelAdvance()
    {
        advance?.Cancel();
        advance = null;
    }

    public void Leave()
    {
        Pause();
        if (!InProgram) return;
        generation++;
        CancelAdvance();
        saving = false;
        program = null;
        (meterIndex, patternIndex, bpm, modeIndex) = previous;
        RefreshSettings();
    }
}
