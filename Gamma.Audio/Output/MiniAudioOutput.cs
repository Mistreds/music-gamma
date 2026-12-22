using Gamma.Audio.Synthesis;
using SoundFlow.Abstracts;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Devices;
using SoundFlow.Structs;

namespace Gamma.Audio.Output;

internal sealed class MiniAudioOutput : IDisposable
{
    private readonly MiniAudioEngine engine;
    private readonly AudioPlaybackDevice device;
    private int disposed;

    private MiniAudioOutput(MiniAudioEngine engine, AudioPlaybackDevice device)
    {
        this.engine = engine;
        this.device = device;
    }

    public static MiniAudioOutput Start(LiveMixer mixer)
    {
        ArgumentNullException.ThrowIfNull(mixer);
        var format = AudioFormat.DvdHq;
        if (format.SampleRate != LiveMixer.SampleRate)
            throw new InvalidOperationException($"SoundFlow DvdHq rate {format.SampleRate} does not match the synth rate {LiveMixer.SampleRate}.");

        var audioEngine = new MiniAudioEngine();
        try
        {
            var config = new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 };
            var playback = audioEngine.InitializePlaybackDevice(null, format, config);
            var source = new SynthSource(audioEngine, format, mixer)
            {
                Name = "GammaSynth",
                Enabled = true,
                Volume = 1f,
                Pan = 0.5f,
            };
            playback.MasterMixer.Volume = 1f;
            playback.MasterMixer.Enabled = true;
            playback.MasterMixer.AddComponent(source);
            playback.Start();
            return new MiniAudioOutput(audioEngine, playback);
        }
        catch
        {
            audioEngine.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 1)
            return;

        try
        {
            device.Stop();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            device.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        engine.Dispose();
    }

    private sealed class SynthSource(AudioEngine engine, AudioFormat format, LiveMixer mixer) : SoundComponent(engine, format)
    {
        protected override void GenerateAudio(Span<float> buffer, int channels) =>
            mixer.Render(buffer, channels);
    }
}
