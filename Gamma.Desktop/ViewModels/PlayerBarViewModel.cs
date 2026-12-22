using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public enum PlayerStatus
{
    Idle,
    Playing,
    Paused,
}

public sealed class PlayerBarViewModel : ViewModelBase, IDisposable
{
    private readonly ITabPlayback playback;
    private PlaybackNote[] notes = [];
    private PlayerStatus status = PlayerStatus.Idle;
    private int currentIndex = -1;
    private double bpm = 80;
    private bool loop = true;
    private bool metronome;
    private double musicVolumePercent = 80;
    private string clickSoundsCsv = "click";
    private string playPauseText = "Играть";
    private bool isPlaying;

    public PlayerBarViewModel(ITabPlayback playback)
    {
        this.playback = playback;
        playback.IndexChanged += OnIndexChanged;
        foreach (var sound in ClickSoundCatalog.All)
            ClickSounds.Add(new SelectableItem(sound.Id, sound.Name, null, ToggleClick));
        TogglePlayPauseCommand = ReactiveCommand.CreateFromTask(TogglePlayPauseAsync);
        StopCommand = ReactiveCommand.CreateFromTask(StopAsync);
    }

    public ObservableCollection<SelectableItem> ClickSounds { get; } = [];

    public ReactiveCommand<Unit, Unit> TogglePlayPauseCommand { get; }

    public ReactiveCommand<Unit, Unit> StopCommand { get; }

    public int CurrentIndex
    {
        get => currentIndex;
        private set => this.RaiseAndSetIfChanged(ref currentIndex, value);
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
            this.RaiseAndSetIfChanged(ref bpm, next);
            playback.SetTempo(next);
            this.RaisePropertyChanged(nameof(TempoText));
        }
    }

    public bool Loop
    {
        get => loop;
        set
        {
            this.RaiseAndSetIfChanged(ref loop, value);
            playback.SetLoop(value);
        }
    }

    public bool Metronome
    {
        get => metronome;
        set
        {
            this.RaiseAndSetIfChanged(ref metronome, value);
            playback.SetMetronome(value);
        }
    }

    public double MusicVolumePercent
    {
        get => musicVolumePercent;
        set
        {
            var next = Math.Clamp(Math.Round(value), 0, 100);
            this.RaiseAndSetIfChanged(ref musicVolumePercent, next);
            playback.SetMusicVolume(next / 100d);
            this.RaisePropertyChanged(nameof(VolumeText));
        }
    }

    public string ClickSoundsCsv
    {
        get => clickSoundsCsv;
        private set => this.RaiseAndSetIfChanged(ref clickSoundsCsv, value);
    }

    public string TempoText => $"Темп {Bpm.ToString("0", CultureInfo.InvariantCulture)}";

    public string VolumeText => $"Громкость {MusicVolumePercent.ToString("0", CultureInfo.InvariantCulture)}%";

    public void ApplySettings(int bpmValue, bool loopValue, bool metronomeValue, double volume, IReadOnlyList<string> clickSounds)
    {
        Bpm = bpmValue;
        Loop = loopValue;
        Metronome = metronomeValue;
        MusicVolumePercent = volume * 100d;
        ApplyClickSounds(clickSounds);
        this.RaisePropertyChanged(nameof(TempoText));
        this.RaisePropertyChanged(nameof(VolumeText));
    }

    public void SetNotes(IReadOnlyList<PlaybackNote> value)
    {
        notes = value.ToArray();
        if (status == PlayerStatus.Idle && CurrentIndex < 0)
            return;

        SetStatus(PlayerStatus.Idle);
        CurrentIndex = -1;
        _ = playback.StopSessionAsync();
    }

    public void TogglePlayPause() => _ = TogglePlayPauseAsync();

    public async Task PreviewAsync(int midi)
    {
        await playback.PlaySessionAsync().ConfigureAwait(false);
        playback.SetMusicVolume(MusicVolumePercent / 100d);
        playback.Pluck(midi, 0.7);
    }

    public void Dispose()
    {
        playback.IndexChanged -= OnIndexChanged;
        if (playback is IDisposable disposable)
            disposable.Dispose();
    }

    private void OnIndexChanged(int index) => UiThread.Run(() => ApplyIndex(index));

    private void ApplyIndex(int index)
    {
        if (status != PlayerStatus.Playing)
            return;

        if (index < 0)
        {
            SetStatus(PlayerStatus.Idle);
            CurrentIndex = -1;
            return;
        }

        CurrentIndex = index;
    }

    private async Task TogglePlayPauseAsync()
    {
        if (IsPlaying)
        {
            Pause();
            return;
        }

        await playback.PlaySessionAsync().ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(StartFromUi);
    }

    private void StartFromUi()
    {
        playback.SetMusicVolume(MusicVolumePercent / 100d);
        playback.SetMetronome(Metronome);
        playback.SetClickSounds(SelectedIds());
        if (notes.Length == 0)
            return;

        var resume = status == PlayerStatus.Paused;
        if (!resume)
            CurrentIndex = -1;
        SetStatus(PlayerStatus.Playing);
        playback.BeginSequence(notes.Select(note => note.Midi).ToArray(), Bpm, Loop, resume);
    }

    private void Pause()
    {
        playback.Pause();
        SetStatus(PlayerStatus.Paused);
    }

    private async Task StopAsync()
    {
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

        playback.PreviewClick(item.Id);
        PublishClicks();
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
        PlayPauseText = IsPlaying ? "Пауза" : "Играть";
        this.RaisePropertyChanged(nameof(TempoText));
        this.RaisePropertyChanged(nameof(VolumeText));
    }

}
