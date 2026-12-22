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
    public string TempoNotice => queuedTempo is int pending ? $"Далее {pending} BPM" : "Автотемп";
    public bool AutoTempo
    {
        get => automatic;
        set
        {
            this.RaiseAndSetIfChanged(ref automatic, value);
            if (!automatic) CancelTempo();
        }
    }

    public int TargetBpm
    {
        get => targetBpm;
        set
        {
            this.RaiseAndSetIfChanged(ref targetBpm, Math.Clamp(value, 48, 160));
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
        }
        started = true;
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
        playback.BeginSequence(notes.Select(n => n.Midi).ToArray(), Bpm, Loop, resume,
            new(Timed, Timed ? 4 : 0));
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
            if (pulse.Index == 0 && !Timed) roundBpm = (int)pulse.Bpm;
            if (queuedTempo == (int)pulse.Bpm)
            {
                queuedTempo = null;
                this.RaiseAndSetIfChanged(ref bpm, pulse.Bpm, nameof(Bpm));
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
            var result = evaluator.Timed(pulse, target.Midi, awaiting.TryPeek(out var next) ? next.TimeSeconds : null);
            if (pulse.Index == 0) roundBpm = (int)pulse.Bpm;
            if (roundBpm != (int)pulse.Bpm) incomplete = true;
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

    private void PublishRound(bool full)
    {
        if (!started || (Checking && marks.Count == 0 && full)) return;
        var seconds = full && !Study && !incomplete ? notes.Length * 30d / roundBpm : elapsed.Elapsed.TotalSeconds;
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
        if (Timed && Loop && AutoTempo && !ending && queuedTempo == null && result.Bpm == (int)Bpm &&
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
        elapsed.Reset();
    }

    private void Complete()
    {
        if (!Checking && !betweenPasses) PublishRound(true);
        EndPractice();
        SetStatus(PlayerStatus.Idle);
        CurrentIndex = -1;
    }
}
