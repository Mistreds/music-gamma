using System.Collections.Concurrent;
using Gamma.Core.Theory;

namespace Gamma.Audio.Synthesis;

/// <summary>
/// Mixes scheduled voices into interleaved PCM. Safe to enqueue from the scheduler thread
/// while the device callback renders.
/// </summary>
public sealed class LiveMixer
{
    public const int SampleRate = 48_000;

    private readonly ConcurrentQueue<SynthVoice> pending = new();
    private readonly List<SynthVoice> active = new(48);
    private long rendered;
    private long musicBits = BitConverter.DoubleToInt64Bits(UserSettingDefaults.MusicVolume);
    private long clickBits = BitConverter.DoubleToInt64Bits(UserSettingDefaults.ClickVolume);
    private int epoch;

    public long Rendered => Interlocked.Read(ref rendered);

    public double MusicVolume
    {
        get => BitConverter.Int64BitsToDouble(Interlocked.Read(ref musicBits));
        set => Interlocked.Exchange(ref musicBits, BitConverter.DoubleToInt64Bits(Clamp01(value)));
    }

    public double ClickVolume
    {
        get => BitConverter.Int64BitsToDouble(Interlocked.Read(ref clickBits));
        set => Interlocked.Exchange(ref clickBits, BitConverter.DoubleToInt64Bits(Clamp01(value)));
    }

    public void Enqueue(SynthVoice voice)
    {
        ArgumentNullException.ThrowIfNull(voice);
        voice.Epoch = Volatile.Read(ref epoch);
        pending.Enqueue(voice);
    }

    public void Clear()
    {
        Interlocked.Increment(ref epoch);
        while (pending.TryDequeue(out _))
        {
        }
    }

    public void Render(Span<float> interleaved, int channels)
    {
        if (channels <= 0 || interleaved.Length < channels)
            return;

        var frames = interleaved.Length / channels;
        var epochNow = Volatile.Read(ref epoch);
        for (var i = active.Count - 1; i >= 0; i--)
        {
            if (active[i].Epoch != epochNow)
                active.RemoveAt(i);
        }

        while (pending.TryDequeue(out var voice))
        {
            if (voice.Epoch != epochNow) continue;
            if (active.Count == 48) active.RemoveAt(0);
            active.Add(voice);
        }

        var origin = Interlocked.Read(ref rendered);
        var music = MusicVolume;
        var click = ClickVolume;
        for (var frame = 0; frame < frames; frame++)
        {
            var sample = 0d;
            var absolute = origin + frame;
            foreach (var voice in active)
            {
                var bus = voice.IsClick ? click : music;
                sample += voice.Render(absolute) * bus;
            }

            var mixed = (float)Math.Clamp(sample, -1d, 1d);
            var offset = frame * channels;
            for (var channel = 0; channel < channels; channel++)
                interleaved[offset + channel] = mixed;
        }

        var end = origin + frames;
        for (var i = active.Count - 1; i >= 0; i--)
        {
            if (active[i].IsFinished(end))
                active.RemoveAt(i);
        }

        Interlocked.Add(ref rendered, frames);
    }

    // ASIO exposes planar buffers. Advance the clock only once for both speakers.
    public void RenderPair(Span<float> left, Span<float> right = default)
    {
        Render(left, 1);
        if (!right.IsEmpty) left.CopyTo(right);
    }

    public float[] RenderSeconds(double seconds, int channels = 1)
    {
        var frames = Math.Max(1, (int)Math.Ceiling(seconds * SampleRate));
        var buffer = new float[frames * channels];
        Render(buffer, channels);
        return buffer;
    }

    private static double Clamp01(double value) => Math.Clamp(value, 0d, 1d);
}
