using System.Diagnostics;
using Gamma.Audio.Analysis;
using Gamma.Core.Audio;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Devices;
using SoundFlow.Enums;
using SoundFlow.Structs;

namespace Gamma.Audio.Input;

public interface IGuitarCapture : IDisposable
{
    event Action<double>? Level;
    event Action<double>? Impulse;
    event Action<DetectedNote>? Attack;
    event Action<string>? Fault;
    void Start(string name, int inputChannel);
}

public sealed class GuitarCapture : IGuitarCapture
{
    private const int Capacity = 64;
    private readonly float[][] blocks = Enumerable.Range(0, Capacity).Select(_ => new float[NoteDetector.Block]).ToArray();
    private readonly double[] timestamps = new double[Capacity];
    private readonly NoteDetector detector = new();
    private readonly MiniAudioEngine engine = new();
    private AudioCaptureDevice? device;
    private int channel, read, write, offset, overflow, disposed;
    private Thread? worker;

    public event Action<double>? Level;
    public event Action<double>? Impulse;
    public event Action<DetectedNote>? Attack;
    public event Action<string>? Fault;
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public static string[] Devices()
    {
        using var audio = new MiniAudioEngine();
        return audio.CaptureDevices.Select(d => d.Name).Distinct().ToArray();
    }

    public void Start(string name, int inputChannel)
    {
        if (device != null) throw new InvalidOperationException("Вход уже открыт.");
        channel = inputChannel;
        DeviceInfo? selected = null;
        if (name.Length > 0)
        {
            foreach (var candidate in engine.CaptureDevices)
                if (candidate.Name == name) { selected = candidate; break; }
            if (!selected.HasValue) throw new InvalidOperationException("Выбранный вход отключён.");
        }
        device = engine.InitializeCaptureDevice(selected, AudioFormat.DvdHq,
            new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        device.OnAudioProcessed += Capture;
        device.Start();
        worker = new Thread(Consume) { IsBackground = true, Name = "Gamma pitch" };
        worker.Start();
    }

    // Single producer. Do not allocate, lock, dispatch UI events or analyze pitch here.
    private void Capture(Span<float> stereo, Capability capability)
    {
        var time = Now;
        int pos = write;
        for (int i = 0; i + 1 < stereo.Length; i += 2)
        {
            if (offset == 0)
            {
                if ((pos + 1) % Capacity == Volatile.Read(ref read))
                {
                    Volatile.Write(ref overflow, 1);
                    return;
                }
                timestamps[pos] = time - (stereo.Length - i) / 96000d;
            }
            blocks[pos][offset++] = channel switch
            {
                1 => stereo[i], 2 => stereo[i + 1], _ => (stereo[i] + stereo[i + 1]) * .5f
            };
            if (offset != NoteDetector.Block) continue;
            offset = 0;
            pos = (pos + 1) % Capacity;
            Volatile.Write(ref write, pos);
        }
    }

    private void Consume()
    {
        var last = Now;
        int frames = 0;
        while (Volatile.Read(ref disposed) == 0)
        {
            if (Volatile.Read(ref overflow) != 0 || Now - last > (frames == 0 ? 1.5 : .15))
            {
                Fault?.Invoke("Нет данных со входа или пропущены аудиоблоки.");
                return;
            }
            if (read == Volatile.Read(ref write))
            {
                Thread.Sleep(2);
                continue;
            }
            var stamp = timestamps[read];
            if (frames > 0 && stamp - last > .12)
            {
                Fault?.Invoke("Прерван поток с аудиоустройства.");
                return;
            }
            last = stamp;
            var previous = detector.Level;
            var attack = detector.Process(blocks[read], stamp);
            if (previous < .007 && detector.Level > .014) Impulse?.Invoke(stamp);
            Volatile.Write(ref read, (read + 1) % Capacity);
            if (attack.HasValue) Attack?.Invoke(attack.Value);
            if (++frames % 8 == 0) Level?.Invoke(detector.Level);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try
        {
            if (device is not null)
            {
                device.OnAudioProcessed -= Capture;
                try { device.Stop(); } finally { device.Dispose(); }
            }
        }
        finally
        {
            worker?.Join(500);
            engine.Dispose();
        }
    }
}
