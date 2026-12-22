using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia;
using Gamma.Core.Themes;
using Gamma.Core.Theory;
using Gamma.Data;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly TheoryGateway? gateway;
    private readonly CompositeDisposable subscriptions = [];
    private readonly SerialDisposable editSubscription = new();
    private PositionWorkspaceViewModel? workspace;
    private bool isLoading;
    private bool hasWorkspace;
    private bool persistSettings;
    private bool preferEditMode;
    private string bannerText = "";
    private string exportStatus = "";
    private string themeId = ThemeCatalog.DefaultId;

    public MainWindowViewModel()
        : this(null, new SilentTabPlayback())
    {
    }

    public MainWindowViewModel(TheoryGateway? gateway, ITabPlayback playback)
    {
        this.gateway = gateway;
        Catalog = new CatalogViewModel();
        Player = new PlayerBarViewModel(playback);
        ExportSeedCommand = ReactiveCommand.CreateFromTask(ExportSeedAsync);
    }

    public CatalogViewModel Catalog { get; }

    public PlayerBarViewModel Player { get; }

    public ObservableCollection<SelectableItem> Themes { get; } = [];

    public PositionWorkspaceViewModel? Workspace
    {
        get => workspace;
        private set
        {
            this.RaiseAndSetIfChanged(ref workspace, value);
            HasWorkspace = value is not null;
        }
    }

    public bool IsLoading
    {
        get => isLoading;
        private set => this.RaiseAndSetIfChanged(ref isLoading, value);
    }

    public bool HasWorkspace
    {
        get => hasWorkspace;
        private set => this.RaiseAndSetIfChanged(ref hasWorkspace, value);
    }

    public string BannerText
    {
        get => bannerText;
        private set => this.RaiseAndSetIfChanged(ref bannerText, value);
    }

    public string ExportStatus
    {
        get => exportStatus;
        private set => this.RaiseAndSetIfChanged(ref exportStatus, value);
    }

    public ReactiveCommand<Unit, Unit> ExportSeedCommand { get; }

    public string ThemeId
    {
        get => themeId;
        private set => this.RaiseAndSetIfChanged(ref themeId, value);
    }

    public void ReportStartupFailure(string message) =>
        BannerText = "Не удалось открыть базу. " + message;

    public async Task InitializeAsync(Application application)
    {
        if (gateway is null)
        {
            BannerText = "База теории не подключена.";
            return;
        }

        try
        {
            var settings = await gateway.ReadAsync(
                (session, token) => session.Repository.GetUserSettingsAsync(token),
                CancellationToken.None).ConfigureAwait(true);
            var roots = await gateway.ReadAsync(
                (session, token) => session.Repository.GetRootsAsync(token),
                CancellationToken.None).ConfigureAwait(true);
            var categories = await gateway.ReadAsync(
                (session, token) => session.Repository.GetScaleCategoriesAsync(token),
                CancellationToken.None).ConfigureAwait(true);
            var scales = await gateway.ReadAsync(
                (session, token) => session.Repository.GetScalesAsync(token),
                CancellationToken.None).ConfigureAwait(true);
            var positions = await gateway.ReadAsync(
                (session, token) => session.Repository.GetPositionsAsync(token),
                CancellationToken.None).ConfigureAwait(true);

            Player.ApplySettings(settings.Bpm, settings.Loop, settings.Metronome, settings.MusicVolume, settings.ClickSounds);
            foreach (var theme in ThemeCatalog.All)
            {
                var item = new SelectableItem(theme.Id, theme.NameRu, null, OnTheme)
                {
                    Swatch = ThemeManager.Swatch(theme.Id),
                    IsSelected = theme.Id == ThemeCatalog.Parse(settings.ThemeId),
                };
                Themes.Add(item);
            }

            ThemeId = ThemeCatalog.Parse(settings.ThemeId);
            ThemeManager.Apply(application, ThemeId);
            Catalog.Load(roots, categories, scales, positions);
            persistSettings = true;
            Subscribe();
        }
        catch (Exception ex)
        {
            BannerText = "Не удалось открыть базу. " + ex.Message;
        }
    }

    public async ValueTask DisposeAsync()
    {
        subscriptions.Dispose();
        Workspace?.Dispose();
        Player.Dispose();
        if (gateway is not null)
            await gateway.DisposeAsync().ConfigureAwait(false);
    }

    private void Subscribe()
    {
        subscriptions.Add(this.WhenAnyValue(x => x.ThemeId)
            .Skip(1)
            .Subscribe(id =>
            {
                if (Application.Current is { } application)
                    ThemeManager.Apply(application, id);
                _ = SaveSettingAsync(UserSettingKeys.Theme, id);
            }));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.Bpm)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .Subscribe(bpm => _ = SaveSettingAsync(
                UserSettingKeys.Bpm,
                ((int)Math.Round(bpm)).ToString(CultureInfo.InvariantCulture))));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.MusicVolumePercent)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .Subscribe(volume => _ = SaveSettingAsync(
                UserSettingKeys.MusicVolume,
                (volume / 100d).ToString(CultureInfo.InvariantCulture))));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.Loop)
            .Skip(1)
            .Subscribe(loop => _ = SaveSettingAsync(UserSettingKeys.Loop, loop ? "true" : "false")));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.Metronome)
            .Skip(1)
            .Subscribe(metronome => _ = SaveSettingAsync(UserSettingKeys.Metronome, metronome ? "true" : "false")));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.ClickSoundsCsv)
            .Skip(1)
            .Subscribe(sounds => _ = SaveSettingAsync(UserSettingKeys.ClickSounds, sounds)));

        subscriptions.Add(this.WhenAnyValue(x => x.Catalog.LabelMode)
            .Subscribe(mode => Workspace?.Fretboard.SetLabelMode(mode == "degrees")));

        subscriptions.Add(editSubscription);
        subscriptions.Add(this.WhenAnyValue(
                x => x.Catalog.RootId,
                x => x.Catalog.ScaleId,
                x => x.Catalog.PositionId,
                x => x.Catalog.DirectionId)
            .Do(_ => IsLoading = true)
            .Select(_ => Catalog.CreateRequest())
            .Where(static request => request is not null)
            .Select(static request => request!)
            .Select(request => Observable.FromAsync(token => LoadWorkspaceAsync(request, token))
                .Catch<PositionWorkspaceViewModel, OperationCanceledException>(_ => Observable.Empty<PositionWorkspaceViewModel>())
                .Catch<PositionWorkspaceViewModel, Exception>(ex =>
                {
                    UiThread.Run(() =>
                    {
                        IsLoading = false;
                        BannerText = "Не удалось открыть позицию. " + ex.Message;
                    });
                    return Observable.Empty<PositionWorkspaceViewModel>();
                }))
            .Switch()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(AssignWorkspace));

        subscriptions.Add(this.WhenAnyValue(x => x.Workspace)
            .Select(current => current is null
                ? Observable.Return<IReadOnlyList<PlaybackNote>>([])
                : current.Tab.WhenAnyValue(x => x.Notes))
            .Switch()
            .ObserveOn(RxSchedulers.MainThreadScheduler)
            .Subscribe(notes =>
            {
                Player.SetNotes(notes);
                Workspace?.Highlight(Player.CurrentIndex);
            }));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.CurrentIndex)
            .Subscribe(index => Workspace?.Highlight(index)));
    }

    private async Task<PositionWorkspaceViewModel> LoadWorkspaceAsync(WorkspaceRequest request, CancellationToken cancellationToken)
    {
        if (gateway is null)
            throw new InvalidOperationException("База теории не подключена.");

        return await gateway.ReadAsync(
            (session, token) => WorkspaceFactory.CreateAsync(
                session,
                gateway,
                request,
                preferEditMode,
                Player.PreviewAsync,
                token),
            cancellationToken).ConfigureAwait(false);
    }

    private void AssignWorkspace(PositionWorkspaceViewModel next)
    {
        IsLoading = false;
        BannerText = "";
        next.IsEditMode = preferEditMode;
        var previous = Workspace;
        Workspace = next;
        next.Fretboard.SetLabelMode(Catalog.LabelMode == "degrees");
        editSubscription.Disposable = next.WhenAnyValue(x => x.IsEditMode).Subscribe(value => preferEditMode = value);
        previous?.Dispose();
    }

    private void OnTheme(SelectableItem item)
    {
        foreach (var theme in Themes)
            theme.IsSelected = theme.Id == item.Id;
        ThemeId = item.Id;
    }

    private async Task ExportSeedAsync()
    {
        if (gateway is null)
        {
            UiThread.Run(() => ExportStatus = "База теории не подключена.");
            return;
        }

        try
        {
            await gateway.WriteAsync(
                (session, token) => session.ExportSeedAsync(GammaPaths.SeedSqlFile, token),
                CancellationToken.None).ConfigureAwait(false);
            UiThread.Run(() => ExportStatus = "seed.sql записан.");
        }
        catch (Exception ex)
        {
            UiThread.Run(() => ExportStatus = "Не удалось экспортировать seed.sql. " + ex.Message);
        }
    }

    private async Task SaveSettingAsync(string key, string value)
    {
        if (!persistSettings || gateway is null)
            return;

        try
        {
            await gateway.WriteAsync(
                (session, token) => session.Repository.UpdateUserSettingAsync(key, value, token),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            UiThread.Run(() => BannerText = "Не удалось сохранить настройку. " + ex.Message);
        }
    }
}
