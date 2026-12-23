using System.Diagnostics;
using Avalonia.Threading;
using Gamma.Core.Audio;
using Gamma.Core.Primitives;
using Gamma.Core.Training;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class PlayerBarViewModel
{
    private readonly Queue<PlaybackPulse> awaiting = new();
    private readonly List<StepResult> marks = [];
    private readonly Stopwatch elapsed = new();
    private readonly DispatcherTimer evaluation = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private AttemptEvaluator evaluator = new();
    private int modeIndex, lastLap, roundBpm;
    private bool ending, started, incomplete, betweenPasses;
    private string feedback = "";
    private int studyIndex;
    private readonly TempoPolicy tempo = new();
    private int targetBpm = 120;
    private bool automatic;
    private int? queuedTempo;
    private bool rampEnabled;
    private int rampBars = 4, rampIncrement = 5, rampBpm;
    private double playedSeconds;
    private TempoRamp? activeRamp;
    public bool CanChangeBpm => !Guided && activeRamp == null && !Study;
    public double LiveBpm
    {
        get => activeRamp == null ? Bpm : rampBpm;
        set { if (CanChangeBpm) Bpm = value; }
    }

    public string TempoNotice => queuedTempo is int pending ? $"Далее {pending} BPM" :
        activeRamp != null ? $"+{activeRamp.Increment} до {activeRamp.Limit} BPM" :
        RampEnabled ? $"Автотемп +{RampIncrement}" : "Автотемп";
    public string RampHint => started
        ? "Новые настройки ускорения применятся при следующем запуске с начала."
        : Bpm >= TargetBpm ? "Стартовый темп уже достиг цели. Ускорения не будет."
        : Guided ? "Каждое задание начинается со своего стартового темпа."
        : $"Старт с {(int)Bpm} BPM. Для длинной тренировки включите повтор.";
    public bool RampEnabled
    {
        get => rampEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref rampEnabled, value);
            if (value) AutoTempo = false;
            this.RaisePropertyChanged(nameof(TempoNotice));
        }
    }
    public int RampBars
    {
        get => rampBars;
        set => this.RaiseAndSetIfChanged(ref rampBars, Math.Clamp(value, 1, 128));
    }
    public int RampIncrement
    {
        get => rampIncrement;
        set
        {
            this.RaiseAndSetIfChanged(ref rampIncrement, Math.Clamp(value, 1, 112));
            this.RaisePropertyChanged(nameof(TempoNotice));
        }
    }

    private void SetRamp(TempoRamp? ramp)
    {
        activeRamp = ramp;
        rampBpm = (int)Bpm;
        this.RaisePropertyChanged(nameof(LiveBpm));
        this.RaisePropertyChanged(nameof(CanChangeBpm));
        this.RaisePropertyChanged(nameof(TempoNotice));
        this.RaisePropertyChanged(nameof(TempoText));
        this.RaisePropertyChanged(nameof(RampHint));
    }

    public bool AutoTempo
    {
        get => automatic;
        set
        {
            this.RaiseAndSetIfChanged(ref automatic, value);
            if (value) RampEnabled = false;
            if (!automatic) CancelTempo();
        }
    }

    public int TargetBpm
    {
        get => targetBpm;
        set
        {
            this.RaiseAndSetIfChanged(ref targetBpm, Math.Clamp(value, 48, 160));
            this.RaisePropertyChanged(nameof(RampHint));
            CancelTempo();
        }
    }

    private void CancelTempo()
    {
        tempo.Reset();
        if (queuedTempo is null) return;
        queuedTempo = null;
        playback.ScheduleTempo(null);
        this.RaisePropertyChanged(nameof(TempoNotice));
    }

    public event Action? Started;
    public event Action? SessionFinished;
    public event Action<RoundResult>? RoundFinished;
    public event Action<StepResult>? StepScored;
    public event Action? ClearScores;
    public IReadOnlyList<string> Modes { get; } = ["Самостоятельно", "Разбор", "Игра в темпе"];
    public PracticeMode Mode => (PracticeMode)ModeIndex;
    public bool Checking => Mode != PracticeMode.Independent;
    public bool Timed => Mode == PracticeMode.Timed;
    public bool Study => Mode == PracticeMode.Study;
    public bool NeedsInput { get; private set; }
    public string Feedback { get => feedback; private set => this.RaiseAndSetIfChanged(ref feedback, value); }

    public int ModeIndex
    {
        get => modeIndex;
        set
        {
            if (value is < 0 or > 2 || value == modeIndex) return;
            _ = StopAsync();
            this.RaiseAndSetIfChanged(ref modeIndex, value);
            this.RaisePropertyChanged(nameof(Checking));
            this.RaisePropertyChanged(nameof(Study));
            this.RaisePropertyChanged(nameof(CanSetPause));
            this.RaisePropertyChanged(nameof(Timed));
            this.RaisePropertyChanged(nameof(CanChangeBpm));
            ClearScores?.Invoke();
            SetInputError(false);
            Feedback = Study ? "Сыграйте подсвеченную ноту. Для повтора нужна новая атака." :
                Timed ? "Четыре щелчка до старта. Слушайте в наушниках." : "";
        }
    }

    private void SetInputError(bool error)
    {
        NeedsInput = error;
        this.RaisePropertyChanged(nameof(NeedsInput));
    }

    private void OnFault(string reason)
    {
        Pause();
        incomplete = true;
        SetInputError(true);
        Feedback = reason + " Проверьте вход или выберите «Самостоятельно».";
    }

    private void BeginPractice(bool resume)
    {
        SetInputError(false);
        if (!resume || !started)
        {
            Started?.Invoke();
            ClearScores?.Invoke();
            elapsed.Reset();
            evaluator = new();
            if (!resume) studyIndex = lastLap = 0;
            marks.Clear();
            incomplete = resume;
            roundBpm = (int)Bpm;
            playedSeconds = 0;
            started = true;
            SetRamp(!Study && RampEnabled && TargetBpm > Bpm ? new((int)Bpm, RampBars, RampIncrement, TargetBpm) : null);
        }
        ending = false;
        if (Study)
        {
            elapsed.Start();
            CurrentIndex = studyIndex;
            Feedback = "Играйте в своём темпе. Для каждой ноты заново ударьте по струне.";
            return;
        }
        if (Timed)
        {
            evaluation.Start();
            Feedback = resume ? "Продолжаем" : "Отсчёт · 4 доли";
        }
        else Feedback = "";
        playback.BeginSequence(notes.Select(n => n.Midi).ToArray(), LiveBpm, Loop, resume,
            new(Timed, Timed ? 4 : 0, activeRamp));
    }

    private void OnPulse(PlaybackPulse pulse)
    {
        var run = Volatile.Read(ref generation);
        UiThread.Run(() =>
        {
            if (run != generation || !IsPlaying || Study) return;
            if (pulse.Index == -1)
            {
                if (betweenPasses) return;
                betweenPasses = true;
                CurrentIndex = -1;
                elapsed.Stop();
                if (!Timed) PublishRound(true);
                return;
            }
            if ((uint)pulse.Index >= (uint)notes.Length) return;
            if (!betweenPasses && pulse.Lap != lastLap && !Timed) PublishRound(true);
            betweenPasses = false;
            lastLap = pulse.Lap;
            if (!Timed) CountNote(pulse);
            if (activeRamp != null && rampBpm != (int)pulse.Bpm)
            {
                rampBpm = (int)pulse.Bpm;
                this.RaisePropertyChanged(nameof(LiveBpm));
                this.RaisePropertyChanged(nameof(TempoText));
            }
            if (queuedTempo == (int)pulse.Bpm)
            {
                queuedTempo = null;
                this.RaiseAndSetIfChanged(ref bpm, pulse.Bpm, nameof(Bpm));
                this.RaisePropertyChanged(nameof(LiveBpm));
                this.RaisePropertyChanged(nameof(TempoText));
                this.RaisePropertyChanged(nameof(TempoNotice));
            }
            elapsed.Start();
            if (Timed)
            {
                if (pulse.Ordinal == 0) Feedback = "Играйте под метроном";
                awaiting.Enqueue(pulse);
            }
            else if (!pulse.HasOutput) Feedback = "Аудиовыход недоступен. Следите за подсветкой.";
        });
    }

    private void OnAttack(DetectedNote hit)
    {
        if (!IsPlaying || !Checking) return;
        if (Timed)
        {
            evaluator.Add(hit, input.Delay);
            return;
        }
        if (hit.Midi is not int midi)
        {
            Feedback = "Не удалось оценить. Сыграйте ноту ещё раз.";
            return;
        }
        var target = notes[studyIndex];
        var result = evaluator.Study(studyIndex, target.Midi, hit);
        if (result == null)
        {
            string heard = NoteSpelling.WithOctave(NoteSpelling.Name(midi, false), midi);
            Feedback = $"Прозвучала {heard}. Нужна {target.Pitch} · лад {target.Fret} · палец {target.FingerText}";
            StepScored?.Invoke(new(studyIndex, target.Midi, midi, null, false));
            return;
        }
        marks.Add(result);
        StepScored?.Invoke(result);
        studyIndex++;
        if (studyIndex >= notes.Length)
        {
            PublishRound(true);
            if (!Loop) { Complete(); return; }
            studyIndex = 0;
            elapsed.Restart();
        }
        else Feedback = $"Верно с первой попытки · {marks.Count(s => s.Pitch)} из {marks.Count}";
        CurrentIndex = studyIndex;
    }

    // The timer only waits for delayed input. Pulse timestamps come from the audio scheduler.
    private void EvaluatePending(object? sender, EventArgs args)
    {
        while (awaiting.TryPeek(out var pulse) &&
               Gamma.Audio.Input.GuitarCapture.Now >= pulse.TimeSeconds + 15 / pulse.Bpm + input.Delay / 1000d + .12)
        {
            awaiting.Dequeue();
            var target = notes[pulse.Index];
            // A rest between passes must not extend the last note's scoring window.
            var adjacent = awaiting.TryPeek(out var next) && next.Ordinal == pulse.Ordinal + 1;
            var result = evaluator.Timed(pulse, target.Midi, adjacent ? next.TimeSeconds : null);
            CountNote(pulse);
            marks.Add(result);
            StepScored?.Invoke(result);
            string message = result.Unrated ? "Не удалось оценить" :
                result.Missed ? $"Пропуск {target.Pitch}" :
                result.Played is int played && !result.Pitch
                    ? $"Ожидалась {target.Pitch}, прозвучала {NoteSpelling.WithOctave(NoteSpelling.Name(played, false), played)}" :
                !result.OnBeat ? result.DeltaMs < 0 ? "Рано" : "Поздно" : "Верно";
            Feedback = message + $" · ноты {marks.Count(s => s.Pitch)} · ритм {marks.Count(s => s.OnBeat)} из {marks.Count(s => !s.Unrated)}";
            if (pulse.Index + 1 == notes.Length)
            {
                PublishRound(marks.Count == notes.Length);
                if (Loop && !betweenPasses) elapsed.Restart();
            }
        }
        if (ending && awaiting.Count == 0) Complete();
    }

    private void CountNote(PlaybackPulse pulse)
    {
        if (pulse.Index == 0)
        {
            roundBpm = (int)pulse.Bpm;
            playedSeconds = 0;
        }
        if (Timed && activeRamp == null && roundBpm != (int)pulse.Bpm) incomplete = true;
        playedSeconds += 30d / pulse.Bpm;
    }

    private void PublishRound(bool full)
    {
        if (!started || (Checking && marks.Count == 0 && full)) return;
        // Use the effective tempo over the whole passage, not the fastest final bar.
        if (activeRamp != null && full && !incomplete && playedSeconds > 0)
            roundBpm = Math.Clamp((int)Math.Round(notes.Length * 30d / playedSeconds), roundBpm, activeRamp.Limit);
        var seconds = elapsed.Elapsed.TotalSeconds;
        if (full && !Study && !incomplete)
            seconds = activeRamp == null ? notes.Length * 30d / roundBpm : playedSeconds;
        var result = new RoundResult(Mode, roundBpm, seconds, full && !incomplete, marks.ToArray());
        if (Timed)
            Feedback = $"Ноты {result.Correct}/{result.Rated} · ритм {result.InTime}/{result.Rated} · " +
                $"лишних {result.Extras} · без оценки {result.Steps.Length - result.Rated}";
        else if (Study)
            Feedback = $"С первой попытки {result.Correct}/{result.Rated} · исправлений {marks.Sum(s => s.Corrections)}";
        else Feedback = full ? $"Пройдено · {roundBpm} BPM" : "Занятие остановлено";
        marks.Clear();
        incomplete = false;
        elapsed.Reset();
        RoundFinished?.Invoke(result);
        if (Timed && Loop && AutoTempo && activeRamp == null && !ending && queuedTempo == null && result.Bpm == (int)Bpm &&
            tempo.Next(result, TargetBpm) is int next)
        {
            queuedTempo = next;
            playback.ScheduleTempo(next);
            this.RaisePropertyChanged(nameof(TempoNotice));
        }
    }

    private void SuspendPractice()
    {
        CancelTempo();
        elapsed.Stop();
        evaluation.Stop();
        if (Checking) input.Stop();
        if (awaiting.Count > 0) incomplete = true;
        awaiting.Clear();
        if (Timed) evaluator = new();
    }

    private void EndPractice()
    {
        SuspendPractice();
        if (started && (marks.Count > 0 || elapsed.Elapsed.TotalSeconds > .05)) PublishRound(false);
        started = ending = betweenPasses = false;
        SetRamp(null);
        elapsed.Reset();
    }

    private void Complete()
    {
        if (!Checking && !betweenPasses) PublishRound(true);
        EndPractice();
        SetStatus(PlayerStatus.Idle);
        CurrentIndex = -1;
        SessionFinished?.Invoke();
    }
}
