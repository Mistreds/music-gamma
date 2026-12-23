using Gamma.Audio.Output;
using Gamma.Core.Audio;

namespace Gamma.Desktop.Services;

/// <summary>
/// Desktop playback seam. Sequence timing lives in <see cref="IGuitarAudioEngine"/>;
/// the player bar supplies MIDI and listens for the current index.
/// </summary>
public interface ITabPlayback : IRhythmPlayback
{
    bool OutputAvailable { get; }
    IAudioDevices? Devices => null;
    event Action<int>? IndexChanged;
    event Action<PlaybackPulse>? Pulse;
    void ScheduleTempo(double? bpm);

    ValueTask PlaySessionAsync(CancellationToken cancellationToken = default);

    ValueTask StopSessionAsync(CancellationToken cancellationToken = default);

    void Pause();

    void Pluck(int midi, double durationSeconds);

    void Click(bool accent);

    void SetMusicVolume(double volume);

    void SetClickVolume(double volume);

    void SetMetronome(bool enabled, bool eighths = false);

    void SetClickSounds(IReadOnlyList<string> soundIds);

    void PreviewClick(string soundId);

    void PreviewMetronome();

    void BeginSequence(IReadOnlyList<int> midiNotes, double bpm, bool loop, bool resume, PlaybackOptions options = default);

    void SetTempo(double bpm);

    void SetLoop(bool loop, int pauseBars = 0);
}
