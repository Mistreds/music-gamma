using System.Diagnostics;
using System.Text.Json;
using Avalonia.Threading;
using Gamma.Audio.Input;
using Gamma.Core.Audio;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Core.Training;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class ChordTrainerViewModel : ViewModelBase, IDisposable
{
    private sealed record Settings(string[] Symbols, int Level, bool Timed, int Seconds);
    private enum CheckMode { Off, Strings, Strum }

    private readonly ITabPlayback output;
    private readonly GuitarInputViewModel input;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly Stopwatch elapsed = new();
    private ChordDeck deck;
    private GuitarChord? inspected;
    private bool timed, previewing, inTheory;
    private CheckMode mode;
    private ChordResult? result;
    private double cardStart, advanceAt;
    private int seconds = 5, step, generation;
    private string feedback = "";

    public ChordTrainerViewModel(ITabPlayback output, GuitarInputViewModel input)
    {
        this.output = output;
        this.input = input;
        deck = new(Selection.Active);
        Selection.SelectionChanged += OnSelection;
        Selection.ShowRequested += ShowChord;
        ModeCommand = ReactiveCommand.Create<string>(mode =>
        {
            if (timed == (mode == "timed")) return;
            Pause();
            elapsed.Reset();
            this.RaiseAndSetIfChanged(ref timed, mode == "timed", nameof(Timed));
            PublishClock();
            Save();
        });
        AdvanceCommand = ReactiveCommand.Create(Advance);
        CloseInspectionCommand = ReactiveCommand.Create(CloseInspection);
        TimerCommand = ReactiveCommand.Create(ToggleTimer);
        PreviewCommand = ReactiveCommand.CreateFromTask(PreviewAsync);
        CheckCommand = ReactiveCommand.CreateFromTask(ToggleCheckAsync);
        StrumCommand = ReactiveCommand.CreateFromTask(ToggleStrumAsync);
        Theory = new ChordTheoryViewModel(PlayAsync, StopPreview);
        TheoryCommand = ReactiveCommand.Create<string>(page => OpenTheory(page == "current"));
        ReturnCommand = ReactiveCommand.Create(CloseTheory);
        FormulaCommand = ReactiveCommand.CreateFromTask(Theory.PlayFormulaAsync);
        GripCommand = ReactiveCommand.CreateFromTask(Theory.PlayGripAsync);
        NextLessonCommand = ReactiveCommand.Create(Theory.Next);
        ExerciseCommand = ReactiveCommand.Create(Theory.ShowExercise);
        input.Attack += OnAttack;
        timer.Tick += OnTick;
    }

    public ChordSelectionViewModel Selection { get; } = new();
    public ChordTheoryViewModel Theory { get; }
    public bool InTheory { get => inTheory; private set => this.RaiseAndSetIfChanged(ref inTheory, value); }
    public ReactiveCommand<string, Unit> TheoryCommand { get; }
    public ReactiveCommand<Unit, Unit> ReturnCommand { get; }
    public ReactiveCommand<Unit, Unit> FormulaCommand { get; }
    public ReactiveCommand<Unit, Unit> GripCommand { get; }
    public ReactiveCommand<Unit, Unit> NextLessonCommand { get; }
    public ReactiveCommand<Unit, Unit> ExerciseCommand { get; }
    public ReactiveCommand<string, Unit> ModeCommand { get; }
    public ReactiveCommand<Unit, Unit> AdvanceCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseInspectionCommand { get; }
    public ReactiveCommand<Unit, Unit> TimerCommand { get; }
    public ReactiveCommand<Unit, Unit> PreviewCommand { get; }
    public ReactiveCommand<Unit, Unit> CheckCommand { get; }
    public ReactiveCommand<Unit, Unit> StrumCommand { get; }
    public event Action? ChordChecked;
    public event Action<string>? SettingsChanged;
    public GuitarChord? Current => inspected ?? deck.Current;
    public bool Inspecting => inspected != null;
    public string InspectionHint => inspected == null ? "" : Selection.Active.Contains(inspected)
        ? $"{inspected.Symbol} уже в наборе. Чтобы убрать его, снимите галочку."
        : $"Чтобы добавить {inspected.Symbol} в набор, поставьте галочку слева.";
    public string CloseInspectionText => deck.Count > 0 ? "К тренировке" : "Закрыть";
    public bool HasChord => Current != null;
    public bool HasNext => !Inspecting && deck.Count > 1;
    public string Counter => Inspecting ? "Просмотр" : $"Круг {deck.Round}    ·    {deck.Position} / {deck.Count}";
    public string Upcoming => deck.Next?.Symbol ?? "";
    public string LevelText => Current == null ? "" : LevelName(Current.Level);
    internal static string LevelName(ChordLevel level) => level switch
    {
        ChordLevel.Easy => "Лёгкий",
        ChordLevel.Intermediate => "Средний",
        ChordLevel.Advanced => "Сложный",
        _ => ""
    };
    public string Frets => Current == null ? "" : "Лады от шестой струны к первой · " +
        string.Join(", ", Current.Strings.Select(s => s.Fret < 0 ? "пропуск" : s.Fret.ToString()));
    public string GripTip
    {
        get
        {
            if (Current is not { } chord) return "";
            var first = chord.Played[0];
            var last = chord.Played[^1];
            bool skip = first.StringIndex - last.StringIndex + 1 != chord.Played.Count;
            if (chord.Barres.Count > 0)
                return string.Join("\n", chord.Barres.Select(b =>
                    $"Баррэ пальцем {b.Finger} · лад {b.Fret}, струны {b.FromString + 1}–{b.ThroughString + 1}")) +
                    (skip ? "\nПропустите струну со знаком ×." : "");
            if (chord.Group == ChordGroup.Power) return "Играйте только три отмеченные струны. Остальные приглушите.";
            if (skip)
                return "Извлекайте звуки пальцами, пропуская струны со знаком ×.";
            return $"Играйте с {first.StringIndex + 1}-й по {last.StringIndex + 1}-ю струну. " +
                (chord.Played.Any(s => s.Fret == 0) ? "Открытые струны должны звучать свободно." :
                    "Ставьте пальцы ближе к ладовым порожкам.");
        }
    }

    public bool Timed => timed;
    public bool Running => elapsed.IsRunning;
    public string TimerText => Running ? "Пауза" : elapsed.Elapsed > TimeSpan.Zero ? "Продолжить" : "Начать";
    public double Remaining => Math.Max(0, seconds - elapsed.Elapsed.TotalSeconds);
    public string Countdown => $"{Remaining:0.0} с";
    public int Seconds
    {
        get => seconds;
        set
        {
            if (Running || seconds == value || value is < 1 or > 30) return;
            this.RaiseAndSetIfChanged(ref seconds, value);
            elapsed.Reset();
            PublishClock();
            Save();
        }
    }

    public GuitarInputViewModel Input => input;
    public bool Checking => mode != CheckMode.Off;
    public bool Strumming => mode == CheckMode.Strum;
    public bool ByString => mode == CheckMode.Strings;
    public string CheckText => ByString ? "Стоп · по струнам" : "По струнам";
    public string StrumText => Strumming ? "Стоп · аккорд" : "Одним ударом";
    public ChordString? Target => ByString ? Current?.Played[step] : null;
    public ChordResult? Result { get => result; private set => this.RaiseAndSetIfChanged(ref result, value); }
    public bool HasFeedback => feedback.Length > 0;
    public string Feedback
    {
        get => feedback;
        private set
        {
            this.RaiseAndSetIfChanged(ref feedback, value);
            this.RaisePropertyChanged(nameof(HasFeedback));
        }
    }

    private void Save() => SettingsChanged?.Invoke(JsonSerializer.Serialize(
        new Settings(Selection.Symbols.ToArray(), Selection.Level, Timed, Seconds)));

    public void Restore(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            if (JsonSerializer.Deserialize<Settings>(json) is not { Symbols: not null } config) return;
            Selection.Restore(config.Symbols, config.Level);
            this.RaiseAndSetIfChanged(ref timed, config.Timed, nameof(Timed));
            Seconds = Math.Clamp(config.Seconds, 1, 30);
        }
        catch (JsonException) { Feedback = "Не удалось восстановить набор аккордов. Выберите его заново."; }
    }

    private void OnSelection(GuitarChord? first)
    {
        Pause();
        elapsed.Reset();
        inspected = null;
        deck = new(Selection.Active, first: first ?? (Selection.Manual ? deck.Current : null));
        PublishCard();
        Save();
    }

    private void ShowChord(GuitarChord chord)
    {
        Pause();
        inspected = chord;
        PublishCard();
    }

    public void CloseInspection()
    {
        if (!Inspecting) return;
        StopPreview();
        inspected = null;
        PublishCard();
    }

    public void Advance()
    {
        if (Inspecting)
        {
            CloseInspection();
            return;
        }
        if (!HasChord) return;
        StopPreview();
        deck.Advance();
        if (Running) elapsed.Restart();
        else elapsed.Reset();
        PublishCard();
    }

    private void PublishCard()
    {
        step = 0;
        ResetResult();
        Feedback = Checking ? Prompt() : "";
        this.RaisePropertyChanged(nameof(Inspecting));
        this.RaisePropertyChanged(nameof(InspectionHint));
        this.RaisePropertyChanged(nameof(CloseInspectionText));
        this.RaisePropertyChanged(nameof(HasChord));
        this.RaisePropertyChanged(nameof(HasNext));
        this.RaisePropertyChanged(nameof(Current));
        this.RaisePropertyChanged(nameof(Counter));
        this.RaisePropertyChanged(nameof(Upcoming));
        this.RaisePropertyChanged(nameof(LevelText));
        this.RaisePropertyChanged(nameof(Frets));
        this.RaisePropertyChanged(nameof(GripTip));
        this.RaisePropertyChanged(nameof(Target));
        PublishClock();
    }

    public void ToggleTimer()
    {
        if (!Timed) return;
        CloseInspection();
        if (!HasChord) return;
        if (Running) Pause();
        else
        {
            elapsed.Start();
            timer.Start();
            PublishClock();
        }
    }

    private void OnTick(object? sender, EventArgs args)
    {
        if (advanceAt > 0 && GuitarCapture.Now >= advanceAt)
        {
            Advance();
            return;
        }
        if (!Running) return;
        if (Remaining <= 0) Advance();
        else PublishTime();
    }

    private void PublishTime()
    {
        this.RaisePropertyChanged(nameof(Remaining));
        this.RaisePropertyChanged(nameof(Countdown));
    }

    private void PublishClock()
    {
        this.RaisePropertyChanged(nameof(Running));
        this.RaisePropertyChanged(nameof(TimerText));
        PublishTime();
    }

    public void OpenTheory(bool explain)
    {
        Pause();
        Theory.Open(Current, explain);
        InTheory = true;
    }

    public void CloseTheory()
    {
        Pause();
        InTheory = false;
    }

    public Task PreviewAsync() => Current is { } chord && !Checking
        ? PlayAsync(chord.Played.Select(s => s.Midi).ToArray(), 20, null) : Task.CompletedTask;

    private async Task PlayAsync(IReadOnlyList<int> notes, int delay, Action<int>? highlight)
    {
        StopPreview();
        int run = generation;
        Feedback = "";
        try
        {
            await output.PlaySessionAsync();
            if (generation != run) return;
            if (!output.OutputAvailable)
            {
                Feedback = "Аудиовыход недоступен. Проверьте устройство вывода.";
                return;
            }
            previewing = true;
            for (int i = 0; i < notes.Count; i++)
            {
                if (generation != run) return;
                highlight?.Invoke(i);
                output.Pluck(notes[i], 1.4);
                if (i < notes.Count - 1) await Task.Delay(delay);
            }
        }
        catch (Exception ex)
        {
            if (run == generation) Feedback = "Не удалось проиграть аккорд. " + ex.Message;
        }
    }

    private void StopPreview()
    {
        generation++;
        if (previewing || InTheory) Feedback = "";
        if (previewing) output.Pause();
        previewing = false;
    }

    public Task ToggleCheckAsync() => ToggleAsync(CheckMode.Strings);
    public Task ToggleStrumAsync() => ToggleAsync(CheckMode.Strum);

    private async Task ToggleAsync(CheckMode next)
    {
        if (InTheory || Inspecting || !HasChord || (Timed && next == CheckMode.Strings)) return;
        if (Checking)
        {
            bool stop = mode == next;
            StopChecking();
            if (stop) return;
        }

        StopPreview();
        SetChecking(next);
        Feedback = "Открываю вход…";
        if (await input.StartAsync(false, noteFault: OnFault, onStrum: Strumming ? OnStrum : null) && mode == next)
            Feedback = Prompt();
    }

    private void OnFault(string reason)
    {
        if (!Checking) return;
        SetChecking(CheckMode.Off);
        Feedback = reason;
    }

    private void StopChecking()
    {
        if (!Checking) return;
        SetChecking(CheckMode.Off);
        input.Stop();
        Feedback = "";
    }

    private void SetChecking(CheckMode value)
    {
        step = 0;
        mode = value;
        ResetResult();
        this.RaisePropertyChanged(nameof(Checking));
        this.RaisePropertyChanged(nameof(Strumming));
        this.RaisePropertyChanged(nameof(ByString));
        this.RaisePropertyChanged(nameof(StrumText));
        this.RaisePropertyChanged(nameof(CheckText));
        this.RaisePropertyChanged(nameof(Target));
    }

    private void ResetResult()
    {
        Result = null;
        cardStart = GuitarCapture.Now;
        advanceAt = 0;
        if (!Running) timer.Stop();
    }

    private string Prompt()
    {
        if (Strumming) return "Сыграйте аккорд одним ударом и дайте струнам прозвучать полсекунды.";
        if (Target is not { } s) return "";
        return $"{s.StringIndex + 1}-я струна · {NoteSpelling.WithOctave(s.Note, s.Midi)} · " +
            (s.Fret == 0 ? "открытая" : $"лад {s.Fret}");
    }

    private void OnStrum(DetectedStrum strum)
    {
        if (!Strumming || Current is not { } chord || strum.TimeSeconds < cardStart || advanceAt > 0) return;
        if (strum.Quality != StrumQuality.Clear)
        {
            Result = null;
            Feedback = strum.Quality switch
            {
                StrumQuality.Clipped => "Перегрузка. Уменьшите усиление на входе и повторите удар.",
                StrumQuality.TooShort => "Звук оборвался. Дайте струнам прозвучать полсекунды.",
                _ => "Не удалось различить ноты. Приглушите струны и сыграйте ещё раз на чистом звуке."
            };
            return;
        }
        Result = ChordJudge.Compare(chord, strum);
        ChordChecked?.Invoke();
        Feedback = StrumFeedback.Describe(chord, Result);
        if (Result.Correct && HasNext && !Timed)
        {
            advanceAt = GuitarCapture.Now + 1.1;
            timer.Start();
        }
    }

    private void OnAttack(DetectedNote hit)
    {
        if (Target is not { } s || Current is not { } chord) return;
        if (hit.Midi != s.Midi)
        {
            string heard = hit.Midi is int midi
                ? $"Слышу {NoteSpelling.WithOctave(NoteSpelling.Name(midi, chord.Root.UseFlats), midi)}."
                : "Сыграйте одну ноту.";
            Feedback = $"{heard} Нужна {Prompt()}";
            return;
        }
        if (++step == chord.Played.Count)
        {
            ChordChecked?.Invoke();
            Advance();
            Feedback = $"{chord.Symbol} сыгран верно!  {Prompt()}";
        }
        else
        {
            this.RaisePropertyChanged(nameof(Target));
            Feedback = $"Верно!  {Prompt()}";
        }
    }

    public void Pause()
    {
        timer.Stop();
        elapsed.Stop();
        StopPreview();
        StopChecking();
        Feedback = "";
        PublishClock();
    }

    public void Dispose()
    {
        Pause();
        input.Attack -= OnAttack;
        timer.Tick -= OnTick;
        Selection.SelectionChanged -= OnSelection;
        Selection.ShowRequested -= ShowChord;
    }
}
