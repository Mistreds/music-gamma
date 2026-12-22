using System.Runtime.Versioning;
using NAudio.Wave;

namespace Gamma.Audio.Input;

[SupportedOSPlatform("windows")]
internal sealed class AsioInput : IDisposable
{
    private readonly AsioDevice device;

    public static string[] Drivers() => AsioDevice.GetDriverNames();

    public static Thread StartThread(ThreadStart action)
    {
        var thread = new Thread(action) { IsBackground = true, Name = "Gamma ASIO" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    public static string[] Channels(string driver)
    {
        var result = new TaskCompletionSource<string[]>();
        StartThread(() =>
        {
            try
            {
                using var probe = AsioDevice.Open(driver);
                result.SetResult(probe.Capabilities.InputChannelInfos.Select((c, i) => $"{i + 1} · {c.name}").ToArray());
            }
            catch (Exception ex) { result.TrySetException(ex); }
        }).Join();
        return result.Task.GetAwaiter().GetResult();
    }

    public AsioInput(string driver, int channel, Action<string> fault)
    {
        device = AsioDevice.Open(driver);
        try
        {
            if ((uint)channel >= (uint)device.Capabilities.NbInputChannels)
                throw new InvalidOperationException("Канал ASIO недоступен. Обновите список входов.");
            // Leave rate and buffer size at the driver's current settings.
            device.InitRecording(new AsioRecordingOptions { InputChannels = [channel] });
            Buffer = new CaptureBuffer(device.CurrentSampleRate);
            Info = $"{driver} · {device.Capabilities.InputChannelInfos[channel].name} · " +
                   $"{device.CurrentSampleRate} Гц · буфер {device.FramesPerBuffer}";
            device.AudioCaptured += Capture;
            device.DriverResetRequest += (_, _) => fault("Параметры ASIO изменились. Откройте вход заново.");
            device.Stopped += (_, e) => fault("Вход ASIO остановлен. " + e.Exception?.Message);
        }
        catch
        {
            device.Dispose();
            throw;
        }
    }

    public CaptureBuffer Buffer { get; }
    public string Info { get; }
    public bool Overflow => Volatile.Read(ref overflow) != 0;
    private int overflow;

    private void Capture(object? sender, AsioAudioCapturedEventArgs e)
    {
        if (!Buffer.Write(e.GetChannel(0), GuitarCapture.Now))
            Volatile.Write(ref overflow, 1);
    }

    public void Start() => device.Start();
    public void Dispose() => device.Dispose();
}
