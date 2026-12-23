using Gamma.Audio.Input;
using Gamma.Audio.Output;
using Gamma.Core.Audio;
using Gamma.Core.Training;
using Gamma.Desktop.Services;

internal sealed class TestInput : IGuitarCapture
{
    public string Info => "";
    public event Action<double>? Strike;
    public event Action<double>? Level;
    public event Action<double>? Impulse;
    public event Action<DetectedNote>? Attack;
    public event Action<DetectedStrum>? Strum;
    public void PlayChord(DetectedStrum chord) => Strum?.Invoke(chord);
    public event Action<string>? Fault;
    public bool Released { get; private set; }

    public void Start(string name, int inputChannel) => Level?.Invoke(.1);
    public void Dispose() => Released = true;
    public void Disconnect() => Fault?.Invoke("Прерван поток с аудиоустройства.");
    public void Hit(int note, double time)
    {
        Strike?.Invoke(time);
        Impulse?.Invoke(time);
        Attack?.Invoke(new(time, note, .95));
    }
}

internal sealed class TestOutput : ITabPlayback, IAudioDevices
{
    public IAudioDevices Devices => this;
    public string[] AsioDrivers() => ["Test ASIO", "Unavailable"];
    public AsioChannels GetChannels(string driver) => driver == "Test ASIO"
        ? new(["Input"], ["Left", "Right", "Monitor L", "Monitor R"])
        : throw new InvalidOperationException("Драйвер занят.");
    public IGuitarCapture CreateCapture(bool asio) => new TestInput();
    public AsioOutput? Selected { get; private set; }
    public Task SelectOutputAsync(AsioOutput? selection)
    {
        Selected = selection;
        return Task.CompletedTask;
    }
    public string OutputInfo => Selected?.Driver ?? "Системный выход";
    public event Action<string>? OutputFault;
    public void DisconnectOutput() => OutputFault?.Invoke("Выход отключён.");
    public event Action<int>? IndexChanged;
    public event Action<PlaybackPulse>? Pulse;
    public PlaybackOptions Options { get; private set; }
    public RhythmClock RhythmClock { get; set; }
    public bool OutputAvailable { get; set; } = true;
    public bool RhythmExample { get; private set; }
    public void BeginRhythm(RhythmPlan plan, bool example, bool metronome, double? resumeSeconds)
    {
        RhythmExample = example;
        RhythmClock = new(resumeSeconds ?? -plan.BarTicks * plan.TickSeconds, GuitarCapture.Now);
    }
    public void ScheduleTempo(double? bpm) { }

    public void Tick(int i, double time, double bpm = 120)
    {
        Pulse?.Invoke(new(1, i, 0, i, (long)(i * 48000 * 30 / bpm), time, bpm, true));
        IndexChanged?.Invoke(i);
    }

    public void Finish() => IndexChanged?.Invoke(-1);
    public ValueTask PlaySessionAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    public ValueTask StopSessionAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    public void Pause() { }
    public List<int> Plucked { get; } = [];
    public void Pluck(int midi, double durationSeconds) => Plucked.Add(midi);
    public void Click(bool accent) { }
    public double MusicVolume { get; private set; }
    public double ClickVolume { get; private set; }
    public double? PreviewVolume { get; private set; }
    public void SetMusicVolume(double volume) => MusicVolume = volume;
    public void SetClickVolume(double volume) => ClickVolume = volume;
    public (bool Enabled, bool Eighths) Metronome { get; private set; }
    public void SetMetronome(bool enabled, bool eighths = false) => Metronome = (enabled, eighths);
    public void SetClickSounds(IReadOnlyList<string> soundIds) { }
    public void PreviewClick(string soundId) { }
    public void PreviewMetronome() => PreviewVolume = ClickVolume;
    public IReadOnlyList<int> Sequence { get; private set; } = [];
    public void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default)
    {
        Sequence = midiNotes;
        Options = options;
    }
    public void SetTempo(double bpm) { }
    public int PauseBars { get; private set; }
    public void SetLoop(bool loop, int pauseBars = 0) => PauseBars = pauseBars;
    public void Rest() => Pulse?.Invoke(new(1, 24, 0, -1, 24 * 12000, GuitarCapture.Now, 120, true));
}
