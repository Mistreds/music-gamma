using System.Runtime.Versioning;
using Gamma.Audio.Input;
using Gamma.Audio.Output;
using Gamma.Audio.Synthesis;
using NAudio.Wave;

namespace Gamma.Audio;

/// <summary>One driver, one STA owner. An input and output on the same interface
/// must share a single ASIO buffer switch.</summary>
internal sealed class AsioStream : IDisposable
{
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim stop = new();
    private readonly Thread worker;
    private readonly LiveMixer? mixer;
    private string? fault;
    private long lastBuffer;
    private int disposed;

    public string Driver { get; }
    public AsioChannels Channels { get; private set; } = null!;
    public CaptureBuffer? Input { get; private set; }
    public int SampleRate { get; private set; }
    public string InputInfo { get; private set; } = "";
    public string OutputInfo { get; private set; } = "";
    public string? Fault => Volatile.Read(ref fault);

    public AsioStream(string driver, int? input, LiveMixer? mixer = null, int pair = 0,
        Action<AsioStream, string>? onFault = null)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("ASIO доступен в Windows.");
        Driver = driver;
        this.mixer = mixer;
        worker = StartThread(() =>
        {
            try
            {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
                Run(input, pair);
            }
            catch (Exception ex)
            {
                if (ready.TrySetException(ex)) return;
                Report("Сбой ASIO. " + ex.Message);
            }
            if (Fault is { } reason && !stop.IsSet && onFault != null)
                _ = Task.Run(() => onFault(this, reason));
        });
        try { ready.Task.GetAwaiter().GetResult(); }
        catch { Dispose(); throw; }
    }

    [SupportedOSPlatform("windows")]
    private static Thread StartThread(ThreadStart action)
    {
        var thread = new Thread(action) { IsBackground = true, Name = "Gamma ASIO" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    [SupportedOSPlatform("windows")]
    public static AsioChannels Probe(string driver)
    {
        var result = new TaskCompletionSource<AsioChannels>();
        StartThread(() =>
        {
            try
            {
                using var probe = AsioDevice.Open(driver);
                result.SetResult(Describe(probe));
            }
            catch (Exception ex) { result.TrySetException(ex); }
        }).Join();
        return result.Task.GetAwaiter().GetResult();
    }

    [SupportedOSPlatform("windows")]
    private static AsioChannels Describe(AsioDevice device) => new(
        device.Capabilities.InputChannelInfos.Select((c, i) => $"{i + 1} · {c.name}").ToArray(),
        device.Capabilities.OutputChannelInfos.Select((c, i) => $"{i + 1} · {c.name}").ToArray());

    [SupportedOSPlatform("windows")]
    private void Run(int? input, int pair)
    {
        using var device = AsioDevice.Open(Driver);
        Channels = Describe(device);
        if (input is int channel && (uint)channel >= (uint)Channels.Inputs.Length)
            throw new InvalidOperationException("Канал ASIO недоступен. Обновите список входов.");

        // Keep the interface's rate and preferred buffer size, including at 44.1 kHz.
        if (mixer != null)
        {
            device.InitDuplex(new AsioDuplexOptions
            {
                InputChannels = input.HasValue ? [input.Value] : [],
                OutputChannels = Channels.OutputIndices(pair),
                Processor = Process
            });
        }
        else
        {
            device.InitRecording(new AsioRecordingOptions { InputChannels = [input!.Value] });
            device.AudioCaptured += (_, e) => Capture(e.GetChannel(0));
        }

        SampleRate = device.CurrentSampleRate;
        if (SampleRate is < 8000 or > 384000)
            throw new InvalidOperationException($"Не поддерживается частота {SampleRate} Гц.");
        string format = $"{SampleRate} Гц · буфер {device.FramesPerBuffer}";
        if (input is int index)
        {
            Input = new CaptureBuffer(SampleRate);
            InputInfo = $"{Driver} · {Channels.Inputs[index]} · {format}";
        }
        if (mixer != null) OutputInfo = $"{Driver} · {Channels.Pairs[pair]} · {format}";
        device.DriverResetRequest += (_, _) => Report("Параметры ASIO изменились. Запустите звук заново.");
        device.Stopped += (_, e) => Report("Драйвер ASIO остановлен. " + e.Exception?.Message);
        device.Start();
        long start = Environment.TickCount64;
        while (Fault == null && !stop.IsSet)
        {
            var last = Volatile.Read(ref lastBuffer);
            if (last != 0) ready.TrySetResult();
            if (Environment.TickCount64 - (last == 0 ? start : last) > (last == 0 ? 1500 : 500))
                Report("Драйвер ASIO перестал передавать звук.");
            else stop.Wait(last == 0 ? 5 : 100);
        }
        if (!ready.Task.IsCompleted) throw new InvalidOperationException(Fault);
    }

    [SupportedOSPlatform("windows")]
    private void Process(in AsioProcessBuffers buffers)
    {
        if (Input != null) Capture(buffers.GetInput(0));
        mixer!.RenderPair(buffers.GetOutput(0), buffers.OutputChannelCount > 1 ? buffers.GetOutput(1) : default);
        Volatile.Write(ref lastBuffer, Environment.TickCount64);
    }

    private void Capture(ReadOnlySpan<float> samples)
    {
        if (!Input!.Write(samples, GuitarCapture.Now)) Report("Пропущены аудиоблоки входа ASIO.");
        Volatile.Write(ref lastBuffer, Environment.TickCount64);
    }

    private void Report(string message) => Interlocked.CompareExchange(ref fault, message, null);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        stop.Set();
        worker.Join();
        stop.Dispose();
    }
}
