using System.Diagnostics;
using Gamma.Audio.Output;
using Gamma.Audio.Scheduling;
using Gamma.Audio.Synthesis;
using Gamma.Core.Audio;

namespace Gamma.Audio;

/// <summary>
/// Guitar and metronome engine with system output or optional ASIO on Windows.
/// One scheduler owns tab timing so the UI does not also pluck the same notes.
/// </summary>
public sealed partial class GuitarAudioEngine : IGuitarAudioEngine, IAudioDevices, IDisposable
{
    private readonly LiveMixer mixer = new();
    private readonly TabScheduler scheduler = new();
    private readonly object transportGate = new();
    private int[] sequence = [];
    private string[] clickIds = ["click"];
    private CancellationTokenSource? runCts;
    private int audibleIndex = -1;
    private long audibleOrdinal = -1;
    private int audibleLap;
    private int audibleRestStep;
    private bool muteExample;
    public event Action<PlaybackPulse>? Pulse;
    public void ScheduleTempo(double? bpm)
    {
        lock (transportGate) scheduler.NextLapBpm = bpm;
    }
    private int runGeneration;
    private int disposed;

    public int CurrentIndex
    {
        get
        {
            lock (transportGate)
                return audibleRestStep > 0 ? -1 : audibleIndex;
        }
    }

    public event Action<int>? IndexChanged;

    public ValueTask PauseAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Pause();
        return ValueTask.CompletedTask;
    }

    public ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StopTransport(clearVoices: true, notify: true);
        return ValueTask.CompletedTask;
    }

    public void SetMusicVolume(double volume) => mixer.MusicVolume = volume;

    public void SetClickVolume(double volume) => mixer.ClickVolume = volume;

    public void SetMetronome(bool enabled, bool eighths = false)
    {
        lock (transportGate)
        {
            scheduler.Metronome = enabled;
            scheduler.MetronomeEighths = eighths;
        }
    }

    public void SetClickSounds(IReadOnlyList<string> soundIds)
    {
        ArgumentNullException.ThrowIfNull(soundIds);
        var selected = new List<string>(soundIds.Count);
        foreach (var id in soundIds)
        {
            if (VoiceFactory.IsClickId(id) && !selected.Contains(id))
                selected.Add(id);
        }

        if (selected.Count == 0)
            selected.Add("click");

        Volatile.Write(ref clickIds, selected.ToArray());
    }

    public void Pluck(int midi, double durationSeconds)
    {
        if (!EnsureDevice()) return;
        mixer.Enqueue(VoiceFactory.Guitar(midi, Now + 0.01d, durationSeconds, SampleRate, ClockOrigin));
    }

    public void Click(bool accent)
    {
        bool enabled;
        lock (transportGate)
            enabled = scheduler.Metronome;

        if (!enabled)
            return;

        if (!EnsureDevice()) return;
        EnqueueClicks(Now + 0.01d, accent);
    }

    public void PreviewClick(string soundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(soundId);
        if (!VoiceFactory.IsClickId(soundId))
            return;

        if (!EnsureDevice()) return;
        foreach (var voice in VoiceFactory.Clicks([soundId], Now + 0.01d, accent: true, SampleRate, ClockOrigin))
            mixer.Enqueue(voice);
    }

    public void PreviewMetronome()
    {
        if (!EnsureDevice()) return;
        EnqueueClicks(Now + 0.01d, accent: false);
    }

    public void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(midiNotes);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) == 1, this);
        CancellationToken token;
        int generation;
        lock (transportGate)
        {
            CancelRunLocked();
            if (!resume || midiNotes.Count == 0)
                audibleIndex = -1;
            generation = Volatile.Read(ref runGeneration);
            Volatile.Write(ref sequence, midiNotes.Count == 0 ? [] : midiNotes.ToArray());
            scheduler.Bpm = bpm;
            scheduler.Ramp = options.Ramp;
            scheduler.Loop = loop;
            if (midiNotes.Count == 0)
            {
                scheduler.Stop();
                return;
            }

            muteExample = options.MuteExample;
            if (!resume)
            {
                audibleOrdinal = -1;
                audibleLap = audibleRestStep = 0;
            }
            var now = Now;
            var beat = scheduler.StepSeconds * 2;
            int beats = resume ? 0 : options.CountInBeats;
            for (int i = 0; i < beats; i++)
                EnqueueClicks(now + TabScheduler.LeadInSeconds + beat * i, i == 0);
            scheduler.Begin(now + beat * beats, resume);
            var cts = new CancellationTokenSource();
            runCts = cts;
            token = cts.Token;
        }

        _ = Task.Run(() => RunAsync(token, generation), token);
    }

    public void SetTempo(double bpm)
    {
        lock (transportGate)
            scheduler.Bpm = bpm;
    }

    public void SetLoop(bool loop, int pauseBars = 0)
    {
        lock (transportGate)
        {
            scheduler.Loop = loop;
            scheduler.PauseBars = pauseBars;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
            return;

        StopTransport(clearVoices: true, notify: false);
        lock (deviceGate)
        {
            CloseOutput();
            inputStream?.Dispose();
            inputStream = null;
        }
    }

    private void Pause()
    {
        lock (transportGate)
        {
            scheduler.PauseAt(audibleIndex, audibleOrdinal, audibleLap, audibleRestStep);
            CancelRunLocked();
            mixer.Clear();
        }
    }

    private async Task RunAsync(CancellationToken token, int generation)
    {
        var batch = new List<ScheduledHit>(8);
        var pending = new Queue<ScheduledHit>();
        try
        {
            if (Pump(generation, batch, pending))
                return;

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                if (Pump(generation, batch, pending))
                    return;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private bool Pump(int generation, List<ScheduledHit> batch, Queue<ScheduledHit> pending)
    {
        lock (transportGate)
        {
            if (generation != runGeneration)
                return true;

            var now = Now;
            batch.Clear();
            scheduler.Collect(now, sequence, batch);
            foreach (var hit in batch)
            {
                var duration = Math.Min(30d / hit.Bpm * 1.6d, 0.9d);
                if (OutputAvailable && !muteExample && !hit.IsRest)
                    mixer.Enqueue(VoiceFactory.Guitar(hit.Midi, hit.TimeSeconds, duration, SampleRate, ClockOrigin));
                if (hit.Click)
                    EnqueueClicks(hit.TimeSeconds, hit.Accent);
                pending.Enqueue(hit);
            }

            // Audio is queued ahead of the device clock. Advance the cursor only as it plays.
            while (pending.TryPeek(out var hit) && hit.TimeSeconds <= now)
            {
                pending.Dequeue();
                audibleIndex = hit.Index;
                audibleOrdinal = hit.Ordinal;
                audibleLap = hit.Lap;
                audibleRestStep = hit.RestStep;
                var timestamp = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency + hit.TimeSeconds - now;
                Pulse?.Invoke(new(generation, hit.Ordinal, hit.Lap, hit.IsRest ? -1 : audibleIndex,
                    (long)Math.Round((hit.TimeSeconds - ClockOrigin) * SampleRate), timestamp, hit.Bpm, OutputAvailable));
                if (!hit.IsRest) RaiseIndex(audibleIndex);
                if (generation != runGeneration)
                    return true;
            }

            if (!scheduler.Completed || now < scheduler.NextTime)
                return false;
            audibleIndex = -1;
            RaiseIndex(-1);
            return true;
        }
    }

    private void EnqueueClicks(double timeSeconds, bool accent)
    {
        if (!OutputAvailable) return;
        var ids = Volatile.Read(ref clickIds);
        foreach (var voice in VoiceFactory.Clicks(ids, timeSeconds, accent, SampleRate, ClockOrigin))
            mixer.Enqueue(voice);
    }

    private void StopTransport(bool clearVoices, bool notify)
    {
        lock (transportGate)
        {
            CancelRunLocked();
            scheduler.Stop();
            audibleIndex = -1;
            if (clearVoices)
                mixer.Clear();
        }
        if (notify)
            RaiseIndex(-1);
    }

    private void CancelRunLocked()
    {
        Interlocked.Increment(ref runGeneration);
        runCts?.Cancel();
        runCts?.Dispose();
        runCts = null;
    }

    private void RaiseIndex(int index) => IndexChanged?.Invoke(index);
}
