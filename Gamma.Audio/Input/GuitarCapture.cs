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
    string Info { get; }
    event Action<double>? Strike;
    event Action<double>? Level;
    event Action<double>? Impulse;
    event Action<DetectedNote>? Attack;
    event Action<DetectedStrum>? Strum;
    event Action<string>? Fault;
    void Start(string name, int inputChannel);
}

public sealed class GuitarCapture(bool asio = false) : IGuitarCapture
{
    private CaptureBuffer buffer = null!;
    private readonly RhythmDetector rhythm = new();
    private readonly NoteDetector detector = new();
    private MiniAudioEngine? engine;
    private AsioInput? driver;
    private AudioCaptureDevice? device;
    private int channel, overflow, disposed;
    private string? fault;
    private Thread? worker;

    public string Info { get; private set; } = "";
    public event Action<double>? Strike;
    public event Action<double>? Level;
    public event Action<double>? Impulse;
    public event Action<DetectedNote>? Attack;
    public event Action<DetectedStrum>? Strum;
    public event Action<string>? Fault;
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public static string[] Devices()
    {
        using var audio = new MiniAudioEngine();
        return audio.CaptureDevices.Select(d => d.Name).Distinct().ToArray();
    }

    public static string[] AsioDrivers() => OperatingSystem.IsWindows() ? AsioInput.Drivers() : [];
    public static string[] AsioChannels(string driver) =>
        OperatingSystem.IsWindows() ? AsioInput.Channels(driver) : [];

    public void Start(string name, int inputChannel)
    {
        ObjectDisposedException.ThrowIf(disposed != 0, this);
        if (device != null || driver != null) throw new InvalidOperationException("Вход уже открыт.");
        if (asio)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("ASIO доступен в Windows.");
            var ready = new TaskCompletionSource();
            worker = AsioInput.StartThread(() =>
            {
                try
                {
                    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                    using var input = new AsioInput(name, inputChannel, reason => Volatile.Write(ref fault, reason));
                    driver = input;
                    buffer = input.Buffer;
                    Info = input.Info;
                    input.Start();
                    ready.SetResult();
                    Consume();
                }
                catch (Exception ex)
                {
                    if (!ready.TrySetException(ex) && Volatile.Read(ref disposed) == 0)
                        Fault?.Invoke("Сбой ASIO. " + ex.Message);
                }
            });
            ready.Task.GetAwaiter().GetResult();
            return;
        }
        StartSystem(name, inputChannel);
        worker = new Thread(Consume) { IsBackground = true, Name = "Gamma input" };
        worker.Start();
    }

    private void StartSystem(string name, int inputChannel)
    {
        engine = new MiniAudioEngine();
        buffer = new CaptureBuffer(48000);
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
    }

    // Single producer. Do not allocate, lock, dispatch UI events or analyze pitch here.
    private void Capture(Span<float> stereo, Capability capability)
    {
        if (!buffer.Write(stereo, Now, channel)) Volatile.Write(ref overflow, 1);
    }

    private void Consume()
    {
        var last = Now;
        int frames = 0;
        var chords = Strum == null ? null : new StrumDetector();
        Span<float> samples = stackalloc float[NoteDetector.Block];
        while (Volatile.Read(ref disposed) == 0)
        {
            if (Volatile.Read(ref fault) is string reason)
            {
                Fault?.Invoke(reason);
                return;
            }
            if (Volatile.Read(ref overflow) != 0 || (OperatingSystem.IsWindows() && driver?.Overflow == true)
                || Now - last > (frames == 0 ? 1.5 : .3))
            {
                Fault?.Invoke("Нет данных со входа или пропущены аудиоблоки.");
                return;
            }
            if (!buffer.TryRead(samples, out var stamp))
            {
                Thread.Sleep(2);
                continue;
            }
            if (frames > 0 && stamp - last > .12)
            {
                Fault?.Invoke("Прерван поток с аудиоустройства.");
                return;
            }
            last = stamp;
            var strike = Strike;
            if (strike != null && rhythm.Process(samples, stamp) is double onset) strike(onset);
            double level = rhythm.Level;
            if (chords != null)
            {
                if (chords.Process(samples, stamp) is { } strum) Strum?.Invoke(strum);
                level = chords.Level;
            }
            else if (strike == null || Attack != null)
            {
                var previous = detector.Level;
                var attack = detector.Process(samples, stamp);
                level = detector.Level;
                if (previous < .007 && level > .014) Impulse?.Invoke(stamp);
                if (attack.HasValue) Attack?.Invoke(attack.Value);
            }
            if (++frames % 8 == 0) Level?.Invoke(level);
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
            if (worker != Thread.CurrentThread) worker?.Join(1500);
            engine?.Dispose();
        }
    }
}
