using Gamma.Audio.Analysis;
using NAudio.Dsp;

namespace Gamma.Audio.Input;

/// <summary>One producer, one consumer. The callback only copies native-rate samples.
/// Resampling and analysis run on the consumer thread in 10 ms blocks.</summary>
public sealed class CaptureBuffer
{
    private const int Capacity = 64;
    private readonly float[][] blocks;
    private readonly double[] timestamps = new double[Capacity];
    private readonly int rate;
    private readonly WdlResampler? converter;
    private int read, write, offset;

    public CaptureBuffer(int sampleRate)
    {
        if (sampleRate is < 8000 or > 384000 || sampleRate % 100 != 0)
            throw new ArgumentException($"Не поддерживается частота {sampleRate} Гц.");
        rate = sampleRate;
        blocks = Enumerable.Range(0, Capacity).Select(_ => new float[rate / 100]).ToArray();
        if (rate == 48000) return;
        converter = new WdlResampler();
        converter.SetMode(true, 2, false);
        converter.SetFeedMode(true);
        converter.SetRates(rate, 48000);
    }

    // ASIO already selected one physical input. miniaudio supplies interleaved stereo.
    public bool Write(ReadOnlySpan<float> samples, double endTime, int? stereoChannel = null)
    {
        int stride = stereoChannel.HasValue ? 2 : 1;
        int pos = write;
        for (int i = 0; i + stride <= samples.Length; i += stride)
        {
            if (offset == 0)
            {
                if ((pos + 1) % Capacity == Volatile.Read(ref read)) return false;
                timestamps[pos] = endTime - (samples.Length - i) / (double)(stride * rate);
            }
            blocks[pos][offset++] = stereoChannel switch
            {
                null or 1 => samples[i],
                2 => samples[i + 1],
                _ => (samples[i] + samples[i + 1]) * .5f
            };
            if (offset != blocks[pos].Length) continue;
            offset = 0;
            pos = (pos + 1) % Capacity;
            Volatile.Write(ref write, pos);
        }
        return true;
    }

    public bool TryRead(Span<float> output, out double time)
    {
        if (output.Length != NoteDetector.Block) throw new ArgumentException(nameof(output));
        time = 0;
        if (read == Volatile.Read(ref write)) return false;
        time = timestamps[read];
        var input = blocks[read];
        if (converter == null)
            input.CopyTo(output);
        else
        {
            converter.ResamplePrepare(input.Length, 1, out var source);
            input.CopyTo(source);
            int count = converter.ResampleOut(output, input.Length, output.Length, 1);
            // Linear interpolation needs one future sample on the first block.
            output[count..].Fill(count == 0 ? 0 : output[count - 1]);
        }
        Volatile.Write(ref read, (read + 1) % Capacity);
        return true;
    }
}
