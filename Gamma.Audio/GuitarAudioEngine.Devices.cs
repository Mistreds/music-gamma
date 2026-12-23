using System.Diagnostics;
using Gamma.Audio.Input;
using Gamma.Audio.Output;
using Gamma.Audio.Synthesis;

namespace Gamma.Audio;

public sealed partial class GuitarAudioEngine
{
    private sealed record Session(IDisposable Device, int Rate, double Origin, string Info);

    private readonly object deviceGate = new();
    private readonly Stopwatch fallback = Stopwatch.StartNew();
    private AsioOutput? selectedOutput;
    private AsioStream? inputStream;
    private volatile Session? output;
    private volatile bool openFailed;

    public event Action<string>? OutputFault;
    public bool OutputAvailable => output != null;
    public string OutputInfo => output?.Info ?? "";
    private int SampleRate => output?.Rate ?? LiveMixer.SampleRate;
    private double ClockOrigin => output?.Origin ?? 0;
    private double Now => output is { } current
        ? current.Origin + mixer.Rendered / (double)current.Rate
        : fallback.Elapsed.TotalSeconds;

    public string[] AsioDrivers() => GuitarCapture.AsioDrivers();

    public AsioChannels GetChannels(string driver)
    {
        lock (deviceGate)
        {
            if (inputStream?.Driver == driver) return inputStream.Channels;
            if (output?.Device is AsioStream stream && stream.Driver == driver) return stream.Channels;
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("ASIO доступен в Windows.");
            return AsioStream.Probe(driver);
        }
    }

    public IGuitarCapture CreateCapture(bool asio) => new GuitarCapture(asio, this);

    // Called with playback paused. Keep the transport position and open lazily
    // so restoring settings never takes ownership of an interface on startup.
    public Task SelectOutputAsync(AsioOutput? selection) => Task.Run(() =>
    {
        lock (deviceGate)
        {
            ObjectDisposedException.ThrowIf(disposed != 0, this);
            if (selection == selectedOutput) return;
            CloseOutput();
            selectedOutput = selection;
            openFailed = false;
        }
    });

    public async ValueTask StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (output != null) return;
        await Task.Run(() => EnsureDevice(retry: true), cancellationToken).ConfigureAwait(false);
    }

    private bool EnsureDevice(bool retry = false)
    {
        if (output != null) return true;
        if (!retry && openFailed) return false;
        string error;
        lock (deviceGate)
        {
            if (disposed != 0) return false;
            if (output != null) return true;
            try
            {
                mixer.Clear();
                if (selectedOutput is { } asio)
                    OpenAsio(asio, null);
                else
                    Attach(MiniAudioOutput.Start(mixer), LiveMixer.SampleRate, "Системный выход");
                return true;
            }
            catch (Exception ex)
            {
                openFailed = true;
                error = $"Не удалось открыть выход «{selectedOutput?.Driver ?? "Системный выход"}». " + ex.Message;
            }
        }
        OutputFault?.Invoke(error);
        return false;
    }

    internal AsioStream OpenInput(string driver, int channel)
    {
        lock (deviceGate)
        {
            ObjectDisposedException.ThrowIf(disposed != 0, this);
            if (inputStream != null) throw new InvalidOperationException("Вход ASIO уже открыт.");
            if (selectedOutput is { } asio && asio.Driver == driver)
            {
                CloseOutput();
                return inputStream = OpenAsio(asio, channel);
            }
            return inputStream = new AsioStream(driver, channel);
        }
    }

    internal void CloseInput(AsioStream stream)
    {
        lock (deviceGate)
        {
            if (inputStream != stream) return;
            if (output?.Device == stream) CloseOutput();
            else stream.Dispose();
            inputStream = null;
        }
    }

    private AsioStream OpenAsio(AsioOutput asio, int? input)
    {
        var stream = new AsioStream(asio.Driver, input, mixer, asio.Pair, OnAsioFault);
        Attach(stream, stream.SampleRate, stream.OutputInfo);
        return stream;
    }

    private void Attach(IDisposable device, int rate, string info)
    {
        // Rendered is cumulative, even when the previous stream ran at another rate.
        double origin = fallback.Elapsed.TotalSeconds - mixer.Rendered / (double)rate;
        output = new Session(device, rate, origin, info);
        openFailed = false;
    }

    private void OnAsioFault(AsioStream stream, string reason)
    {
        lock (deviceGate)
        {
            if (output?.Device != stream || disposed != 0) return;
            CloseOutput();
            openFailed = true;
        }
        OutputFault?.Invoke(reason);
    }

    private void CloseOutput()
    {
        var old = output;
        output = null;
        old?.Device.Dispose();
        mixer.Clear();
    }
}
