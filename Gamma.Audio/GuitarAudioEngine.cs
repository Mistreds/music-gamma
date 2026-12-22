using System.Diagnostics;
using Gamma.Audio.Output;
using Gamma.Audio.Scheduling;
using Gamma.Audio.Synthesis;
using Gamma.Core.Audio;

namespace Gamma.Audio;

/// <summary>
/// Cross-platform guitar and metronome engine. SoundFlow's MiniAudio backend plays PCM on Windows and Linux.
/// One scheduler owns tab timing so the UI does not also pluck the same notes.
/// </summary>
public sealed partial class GuitarAudioEngine : IGuitarAudioEngine, IDisposable
{
    private readonly LiveMixer mixer = new();
    private readonly TabScheduler scheduler = new();
    private readonly object transportGate = new();
    private readonly object deviceGate = new();
    private readonly Stopwatch fallback = Stopwatch.StartNew();
    private readonly ManualResetEventSlim deviceReady = new(false);
    private int[] sequence = [];
    private string[] clickIds = ["click"];
    private CancellationTokenSource? runCts;
    private MiniAudioOutput? output;
    private double deviceOriginSeconds;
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
    private int outputState;
    private int deviceInitStarted;
    private int disposed;

    public bool OutputAvailable => Volatile.Read(ref outputState) == 1;

    public int CurrentIndex
    {
        get
        {
            lock (transportGate)
                return audibleRestStep > 0 ? -1 : audibleIndex;
        }
    }

    public event Action<int>? IndexChanged;

    public async ValueTask StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Volatile.Read(ref outputState) != 0)
            return;

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureDevice();
        }, cancellationToken).ConfigureAwait(false);
    }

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
        EnsureDevice();
        mixer.Enqueue(VoiceFactory.Guitar(midi, Now + 0.01d, durationSeconds, LiveMixer.SampleRate, ClockOrigin));
    }

    public void Click(bool accent)
    {
        bool enabled;
        lock (transportGate)
            enabled = scheduler.Metronome;

        if (!enabled)
            return;

        EnsureDevice();
        EnqueueClicks(Now + 0.01d, accent);
    }

    public void PreviewClick(string soundId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(soundId);
        if (!VoiceFactory.IsClickId(soundId))
            return;

        EnsureDevice();
        foreach (var voice in VoiceFactory.Clicks([soundId], Now + 0.01d, accent: true, LiveMixer.SampleRate, ClockOrigin))
            mixer.Enqueue(voice);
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
        if (Volatile.Read(ref deviceInitStarted) == 1)
            deviceReady.Wait(TimeSpan.FromMilliseconds(250));
        lock (deviceGate)
        {
            output?.Dispose();
            output = null;
        }

        deviceReady.Dispose();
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
            var duration = Math.Min(scheduler.StepSeconds * 1.6d, 0.9d);
            foreach (var hit in batch)
            {
                if (!muteExample && !hit.IsRest)
                    mixer.Enqueue(VoiceFactory.Guitar(hit.Midi, hit.TimeSeconds, duration, LiveMixer.SampleRate, ClockOrigin));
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
                    (long)Math.Round((hit.TimeSeconds - ClockOrigin) * LiveMixer.SampleRate), timestamp, hit.Bpm, OutputAvailable));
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
        var ids = Volatile.Read(ref clickIds);
        foreach (var voice in VoiceFactory.Clicks(ids, timeSeconds, accent, LiveMixer.SampleRate, ClockOrigin))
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

    private void EnsureDevice()
    {
        if (Volatile.Read(ref outputState) != 0 || Volatile.Read(ref disposed) == 1)
            return;

        if (Interlocked.CompareExchange(ref deviceInitStarted, 1, 0) == 0)
        {
            var thread = new Thread(InitializeDevice)
            {
                IsBackground = true,
                Name = "GammaAudioInit",
            };
            thread.Start();
        }

        deviceReady.Wait(TimeSpan.FromSeconds(2));
    }

    private void InitializeDevice()
    {
        MiniAudioOutput? device = null;
        try
        {
            device = MiniAudioOutput.Start(mixer);
            lock (deviceGate)
            {
                if (Volatile.Read(ref disposed) == 1)
                {
                    device.Dispose();
                    device = null;
                    Volatile.Write(ref outputState, -1);
                    return;
                }

                mixer.Clear();
                deviceOriginSeconds = fallback.Elapsed.TotalSeconds;
                output = device;
                device = null;
                Volatile.Write(ref outputState, 1);
            }
        }
        catch (Exception)
        {
            device?.Dispose();
            if (Volatile.Read(ref outputState) == 0)
                Volatile.Write(ref outputState, -1);
        }
        finally
        {
            try
            {
                deviceReady.Set();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private double ClockOrigin => Volatile.Read(ref outputState) == 1 ? deviceOriginSeconds : 0d;

    private double Now =>
        Volatile.Read(ref outputState) == 1
            ? deviceOriginSeconds + (mixer.Rendered / (double)LiveMixer.SampleRate)
            : fallback.Elapsed.TotalSeconds;

    private void RaiseIndex(int index) => IndexChanged?.Invoke(index);
}
