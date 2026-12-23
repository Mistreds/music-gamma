using Avalonia.Threading;
using Gamma.Core.Training;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class RhythmViewModel : ViewModelBase, IDisposable
{
    private readonly ITabPlayback output;
    private readonly Func<RhythmRound, Task> saveRound;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly RhythmResult?[] marks = new RhythmResult?[32];
    private readonly Queue<double> heard = new(64);
    public IReadOnlyCollection<double> Heard => heard;
    private RhythmJudge judge = null!;
    private int meterIndex, patternIndex = 3, styleIndex, soundIndex, modeIndex, bpm = 80;
    private int generation;
    private long beat = -1;
    private bool running, opening, paused;
    private string counter = "", feedback = "", summary = "", detail = "";
    private double elapsed;
    private long unscoredRounds;

    public RhythmViewModel(ITabPlayback output, GuitarInputViewModel input, Func<RhythmRound, Task> saveRound)
    {
        this.output = output;
        this.saveRound = saveRound;
        Input = input;
        input.Strike += OnStrike;
        timer.Tick += OnFrame;
        PlayCommand = ReactiveCommand.CreateFromTask(ToggleAsync);
        StopCommand = ReactiveCommand.Create(Stop);
        ProgramsCommand = ReactiveCommand.Create(() => ProgramsRequested?.Invoke());
        NextCommand = ReactiveCommand.CreateFromTask(NextStageAsync);
        Rebuild();
    }

    public GuitarInputViewModel Input { get; }
    public ReactiveCommand<Unit, Unit> PlayCommand { get; }
    public ReactiveCommand<Unit, Unit> StopCommand { get; }
    public IReadOnlyList<string> Meters { get; } = ["4/4", "3/4", "2/4"];
    public IReadOnlyList<string> Patterns => PatternNames;
    public static IReadOnlyList<string> PatternNames { get; } =
        ["Четверти", "Восьмые", "Шестнадцатые", "Галоп", "Обратный галоп", "Бой «шестёрка»", "Смена по тактам",
         "Триоли 1/4", "Триоли 1/8", "Триоли 1/16", "Шаффл", "Восьмые ↔ триоли"];
    public IReadOnlyList<string> Styles { get; } = ["По рисунку", "Только вниз", "Переменный"];
    public IReadOnlyList<string> Sounds { get; } = ["Открытая E", "Глушёные струны", "Аккорд Em", "Рифф на 6-й"];
    public IReadOnlyList<string> Modes { get; } = ["С проверкой", "С образцом", "Под метроном"];
    public bool Checking => modeIndex == 0;
    public bool Running => running;
    public bool CanEdit => !running && !opening && !InProgram;
    public bool HasSession => running || paused || opening;
    public string PlayText => opening ? "Подключение…" : running ? "Пауза" : paused ? "Продолжить" : finished ? "Повторить" : "Играть";
    public string Counter { get => counter; private set => this.RaiseAndSetIfChanged(ref counter, value); }
    public string Feedback { get => feedback; private set => this.RaiseAndSetIfChanged(ref feedback, value); }
    public string Summary { get => summary; private set => this.RaiseAndSetIfChanged(ref summary, value); }
    public string Detail { get => detail; private set => this.RaiseAndSetIfChanged(ref detail, value); }
    private string reward = "";
    public string Reward { get => reward; private set => this.RaiseAndSetIfChanged(ref reward, value); }
    public string Legend => Plan.Sound switch
    {
        RhythmSound.Em => "Em — аккорд ми минор   ·   ↓ вниз     ↑ вверх",
        RhythmSound.Muted => "× — удар по глушёным струнам   ·   ↓ вниз     ↑ вверх",
        _ => "6-я струна E   ·   Цифры указывают лад, 0 — открытая струна   ·   ↓ вниз     ↑ вверх"
    };
    public RhythmPlan Plan { get; private set; } = null!;
    public double Position => Math.Min(Plan.EndTick, elapsed / Plan.TickSeconds);
    public event Action? Frame;

    public int MeterIndex
    {
        get => meterIndex;
        set
        {
            if (!CanEdit || value is < 0 or > 2 || value == meterIndex) return;
            this.RaiseAndSetIfChanged(ref meterIndex, value);
            if (value != 0 && patternIndex == (int)RhythmPattern.Strum) PatternIndex = 1;
            else Rebuild();
        }
    }

    public int PatternIndex
    {
        get => patternIndex;
        set
        {
            if (!CanEdit || (uint)value >= (uint)Patterns.Count || value == patternIndex) return;
            this.RaiseAndSetIfChanged(ref patternIndex, value);
            if (value == (int)RhythmPattern.Strum && meterIndex != 0) MeterIndex = 0;
            else Rebuild();
        }
    }
    public int StyleIndex { get => styleIndex; set => Select(ref styleIndex, value, Styles, nameof(StyleIndex)); }
    public int SoundIndex { get => soundIndex; set => Select(ref soundIndex, value, Sounds, nameof(SoundIndex)); }
    public int ModeIndex { get => modeIndex; set => Select(ref modeIndex, value, Modes, nameof(ModeIndex)); }
    public int Bpm
    {
        get => bpm;
        set
        {
            if (!CanEdit || value == bpm) return;
            this.RaiseAndSetIfChanged(ref bpm, Math.Clamp(value, 48, 160));
            Rebuild();
        }
    }

    private void Select(ref int field, int value, IReadOnlyList<string> list, string name)
    {
        if (!CanEdit || (uint)value >= (uint)list.Count || value == field) return;
        this.RaiseAndSetIfChanged(ref field, value, name);
        Rebuild();
    }

    private void Rebuild()
    {
        Plan = new(4 - MeterIndex, bpm, (RhythmPattern)patternIndex, (PickStyle)styleIndex, (RhythmSound)soundIndex, InProgram);
        completedRound = null;
        unscoredRounds = 0;
        Array.Clear(bars);
        finished = false;
        judge = new(Plan);
        Reward = Checking ? "XP за каждые 4 такта от 80%" : "";
        paused = false;
        elapsed = 0;
        beat = -1;
        Array.Clear(marks);
        heard.Clear();
        Counter = $"Отсчёт · {Plan.Beats} доли";
        Feedback = Checking ? "Играйте, когда нота пересекает линию с точкой." :
            modeIndex == 1 ? "Слушайте образец и повторяйте рисунок." : "Играйте по дорожке под метроном.";
        Summary = Checking ? "Проверяются моменты ударов. Направление штриха показано стрелками." :
            "Вход для гитары выключен.";
        Describe(0);
        Publish();
    }

    private void Describe(long tick)
    {
        var pattern = Plan.PatternAt(tick);
        string lengths = pattern switch
        {
            RhythmPattern.Quarters => "1/4",
            RhythmPattern.Eighths => "1/8 + 1/8",
            RhythmPattern.Sixteenths => "4 × 1/16",
            RhythmPattern.Gallop => "1/8 + 1/16 + 1/16",
            RhythmPattern.ReverseGallop => "1/16 + 1/16 + 1/8",
            RhythmPattern.QuarterTriplets => Plan.Beats == 3 ? "3 удара за 2 доли · цикл 2 такта" : "3 удара за 2 доли",
            RhythmPattern.EighthTriplets => "3 удара на долю",
            RhythmPattern.SixteenthTriplets => "2 тройки на долю",
            RhythmPattern.Shuffle => "первая и третья ноты триоли",
            _ => "6 ударов за такт"
        };
        Detail = $"{Patterns[(int)pattern]}   ·   {lengths}";
    }

    public async Task ToggleAsync()
    {
        if (opening || saving) return;
        CancelAdvance();
        if (running) { Pause(); return; }
        if (!paused) Rebuild();
        int run = ++generation;
        opening = true;
        Publish();
        try
        {
            if (Checking && !await Input.StartAsync(false, OnFault)) return;
            if (run != generation) return;
            await output.PlaySessionAsync();
            if (run != generation) return;
            if (!output.OutputAvailable)
            {
                OnFault("Аудиовыход недоступен. Проверьте устройство вывода.");
                return;
            }
            output.BeginRhythm(Plan, modeIndex == 1, true, paused ? elapsed : null);
            running = true;
            paused = false;
            beat = long.MinValue;
            Feedback = Checking ? "Дождитесь конца отсчёта" : "Следите за линией удара";
            timer.Start();
            OnFrame(null, EventArgs.Empty);
        }
        catch (Exception ex) { OnFault(ex.Message); }
        finally
        {
            if (run == generation) { opening = false; Publish(); }
        }
    }

    private void OnStrike(double timestamp)
    {
        if (!running || !Checking) return;
        var clock = output.RhythmClock;
        double seconds = clock.Elapsed + timestamp - clock.Timestamp - Input.Delay / 1000d;
        // Show each detected attack immediately, including extra strokes, without snapping it to the score.
        if (heard.Count == 64) heard.Dequeue();
        heard.Enqueue(seconds / Plan.TickSeconds);
        judge.Add(seconds);
        if (!judge.CountInAudible) return;
        Stop();
        Feedback = "Слышны удары во время отсчёта";
        Summary = "Не играйте до первого такта. Используйте наушники и проверьте, что выбран вход гитары, а не Loopback.";
    }

    private void OnFault(string reason)
    {
        if (!opening && !running) return;
        Pause();
        Feedback = reason;
    }

    private void OnFrame(object? sender, EventArgs args)
    {
        if (!running) return;
        elapsed = output.RhythmClock.Elapsed;
        long current = Math.Max(-Plan.Beats, (long)Math.Floor(Math.Min(Position, Plan.EndTick - 1) / Plan.TicksPerBeat));
        if (current != beat)
        {
            beat = current;
            Counter = beat < 0 ? $"Отсчёт · {beat + Plan.Beats + 1} из {Plan.Beats}" :
                $"Такт {beat / Plan.Beats + 1}{(InProgram ? " из 4" : "")}   ·   Доля {beat % Plan.Beats + 1}";
            if (beat % Plan.Beats == 0) Describe(beat * Plan.TicksPerBeat);
            if (Checking && beat >= 0 && judge.Total == 0) Feedback = "Слушаю удары…";
        }
        // Give the device and the analysis worker time to deliver the last attack.
        if (Checking)
            while (judge.TryEvaluate(elapsed - Input.Delay / 1000d - .055, out var result))
                Score(result);
        if (!Checking && !InProgram && Position >= (unscoredRounds + 1) * RhythmPlan.RoundBars * Plan.BarTicks)
        {
            unscoredRounds = (long)(Position / (RhythmPlan.RoundBars * Plan.BarTicks));
            _ = RecordRoundAsync(judge, new(Plan.Pattern, Plan.Beats, bpm, 0, 0, 0, Mode: (RhythmMode)modeIndex));
        }
        if (InProgram && Position >= Plan.EndTick && (!Checking || completedRound != null))
            _ = FinishStageAsync();
        Frame?.Invoke();
    }

    private void Score(RhythmResult result)
    {
        if (InProgram)
        {
            ref var bar = ref bars[result.Tick / Plan.BarTicks];
            bar.Total++;
            bar.Extra += result.Extras;
            if (result.Grade == RhythmGrade.OnTime) bar.Hits++;
        }
        marks[result.Tick % marks.Length] = result;
        string label = result.Grade switch
        {
            RhythmGrade.OnTime => "Вовремя", RhythmGrade.Early => "Рано",
            RhythmGrade.Late => "Поздно", _ => "Пропуск"
        };
        Feedback = result.DeltaMs is double delta ? $"{label} · {delta:+0;-0;0} мс" : label;
        if (result.Extras > 0) Feedback += $" · лишних {result.Extras}";
        if (judge.Total >= 4 && judge.Missed == judge.Total && judge.Extra == 0)
            Feedback = "Ударов не слышно. Проверьте вход и уровень сигнала.";
        Summary = $"Вовремя {judge.OnTime}/{judge.Total}    Рано {judge.Early}    Поздно {judge.Late}    " +
                  $"Пропущено {judge.Missed}    Лишних {judge.Extra}";
        this.RaisePropertyChanged(nameof(Accuracy));
        if (judge.CompletedRound is { } round)
        {
            if (InProgram) completedRound = round;
            else _ = RecordRoundAsync(judge, round);
        }
    }

    private async Task RecordRoundAsync(RhythmJudge session, RhythmRound round)
    {
        try
        {
            await saveRound(round);
            if (session != judge || !Checking) return;
            var grade = PracticeRating.For(round);
            string stars = grade.Stars == 0 ? "" : $"  ·  {grade.Percent}%  {MusicianProfileViewModel.Stars(grade.Stars)}";
            Reward = $"Последние 4 такта{stars}\n{MusicianProfileViewModel.RewardText(grade)}";
        }
        catch (Exception ex)
        {
            if (session != judge) return;
            if (Checking) Reward = "Не удалось сохранить ритм. " + ex.Message;
            else Feedback = "Не удалось сохранить ритм. " + ex.Message;
        }
    }

    public string Accuracy => Checking && judge.Total > 0 ? $"{judge.Accuracy:0}%" : "";
    public RhythmResult? Mark(long tick) =>
        tick >= 0 && marks[tick % marks.Length] is { } result && result.Tick == tick ? result : null;

    public void Pause()
    {
        if (!running && !opening) return;
        generation++;
        timer.Stop();
        if (running)
        {
            elapsed = output.RhythmClock.Elapsed;
            output.Pause();
            paused = true;
        }
        running = opening = false;
        if (Checking) Input.Stop();
        Publish();
    }

    public void Stop()
    {
        if (advance != null)
        {
            CancelAdvance();
            Counter = "Автопереход отменён";
            Publish();
            return;
        }
        Pause();
        paused = false;
        elapsed = 0;
        Counter = "Остановлено";
        if (judge.Total > 0) Feedback = $"Вовремя {judge.OnTime} из {judge.Total}";
        else Feedback = "Готово к старту";
        Array.Clear(marks);
        heard.Clear();
        Describe(0);
        Publish();
    }

    private void Publish()
    {
        this.RaisePropertyChanged(nameof(Legend));
        this.RaisePropertyChanged(nameof(PlayText));
        this.RaisePropertyChanged(nameof(Running));
        this.RaisePropertyChanged(nameof(CanEdit));
        this.RaisePropertyChanged(nameof(HasSession));
        PublishStage();
        this.RaisePropertyChanged(nameof(Checking));
        this.RaisePropertyChanged(nameof(Accuracy));
        Frame?.Invoke();
    }

    public void Dispose()
    {
        Leave();
        Input.Strike -= OnStrike;
        timer.Tick -= OnFrame;
    }
}
