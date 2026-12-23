using System.Text.Json;
using Gamma.Audio.Output;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class AudioOutputViewModel : ViewModelBase, IDisposable
{
    private const string SystemOutput = "Системный выход";
    private const string Hint = "Через этот выход звучат гитара и метроном. Громкость пробной ноты задаёт ползунок «Гитара».";
    private readonly ITabPlayback playback;
    private readonly GuitarInputViewModel input;
    private readonly IAudioDevices? devices;
    private AsioOutput? selected;
    private string[] drivers = [];
    private int outputIndex;
    private int generation;
    private string message = Hint;
    private bool busy;

    public AudioOutputViewModel(ITabPlayback playback, GuitarInputViewModel input)
    {
        this.playback = playback;
        this.input = input;
        devices = playback.Devices;
        if (devices != null) devices.OutputFault += OnFault;
        RefreshCommand = ReactiveCommand.CreateFromTask(RefreshAsync);
        TestCommand = ReactiveCommand.CreateFromTask(TestAsync);
    }

    public event Action<string>? SettingsChanged;
    public event Action<string>? Fault;
    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<Unit, Unit> TestCommand { get; }
    public bool SupportsAsio => OperatingSystem.IsWindows() && devices != null;
    public bool UseAsio => selected != null;
    public bool Busy { get => busy; private set => this.RaiseAndSetIfChanged(ref busy, value); }
    public string Message { get => message; private set => this.RaiseAndSetIfChanged(ref message, value); }
    public IReadOnlyList<string> Outputs { get; private set; } = [SystemOutput];
    public IReadOnlyList<string> Pairs { get; private set; } = [];
    public int OutputIndex
    {
        get => outputIndex;
        set
        {
            if (Busy || value == OutputIndex || (uint)value >= (uint)Outputs.Count) return;
            this.RaiseAndSetIfChanged(ref outputIndex, value);
            _ = SelectAsync(value == 0 ? null : new AsioOutput(drivers[value - 1]));
        }
    }

    public int Pair
    {
        get => selected?.Pair ?? -1;
        set
        {
            if (Busy || selected == null || value == Pair || (uint)value >= (uint)Pairs.Count) return;
            _ = SelectAsync(selected with { Pair = value });
        }
    }

    public async Task RestoreAsync(string json)
    {
        if (!SupportsAsio || string.IsNullOrEmpty(json)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<AsioOutput>(json);
            if (saved == null || string.IsNullOrWhiteSpace(saved.Driver) || saved.Pair is < 0 or > 255) return;
            await devices!.SelectOutputAsync(saved);
            selected = saved;
        }
        catch (JsonException) { Message = "Проверьте настройки выхода звука."; }
    }

    public async Task RefreshAsync()
    {
        if (Busy || !SupportsAsio) return;
        Busy = true;
        try
        {
            var installed = devices!.AsioDrivers();
            drivers = selected == null ? installed : installed.Append(selected.Driver).Distinct().ToArray();
            Outputs = [SystemOutput, .. drivers.Select(name => $"ASIO · {name}")];
            this.RaisePropertyChanged(nameof(Outputs));
            if (selected == null)
                Message = drivers.Length == 0 ? "Драйверы ASIO не найдены. Доступен системный выход." : Hint;
            else
            {
                Pairs = [];
                if (!installed.Contains(selected.Driver))
                    Message = "Сохранённый драйвер ASIO не найден. Выберите другой выход.";
                else
                {
                    Pairs = await ReadPairsAsync(selected.Driver);
                    Message = Pair >= Pairs.Count ? "Выберите доступную пару выходов." : Hint;
                }
            }
        }
        catch (Exception ex) { Message = "Не удалось получить выходы. " + ex.Message; }
        finally { Publish(); }
    }

    private async Task<string[]> ReadPairsAsync(string driver)
    {
        Message = "Проверяю выходы ASIO…";
        var channels = await Task.Run(() => devices!.GetChannels(driver));
        if (channels.Outputs.Length == 0) throw new InvalidOperationException("У драйвера нет выходов.");
        return channels.Pairs;
    }

    private async Task SelectAsync(AsioOutput? next)
    {
        int run = generation;
        Busy = true;
        try
        {
            var pairs = next == null ? [] : next.Driver == selected?.Driver ? Pairs : await ReadPairsAsync(next.Driver);
            if (run != generation) return;
            input.Stop();
            await devices!.SelectOutputAsync(next);
            selected = next;
            Pairs = pairs;
            if (input.Delay != 0) input.Delay = 0;
            SettingsChanged?.Invoke(next == null ? "" : JsonSerializer.Serialize(next));
            Message = "Выход изменён. Проверьте звук и заново измерьте задержку входа.";
        }
        catch (Exception ex) { Message = "Не удалось сменить выход. " + ex.Message; }
        finally { Publish(); }
    }

    private void Publish()
    {
        outputIndex = selected == null ? 0 : Array.IndexOf(drivers, selected.Driver) + 1;
        this.RaisePropertyChanged(nameof(OutputIndex));
        this.RaisePropertyChanged(nameof(UseAsio));
        this.RaisePropertyChanged(nameof(Pairs));
        this.RaisePropertyChanged(nameof(Pair));
        Busy = false;
    }

    private async Task TestAsync()
    {
        if (Busy) return;
        int run = generation;
        Busy = true;
        try
        {
            Message = "Открываю выход…";
            await playback.PlaySessionAsync();
            if (run != generation || !playback.OutputAvailable) return;
            playback.Pluck(69, .65);
            Message = $"{devices?.OutputInfo} · Ля, 440 Гц. Громкость задаёт ползунок «Гитара».";
        }
        catch (Exception ex) { Message = "Не удалось проверить выход. " + ex.Message; }
        finally { Busy = false; }
    }

    private void OnFault(string reason) => UiThread.Run(() =>
    {
        Message = reason;
        Fault?.Invoke(reason);
    });

    public void Leave() => generation++;

    public void Dispose()
    {
        Leave();
        if (devices != null) devices.OutputFault -= OnFault;
    }
}
