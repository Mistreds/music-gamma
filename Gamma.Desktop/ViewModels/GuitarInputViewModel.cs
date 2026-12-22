using System.Text.Json;
using Gamma.Audio.Input;
using Gamma.Core.Audio;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class GuitarInputViewModel : ViewModelBase
{
    private sealed record Settings(string Device, int Channel, int Delay);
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
        this.factory = factory ?? (() => new GuitarCapture());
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
    public IReadOnlyList<string> Channels { get; } = ["Сумма каналов", "1 · Левый", "2 · Правый"];
    public bool IsOpen => capture != null;
    public string TestLabel => IsOpen ? "Остановить пробу" : "Проверить вход";
    public string Message { get => message; private set => this.RaiseAndSetIfChanged(ref message, value); }
    public double Level { get => level; private set => this.RaiseAndSetIfChanged(ref level, value); }
    public string Device
    {
        get => device;
        set
        {
            if (value == device || string.IsNullOrEmpty(value)) return;
            Stop();
            this.RaiseAndSetIfChanged(ref device, value);
            Delay = 0;
        }
    }

    public int Channel
    {
        get => channel;
        set
        {
            if (value is < 0 or > 2 || value == channel) return;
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
            SettingsChanged?.Invoke(JsonSerializer.Serialize(new Settings(Device, Channel, delay)));
        }
    }

    public void Restore(string json)
    {
        if (json.Length == 0) return;
        try
        {
            if (JsonSerializer.Deserialize<Settings>(json) is not { } config) return;
            device = string.IsNullOrWhiteSpace(config.Device) ? Default : config.Device;
            channel = Math.Clamp(config.Channel, 0, 2);
            delay = Math.Clamp(config.Delay, 0, 400);
            SetDevices([]);
            this.RaisePropertyChanged(nameof(Channel));
            this.RaisePropertyChanged(nameof(Delay));
        }
        catch (JsonException) { Message = "Проверьте настройки входа."; }
    }

    private void SetDevices(string[] values)
    {
        Devices = new[] { Default, Device }.Concat(values).Distinct().ToArray();
        this.RaisePropertyChanged(nameof(Devices));
        this.RaisePropertyChanged(nameof(Device));
    }

    private async Task RefreshAsync()
    {
        Stop();
        try
        {
            var list = await Task.Run(GuitarCapture.Devices);
            SetDevices(list);
            Message = $"Найдено входов · {list.Length}. При смене устройства повторите калибровку.";
        }
        catch (Exception ex) { Message = "Не удалось получить входы. " + ex.Message; }
    }

    public async Task<bool> StartAsync(bool test)
    {
        Stop();
        int run = generation;
        string name = device == Default ? "" : device;
        int selected = channel;
        await deviceGate.WaitAsync();
        IGuitarCapture? next = null;
        try
        {
            if (generation != run) return false;
            Message = "Открываю вход…";
            await Task.Run(() =>
            {
                next = factory();
                next.Level += value => UiThread.Run(() =>
                {
                    if (run == generation) Level = Math.Min(100, 100 * Math.Sqrt(value));
                });
                next.Attack += note => UiThread.Run(() =>
                {
                    if (run != generation) return;
                    if (test)
                    {
                        if (calibration == 0) Message = note.Midi is int midi
                            ? $"Вход работает · MIDI {midi}" : "Не удалось оценить. Сыграйте одну ноту.";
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
                    if (!test) Fault?.Invoke(reason);
                });
                next.Start(name, selected);
            });
            if (run != generation) return false;
            capture = next;
            next = null;
            Publish();
            Message = "Вход активен. Сыграйте одну ноту.";
            return true;
        }
        catch (Exception ex)
        {
            if (run == generation)
            {
                Message = "Вход недоступен. " + ex.Message;
                if (!test) Fault?.Invoke(Message);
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
    }
}
