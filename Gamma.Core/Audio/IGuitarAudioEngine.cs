namespace Gamma.Core.Audio;

/// <summary>
/// Guitar pluck, metronome clicks, and the eighth-note scheduler.
/// <see cref="StartAsync"/> opens the output device. <see cref="BeginSequence"/> is the only note clock.
/// </summary>
public interface IGuitarAudioEngine : IRhythmPlayback
{
    /// <summary>True after the PCM device accepted a stream. False when playback stays silent.</summary>
    bool OutputAvailable { get; }

    int CurrentIndex { get; }

    event Action<int>? IndexChanged;
    event Action<PlaybackPulse>? Pulse;
    void ScheduleTempo(double? bpm);

    ValueTask StartAsync(CancellationToken cancellationToken = default);

    ValueTask PauseAsync(CancellationToken cancellationToken = default);

    ValueTask StopAsync(CancellationToken cancellationToken = default);

    void SetMusicVolume(double volume);

    void SetClickVolume(double volume);

    void SetMetronome(bool enabled, bool eighths = false);

    void SetClickSounds(IReadOnlyList<string> soundIds);

    void Pluck(int midi, double durationSeconds);

    void Click(bool accent);

    void PreviewClick(string soundId);

    void PreviewMetronome();

    void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default);

    void SetTempo(double bpm);

    void SetLoop(bool loop, int pauseBars = 0);
}
