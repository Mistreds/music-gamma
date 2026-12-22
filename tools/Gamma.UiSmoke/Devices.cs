using Gamma.Audio.Input;
using Gamma.Core.Audio;
using Gamma.Desktop.Services;

internal sealed class TestInput : IGuitarCapture
{
    public event Action<double>? Level;
    public event Action<double>? Impulse;
    public event Action<DetectedNote>? Attack;
    public event Action<string>? Fault;
    public bool Released { get; private set; }

    public void Start(string name, int inputChannel) => Level?.Invoke(.1);
    public void Dispose() => Released = true;
    public void Disconnect() => Fault?.Invoke("Прерван поток с аудиоустройства.");
    public void Hit(int note, double time)
    {
        Impulse?.Invoke(time);
        Attack?.Invoke(new(time, note, .95));
    }
}

internal sealed class TestOutput : ITabPlayback
{
    public event Action<int>? IndexChanged;
    public event Action<PlaybackPulse>? Pulse;
    public PlaybackOptions Options { get; private set; }
    public void ScheduleTempo(double? bpm) { }

    public void Tick(int i, double time)
    {
        Pulse?.Invoke(new(1, i, 0, i, i * 12000, time, 120, true));
        IndexChanged?.Invoke(i);
    }

    public void Finish() => IndexChanged?.Invoke(-1);
    public ValueTask PlaySessionAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    public ValueTask StopSessionAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    public void Pause() { }
    public void Pluck(int midi, double durationSeconds) { }
    public void Click(bool accent) { }
    public void SetMusicVolume(double volume) { }
    public void SetMetronome(bool enabled) { }
    public void SetClickSounds(IReadOnlyList<string> soundIds) { }
    public void PreviewClick(string soundId) { }
    public void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default) =>
        Options = options;
    public void SetTempo(double bpm) { }
    public void SetLoop(bool loop) { }
}
