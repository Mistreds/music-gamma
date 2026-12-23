using Gamma.Audio.Output;
using Gamma.Core.Audio;
using Gamma.Core.Training;

namespace Gamma.Desktop.Services;

public sealed class GuitarPlaybackAdapter : ITabPlayback, IDisposable
{
    private readonly IGuitarAudioEngine engine;

    public GuitarPlaybackAdapter(IGuitarAudioEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        this.engine = engine;
        engine.IndexChanged += OnIndexChanged;
    }

    public event Action<int>? IndexChanged;
    public event Action<PlaybackPulse>? Pulse
    {
        add => engine.Pulse += value;
        remove => engine.Pulse -= value;
    }
    public void ScheduleTempo(double? bpm) => engine.ScheduleTempo(bpm);
    public bool OutputAvailable => engine.OutputAvailable;
    public IAudioDevices? Devices => engine as IAudioDevices;
    public RhythmClock RhythmClock => engine.RhythmClock;
    public void BeginRhythm(RhythmPlan plan, bool example, bool metronome, double? resumeSeconds) =>
        engine.BeginRhythm(plan, example, metronome, resumeSeconds);

    public ValueTask PlaySessionAsync(CancellationToken cancellationToken = default) =>
        engine.StartAsync(cancellationToken);

    public ValueTask StopSessionAsync(CancellationToken cancellationToken = default) =>
        engine.StopAsync(cancellationToken);

    public void Pause()
    {
        var pending = engine.PauseAsync();
        if (!pending.IsCompletedSuccessfully)
            pending.AsTask().GetAwaiter().GetResult();
    }

    public void Pluck(int midi, double durationSeconds) => engine.Pluck(midi, durationSeconds);

    public void Click(bool accent) => engine.Click(accent);

    public void SetMusicVolume(double volume) => engine.SetMusicVolume(volume);

    public void SetClickVolume(double volume) => engine.SetClickVolume(volume);

    public void SetMetronome(bool enabled, bool eighths = false) => engine.SetMetronome(enabled, eighths);

    public void SetClickSounds(IReadOnlyList<string> soundIds) => engine.SetClickSounds(soundIds);

    public void PreviewClick(string soundId) => engine.PreviewClick(soundId);

    public void PreviewMetronome() => engine.PreviewMetronome();

    public void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default) =>
        engine.BeginSequence(midiNotes, bpm, loop, resume, options);

    public void SetTempo(double bpm) => engine.SetTempo(bpm);

    public void SetLoop(bool loop, int pauseBars = 0) => engine.SetLoop(loop, pauseBars);

    public void Dispose()
    {
        engine.IndexChanged -= OnIndexChanged;
        if (engine is IDisposable disposable)
            disposable.Dispose();
    }

    private void OnIndexChanged(int index) => IndexChanged?.Invoke(index);
}

public sealed class SilentTabPlayback : ITabPlayback
{
    public event Action<PlaybackPulse>? Pulse { add { } remove { } }
    public void ScheduleTempo(double? bpm) { }
    public bool OutputAvailable => false;
    public RhythmClock RhythmClock => default;
    public void BeginRhythm(RhythmPlan plan, bool example, bool metronome, double? resumeSeconds) { }

    public event Action<int>? IndexChanged
    {
        add { }
        remove { }
    }

    public ValueTask PlaySessionAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public ValueTask StopSessionAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    public void Pause()
    {
    }

    public void Pluck(int midi, double durationSeconds)
    {
    }

    public void Click(bool accent)
    {
    }

    public void SetMusicVolume(double volume)
    {
    }

    public void SetClickVolume(double volume)
    {
    }

    public void SetMetronome(bool enabled, bool eighths = false)
    {
    }

    public void SetClickSounds(IReadOnlyList<string> soundIds)
    {
    }

    public void PreviewClick(string soundId)
    {
    }

    public void PreviewMetronome()
    {
    }

    public void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default)
    {
    }

    public void SetTempo(double bpm)
    {
    }

    public void SetLoop(bool loop, int pauseBars = 0)
    {
    }
}
