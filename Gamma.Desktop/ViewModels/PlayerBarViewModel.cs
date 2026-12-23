using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using Gamma.Core.Theory;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public enum PlayerStatus
{
    Idle,
    Playing,
    Paused,
}

public sealed partial class PlayerBarViewModel : ViewModelBase, IDisposable
{
    private readonly ITabPlayback playback;
    private readonly GuitarInputViewModel input;
    private PlaybackNote[] notes = [];
    private PlayerStatus status = PlayerStatus.Idle;
    private int currentIndex = -1;
    private double bpm = 80;
    private bool loop = true;
    private int pauseBars;
    private bool metronome;
    private int metronomeDivisionIndex;
    private double musicVolumePercent = UserSettingDefaults.MusicVolume * 100;
    private double clickVolumePercent = UserSettingDefaults.ClickVolume * 100;
    private string clickSoundsCsv = "click";
    private string playPauseText = "Играть";
    private bool isPlaying;
    private int generation;
    private bool hasNotes;

    public PlayerBarViewModel(ITabPlayback playback, GuitarInputViewModel input)
    {
        this.playback = playback;
        this.input = input;
        input.Attack += OnAttack;
        input.Fault += OnFault;
        playback.Pulse += OnPulse;
        evaluation.Tick += EvaluatePending;
        playback.IndexChanged += OnIndexChanged;
        foreach (var sound in ClickSoundCatalog.All)
            ClickSounds.Add(new SelectableItem(sound.Id, sound.Name, null, ToggleClick));
        TogglePlayPauseCommand = ReactiveCommand.CreateFromTask(TogglePlayPauseAsync);
        PreviewMetronomeCommand = ReactiveCommand.CreateFromTask(() => PreviewClickAsync(null));
        IndependentCommand = ReactiveCommand.Create(() => { ModeIndex = 0; });
        StopCommand = ReactiveCommand.CreateFromTask(StopAsync);
    }

    public ObservableCollection<SelectableItem> ClickSounds { get; } = [];

    public ReactiveCommand<Unit, Unit> TogglePlayPauseCommand { get; }

    public ReactiveCommand<Unit, Unit> PreviewMetronomeCommand { get; }

    public ReactiveCommand<Unit, Unit> IndependentCommand { get; }

    public ReactiveCommand<Unit, Unit> StopCommand { get; }

    public int CurrentIndex
    {
        get => currentIndex;
        private set => this.RaiseAndSetIfChanged(ref currentIndex, value);
    }

    public bool HasNotes
    {
        get => hasNotes;
        private set => this.RaiseAndSetIfChanged(ref hasNotes, value);
    }

    public bool IsPlaying
    {
        get => isPlaying;
        private set => this.RaiseAndSetIfChanged(ref isPlaying, value);
    }

    public string PlayPauseText
    {
        get => playPauseText;
        private set => this.RaiseAndSetIfChanged(ref playPauseText, value);
    }

    public double Bpm
    {
        get => bpm;
        set
        {
            var next = Math.Clamp(Math.Round(value), 48, 160);
            if (next != bpm) CancelTempo();
            this.RaiseAndSetIfChanged(ref bpm, next);
            playback.SetTempo(next);
            this.RaisePropertyChanged(nameof(TempoText));
            this.RaisePropertyChanged(nameof(LiveBpm));
            this.RaisePropertyChanged(nameof(RampHint));
        }
    }

    public bool Loop
    {
        get => loop;
        set
        {
            if (loop != value) CancelTempo();
            this.RaiseAndSetIfChanged(ref loop, value);
            playback.SetLoop(value, PauseBars);
            this.RaisePropertyChanged(nameof(CanSetPause));
        }
    }

    public bool CanSetPause => Loop && !Study;
    private bool guided;
    public bool Guided
    {
        get => guided;
        internal set
        {
            this.RaiseAndSetIfChanged(ref guided, value);
            this.RaisePropertyChanged(nameof(CanChangeBpm));
        }
    }
    public IReadOnlyList<string> PauseChoices { get; } =
        ["Без паузы", "1 такт", "2 такта", "3 такта", "4 такта", "5 тактов", "6 тактов", "7 тактов", "8 тактов"];

    public int PauseBars
    {
        get => pauseBars;
        set
        {
            if (value < 0 || value >= PauseChoices.Count) return;
            this.RaiseAndSetIfChanged(ref pauseBars, value);
            playback.SetLoop(Loop, value);
        }
    }

    public bool Metronome
    {
        get => metronome;
        set
        {
            this.RaiseAndSetIfChanged(ref metronome, value);
            ApplyMetronome();
        }
    }

    public int MetronomeDivisionIndex
    {
        get => metronomeDivisionIndex;
        set
        {
            if (value is not (0 or 1)) return;
            this.RaiseAndSetIfChanged(ref metronomeDivisionIndex, value);
            ApplyMetronome();
        }
    }

    private void ApplyMetronome() => playback.SetMetronome(Metronome, MetronomeDivisionIndex == 1);

    public double MusicVolumePercent
    {
        get => musicVolumePercent;
        set
        {
            var next = Math.Clamp(Math.Round(value), 0, 100);
            this.RaiseAndSetIfChanged(ref musicVolumePercent, next);
            playback.SetMusicVolume(next / 100d);
        }
    }

    public double ClickVolumePercent
    {
        get => clickVolumePercent;
        set
        {
            var next = Math.Clamp(Math.Round(value), 0, 100);
            this.RaiseAndSetIfChanged(ref clickVolumePercent, next);
            playback.SetClickVolume(next / 100d);
        }
    }

    public string ClickSoundsCsv
    {
        get => clickSoundsCsv;
        private set => this.RaiseAndSetIfChanged(ref clickSoundsCsv, value);
    }

    public string TempoText => $"Темп {LiveBpm.ToString("0", CultureInfo.InvariantCulture)}";

    public void ApplySettings(UserSettingsEntity settings)
    {
        PauseBars = settings.PauseBars;
        Bpm = settings.Bpm;
        Loop = settings.Loop;
        MetronomeDivisionIndex = settings.MetronomeEighths ? 1 : 0;
        Metronome = settings.Metronome;
        MusicVolumePercent = settings.MusicVolume * 100d;
        ClickVolumePercent = settings.ClickVolume * 100d;
        ApplyClickSounds(settings.ClickSounds);
    }

    public void SetNotes(IReadOnlyList<PlaybackNote> value, bool preservePosition = false, bool versionChanged = false)
    {
        if (preservePosition && notes.Select(n => (n.StringIndex, n.Fret, n.Midi))
            .SequenceEqual(value.Select(n => (n.StringIndex, n.Fret, n.Midi))))
        {
            // Keep the paused cursor, but keep the score of the old fingering separate.
            if (versionChanged)
            {
                EndPractice();
                ClearScores?.Invoke();
                Feedback = "";
            }
            notes = value.ToArray();
            return;
        }

        generation++;
        EndPractice();
        ClearScores?.Invoke();
        Feedback = "";
        notes = value.ToArray();
        HasNotes = notes.Length != 0;
        if (status == PlayerStatus.Idle && CurrentIndex < 0)
            return;

        SetStatus(PlayerStatus.Idle);
        CurrentIndex = -1;
        _ = playback.StopSessionAsync();
    }

    public void TogglePlayPause() => _ = TogglePlayPauseAsync();

    public async Task PreviewAsync(int midi)
    {
        if (Checking && IsPlaying) return;
        var run = generation;
        await playback.PlaySessionAsync().ConfigureAwait(false);
        if (run != generation) return;
        playback.SetMusicVolume(MusicVolumePercent / 100d);
        playback.Pluck(midi, 0.7);
    }

    public void Dispose()
    {
        generation++;
        EndPractice();
        input.Attack -= OnAttack;
        input.Fault -= OnFault;
        playback.Pulse -= OnPulse;
        evaluation.Tick -= EvaluatePending;
        playback.IndexChanged -= OnIndexChanged;
        if (playback is IDisposable disposable)
            disposable.Dispose();
    }

    private void OnIndexChanged(int index)
    {
        var run = Volatile.Read(ref generation);
        UiThread.Run(() =>
        {
            if (run == generation)
                ApplyIndex(index);
        });
    }

    private void ApplyIndex(int index)
    {
        if (status != PlayerStatus.Playing)
            return;

        if (index < 0)
        {
            if (Timed && awaiting.Count > 0) ending = true;
            else Complete();
            return;
        }

        CurrentIndex = index;
    }

    internal async Task TogglePlayPauseAsync()
    {
        if (IsPlaying)
        {
            Pause();
            return;
        }

        if (!HasNotes)
            return;
        var start = ++generation;
        if (Checking)
        {
            Feedback = "Открываю вход…";
            if (!await input.StartAsync(false) || start != generation) return;
        }
        await playback.PlaySessionAsync().ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (start != generation) return;
            if (Timed && !playback.OutputAvailable)
            {
                input.Stop();
                Feedback = "Нет звука для отсчёта. Проверьте выход в настройках.";
                return;
            }
            StartFromUi();
        });
    }

    private void StartFromUi()
    {
        playback.SetMusicVolume(MusicVolumePercent / 100d);
        playback.SetClickVolume(ClickVolumePercent / 100d);
        ApplyMetronome();
        playback.SetClickSounds(SelectedIds());
        if (notes.Length == 0)
            return;

        var resume = status == PlayerStatus.Paused;
        if (!resume)
            CurrentIndex = -1;
        SetStatus(PlayerStatus.Playing);
        BeginPractice(resume);
    }

    public void Pause()
    {
        generation++;
        if (!IsPlaying)
        {
            if (Checking) input.Stop();
            return;
        }
        SuspendPractice();
        playback.Pause();
        SetStatus(PlayerStatus.Paused);
    }

    private async Task StopAsync()
    {
        generation++;
        EndPractice();
        SetStatus(PlayerStatus.Idle);
        CurrentIndex = -1;
        await playback.StopSessionAsync().ConfigureAwait(false);
    }

    private void ToggleClick(SelectableItem item)
    {
        var selectedCount = ClickSounds.Count(sound => sound.IsSelected);
        if (item.IsSelected)
        {
            if (selectedCount <= 1)
                return;
            item.IsSelected = false;
        }
        else
        {
            item.IsSelected = true;
        }

        PublishClicks();
        _ = PreviewClickAsync(item.Id);
    }

    private async Task PreviewClickAsync(string? id)
    {
        if (Checking && IsPlaying) return;
        var run = generation;
        await playback.PlaySessionAsync().ConfigureAwait(false);
        if (run != generation) return;
        if (id == null) playback.PreviewMetronome();
        else playback.PreviewClick(id);
    }

    private void ApplyClickSounds(IReadOnlyList<string> ids)
    {
        var selected = ids.Where(ClickSoundCatalog.IsKnown).ToHashSet(StringComparer.Ordinal);
        if (selected.Count == 0)
            selected.Add("click");
        foreach (var item in ClickSounds)
            item.IsSelected = selected.Contains(item.Id);
        PublishClicks();
    }

    private void PublishClicks()
    {
        var ids = SelectedIds();
        ClickSoundsCsv = string.Join(',', ids);
        playback.SetClickSounds(ids);
    }

    private string[] SelectedIds() =>
        ClickSounds.Where(sound => sound.IsSelected).Select(sound => sound.Id).ToArray();

    private void SetStatus(PlayerStatus value)
    {
        status = value;
        IsPlaying = value == PlayerStatus.Playing;
        PlayPauseText = value switch
        {
            PlayerStatus.Playing => "Пауза",
            PlayerStatus.Paused => "Продолжить",
            _ => "Играть",
        };
        this.RaisePropertyChanged(nameof(TempoText));
    }

}
