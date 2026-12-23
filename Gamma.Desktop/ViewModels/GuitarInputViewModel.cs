using System.Text.Json;
using Gamma.Audio.Input;
using Gamma.Core.Audio;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class GuitarInputViewModel : ViewModelBase
{
    private sealed record Settings(string Device, int Channel, int Delay, bool Asio = false);
    private const string ChooseDriver = "Выберите драйвер ASIO";
    private static readonly string[] SystemChannels = ["Сумма каналов", "1 · Левый", "2 · Правый"];
    private bool useAsio, updating;
    public event Action<double>? Strike;
    private readonly ITabPlayback output;
    private readonly SemaphoreSlim deviceGate = new(1, 1);
    private readonly Func<IGuitarCapture> factory;
    private IGuitarCapture? capture;
    private int generation;
    private int channel;
    private string device = Default;
    private string message = "Подключите гитару и проверьте уровень. Для микрофона используйте наушники.";
    private double level, calibration;
    private int delay;
    private const string Default = "Системный вход";
    public event Action<string>? SettingsChanged;
    public event Action<DetectedNote>? Attack;
    public event Action<string>? Fault;

    public GuitarInputViewModel(ITabPlayback output, Func<IGuitarCapture>? factory = null)
    {
        this.output = output;
        this.factory = factory ?? (() => output.Devices?.CreateCapture(UseAsio) ?? new GuitarCapture(UseAsio));
        RefreshCommand = ReactiveCommand.CreateFromTask(RefreshAsync);
        TestCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            if (IsOpen) Stop();
            else await StartAsync(true);
        });
        CalibrateCommand = ReactiveCommand.CreateFromTask(CalibrateAsync);
    }

    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<Unit, Unit> TestCommand { get; }
    public ReactiveCommand<Unit, Unit> CalibrateCommand { get; }
    public IReadOnlyList<string> Devices { get; private set; } = [Default];
    public IReadOnlyList<string> Channels { get; private set; } = SystemChannels;
    public bool SupportsAsio => OperatingSystem.IsWindows();
    public bool UseAsio
    {
        get => useAsio;
        set
        {
            if (value == useAsio || (value && !SupportsAsio)) return;
            Stop();
            this.RaiseAndSetIfChanged(ref useAsio, value);
            device = value ? ChooseDriver : Default;
            channel = 0;
            SetDevices([]);
            SetChannels(value ? [] : SystemChannels);
            Delay = 0;
            _ = RefreshAsync();
        }
    }

    public string Source => UseAsio && Device != ChooseDriver ? $"{Device} · вход {Channel + 1}" : Device;
    public string Info => capture?.Info ?? "";
    public bool IsOpen => capture != null;
    public string TestLabel => IsOpen ? "Остановить пробу" : "Проверить вход";
    public string Message { get => message; private set => this.RaiseAndSetIfChanged(ref message, value); }
    public double Level { get => level; private set => this.RaiseAndSetIfChanged(ref level, value); }
    public string Device
    {
        get => device;
        set
        {
            if (updating || value == device || string.IsNullOrEmpty(value)) return;
            Stop();
            this.RaiseAndSetIfChanged(ref device, value);
            channel = 0;
            SetChannels(UseAsio ? [] : SystemChannels);
            Delay = 0;
            if (UseAsio) _ = LoadChannelsAsync();
        }
    }

    public int Channel
    {
        get => channel;
        set
        {
            if (updating || (uint)value >= (uint)Channels.Count || value == channel) return;
            Stop();
            this.RaiseAndSetIfChanged(ref channel, value);
            Delay = 0;
        }
    }

    public int Delay
    {
        get => delay;
        set
        {
            this.RaiseAndSetIfChanged(ref delay, Math.Clamp(value, 0, 400));
            this.RaisePropertyChanged(nameof(Source));
            if (device != ChooseDriver)
                SettingsChanged?.Invoke(JsonSerializer.Serialize(new Settings(Device, Channel, delay, UseAsio)));
        }
    }

    public void Restore(string json)
    {
        if (json.Length == 0) return;
        try
        {
            if (JsonSerializer.Deserialize<Settings>(json) is not { } config) return;
            device = string.IsNullOrWhiteSpace(config.Device) ? Default : config.Device;
            if (config.Asio && !SupportsAsio) { device = Default; return; }
            useAsio = config.Asio;
            this.RaisePropertyChanged(nameof(UseAsio));
            channel = Math.Clamp(config.Channel, 0, useAsio ? 255 : 2);
            delay = Math.Clamp(config.Delay, 0, 400);
            SetDevices([]);
            SetChannels(useAsio ? Enumerable.Range(1, channel + 1).Select(i => $"Вход {i}").ToArray() : SystemChannels);
            if (useAsio) Message = "Нажмите «Найти входы», чтобы обновить список драйверов и каналов ASIO.";
            this.RaisePropertyChanged(nameof(Source));
            this.RaisePropertyChanged(nameof(Delay));
        }
        catch (JsonException) { Message = "Проверьте настройки входа."; }
    }

    private void SetDevices(string[] values)
    {
        updating = true;
        Devices = new[] { UseAsio ? ChooseDriver : Default, Device }.Concat(values).Distinct().ToArray();
        this.RaisePropertyChanged(nameof(Devices));
        this.RaisePropertyChanged(nameof(Device));
        updating = false;
    }

    private void SetChannels(string[] names)
    {
        updating = true;
        Channels = names;
        this.RaisePropertyChanged(nameof(Channels));
        this.RaisePropertyChanged(nameof(Channel));
        updating = false;
    }

    private async Task LoadChannelsAsync()
    {
        if (device == ChooseDriver)
        {
            Message = "Выберите драйвер ASIO в списке.";
            return;
        }
        int run = generation;
        string selected = Device;
        Message = "Проверяю каналы ASIO…";
        await deviceGate.WaitAsync();
        try
        {
            if (run != generation) return;
            var channels = await Task.Run(() => output.Devices?.GetChannels(selected).Inputs ?? GuitarCapture.AsioChannels(selected));
            if (run != generation) return;
            if (channel >= channels.Length) { channel = 0; Delay = 0; }
            SetChannels(channels);
            Message = channels.Length == 0 ? "У драйвера нет входов." : "Выберите вход, к которому подключена гитара.";
        }
        catch (Exception ex)
        {
            if (run == generation) Message = "Не удалось открыть драйвер ASIO. " + ex.Message;
        }
        finally { deviceGate.Release(); }
    }

    private async Task RefreshAsync()
    {
        Stop();
        try
        {
            int run = generation;
            var list = UseAsio ? output.Devices?.AsioDrivers() ?? GuitarCapture.AsioDrivers() : await Task.Run(GuitarCapture.Devices);
            if (run != generation) return;
            SetDevices(list);
            Message = $"Найдено входов · {list.Length}. При смене устройства повторите калибровку.";
            if (UseAsio && list.Length > 0) await LoadChannelsAsync();
            else if (UseAsio) Message = "Драйверы ASIO не найдены.";
        }
        catch (Exception ex) { Message = "Не удалось получить входы. " + ex.Message; }
    }

    public async Task<bool> StartAsync(bool test, Action<string>? rhythmFault = null, Action<string>? noteFault = null,
        Action<DetectedStrum>? onStrum = null)
    {
        Stop();
        var onFault = rhythmFault ?? noteFault;
        int run = generation;
        string name = device == Default ? "" : device;
        int selected = channel;
        await deviceGate.WaitAsync();
        IGuitarCapture? next = null;
        try
        {
            if (generation != run) return false;
            if (UseAsio && name == ChooseDriver) throw new InvalidOperationException("Выберите драйвер ASIO.");
            Message = "Открываю вход…";
            next = factory();
            await Task.Run(() =>
            {
                if (rhythmFault != null)
                    next.Strike += stamp => UiThread.Run(() =>
                    {
                        if (run == generation) Strike?.Invoke(stamp);
                    });
                next.Level += value => UiThread.Run(() =>
                {
                    if (run == generation) Level = Math.Min(100, 100 * Math.Sqrt(value));
                });
                if (onStrum != null)
                    next.Strum += strum => UiThread.Run(() =>
                    {
                        if (run == generation) onStrum(strum);
                    });
                else if (rhythmFault == null)
                    next.Attack += note => UiThread.Run(() =>
                    {
                        if (run != generation) return;
                        if (test)
                        {
                            if (calibration == 0) Message = note.Midi is int midi
                                ? $"Вход работает · MIDI {midi}" : "Сигнал есть. Для проверки высоты сыграйте одну ноту.";
                        }
                        else Attack?.Invoke(note);
                    });
                next.Impulse += stamp => UiThread.Run(() =>
                {
                    if (run != generation || calibration <= 0 || stamp < calibration || stamp - calibration > .4) return;
                    Delay = (int)Math.Round((stamp - calibration) * 1000);
                    calibration = 0;
                    Message = $"Оценка задержки · {Delay} мс. Наденьте наушники для занятия.";
                });
                next.Fault += reason => UiThread.Run(() =>
                {
                    if (generation != run) return;
                    Stop();
                    Message = reason;
                    if (onFault != null) onFault(reason);
                    else if (!test) Fault?.Invoke(reason);
                });
                next.Start(name, selected);
            });
            if (run != generation) return false;
            capture = next;
            next = null;
            Publish();
            Message = onStrum != null ? "Вход активен. Сыграйте аккорд." : "Вход активен. Сыграйте одну ноту.";
            return true;
        }
        catch (Exception ex)
        {
            if (run == generation)
            {
                Message = "Вход недоступен. " + ex.Message;
                if (onFault != null) onFault(Message);
                else if (!test) Fault?.Invoke(Message);
            }
            return false;
        }
        finally
        {
            next?.Dispose();
            deviceGate.Release();
        }
    }

    private async Task CalibrateAsync()
    {
        if (!IsOpen) return;
        int run = generation;
        await output.PlaySessionAsync();
        if (run != generation) return;
        if (!output.OutputAvailable)
        {
            Message = "Не удалось воспроизвести щелчок. Проверьте выход звука.";
            return;
        }
        calibration = GuitarCapture.Now + .01;
        output.PreviewClick("beep");
        await Task.Delay(600);
        if (run != generation || calibration == 0) return;
        calibration = 0;
        Message = "Щелчок не слышен. Проверьте уровень или укажите задержку вручную.";
    }

    public void Stop()
    {
        generation++;
        calibration = 0;
        if (capture != null)
        {
            try { capture.Dispose(); }
            catch (Exception ex) { Message = ex.Message; }
            capture = null;
            Message = "Вход выключен. Для проверки уровня включите пробу.";
        }
        Level = 0;
        Publish();
    }

    private void Publish()
    {
        this.RaisePropertyChanged(nameof(IsOpen));
        this.RaisePropertyChanged(nameof(TestLabel));
        this.RaisePropertyChanged(nameof(Info));
    }
}
