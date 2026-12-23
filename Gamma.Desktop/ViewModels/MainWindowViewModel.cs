using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Avalonia;
using Gamma.Core.Themes;
using Gamma.Core.Theory;
using Gamma.Data;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly TheoryGateway? gateway;
    private readonly CompositeDisposable subscriptions = [];
    private readonly Subject<Unit> closing = new();
    private PositionWorkspaceViewModel? workspace;
    private PracticeWorkspaceViewModel? exercise;
    private EditorViewModel? editor;
    private CancellationTokenSource? loading;
    private bool isLoading;
    private bool isSaving;
    private bool refreshRequired;
    private bool persistSettings;
    private bool restoring;
    private string bannerText = "";
    private string exportStatus = "";
    private string themeId = ThemeCatalog.DefaultId;
    private string section = "practice";
    private string? pendingSection;
    private string rootId = "";
    private int positionIndex = -1;
    private int directionIndex;
    private bool degrees;

    public MainWindowViewModel() : this(null, new SilentTabPlayback()) { }

    public MainWindowViewModel(TheoryGateway? gateway, ITabPlayback playback, Func<Gamma.Audio.Input.IGuitarCapture>? inputFactory = null)
    {
        this.gateway = gateway;
        Input = new GuitarInputViewModel(playback, inputFactory);
        Output = new AudioOutputViewModel(playback, Input);
        Player = new PlayerBarViewModel(playback, Input);
        Rhythm = new RhythmViewModel(playback, Input, round => gateway?.WriteAsync(
            (s, ct) => s.Practice.AppendRhythmAsync(round, ct), CancellationToken.None) ?? Task.CompletedTask);
        Chords = new ChordTrainerViewModel(playback, Input);
        Chords.ChordChecked += () => _ = SaveChordCheckAsync();
        Output.Fault += reason =>
        {
            if (IsSettings) return;
            if (Player.IsPlaying) Player.Pause();
            if (Rhythm.Running) Rhythm.Pause();
            BannerText = reason + " Проверьте выход звука в настройках.";
        };
        ChordGuideCommand = ReactiveCommand.Create(() =>
        {
            Navigate("chords");
            if (IsChords) Chords.OpenTheory(false);
        });
        Progress = new ProgressViewModel(RecallAsync, RepeatWeak);
        Profile = new MusicianProfileViewModel(StartProgramAsync, OpenSkillAsync);
        Rhythm.ProgramsRequested += () =>
        {
            Profile.ShowRhythmPrograms();
            Navigate("profile");
        };
        Player.SessionFinished += OnSessionFinished;
        ProgressCommand = ReactiveCommand.CreateFromTask(ShowProgressAsync);
        ReturnCommand = ReactiveCommand.Create(ReturnToExercise);
        Player.Started += OnStartRound;
        Player.RoundFinished += RecordRound;
        Player.StepScored += result =>
        {
            if (Exercise?.Tab is not { } tab) return;
            int column = tab.Start + result.Index;
            if ((uint)column < (uint)tab.Columns.Count) tab.Columns[column].Result = result.Mark;
        };
        Player.ClearScores += () =>
        {
            Reward = "";
            if (Exercise?.Tab is { } tab)
                foreach (var column in tab.Columns) column.Result = "";
        };
        ExportSeedCommand = ReactiveCommand.CreateFromTask(ExportSeedAsync);
        NavigateCommand = ReactiveCommand.Create<string>(Navigate);
        TrainCommand = ReactiveCommand.CreateFromTask(TrainAsync);
        LabelCommand = ReactiveCommand.Create<string>(mode =>
        {
            Degrees = mode == "degrees";
            Fingers = mode == "fingers";
            this.RaisePropertyChanged(nameof(NotesMode));
            UpdateLabels();
        });
        FragmentCommand = ReactiveCommand.Create(() => Exercise?.Tab.ToggleFragment());
        DrillTempoCommand = ReactiveCommand.Create(() => { Player.Bpm = SelectedDrill.Bpm; });
        DrillLabelCommand = ReactiveCommand.Create<string>(mode => { DrillFingers = mode == "fingers"; });
        ExplainCommand = ReactiveCommand.Create(() =>
        {
            if (Workspace is null) return;
            Catalog.ShowExercise(Workspace.Request);
            Navigate("theory");
        });
        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        RefreshCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            await RefreshAsync();
            if (!RefreshRequired)
                FinishDraft(null);
        });
        CancelCommand = ReactiveCommand.Create(CancelDraft);
        StayCommand = ReactiveCommand.Create(() => { PendingSection = null; });
        DismissCommand = ReactiveCommand.Create(() => { BannerText = ""; });
    }

    public CatalogViewModel Catalog { get; } = new();
    public GuitarInputViewModel Input { get; }
    public AudioOutputViewModel Output { get; }
    public PlayerBarViewModel Player { get; }
    public RhythmViewModel Rhythm { get; }
    public ChordTrainerViewModel Chords { get; }
    public ReactiveCommand<Unit, Unit> ChordGuideCommand { get; }
    public ObservableCollection<SelectableItem> Themes { get; } = [];
    public IReadOnlyList<string> Directions { get; } = ["Вверх и вниз", "Вверх", "Вниз"];
    public ReactiveCommand<Unit, Unit> ExportSeedCommand { get; }
    public ReactiveCommand<string, Unit> NavigateCommand { get; }
    public ReactiveCommand<Unit, Unit> TrainCommand { get; }
    public ReactiveCommand<string, Unit> LabelCommand { get; }
    public ReactiveCommand<Unit, Unit> SaveCommand { get; }
    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
    public ReactiveCommand<Unit, Unit> StayCommand { get; }
    public ReactiveCommand<Unit, Unit> DismissCommand { get; }
    public event Action? CloseRequested;

    public PositionWorkspaceViewModel? Workspace
    {
        get => workspace;
        private set => this.RaiseAndSetIfChanged(ref workspace, value);
    }

    public PracticeWorkspaceViewModel? Exercise
    {
        get => exercise;
        private set => this.RaiseAndSetIfChanged(ref exercise, value);
    }

    public EditorViewModel? Editor
    {
        get => editor;
        private set => this.RaiseAndSetIfChanged(ref editor, value);
    }

    public bool IsLoading
    {
        get => isLoading;
        private set => this.RaiseAndSetIfChanged(ref isLoading, value);
    }

    public bool IsSaving
    {
        get => isSaving;
        private set => this.RaiseAndSetIfChanged(ref isSaving, value);
    }

    public bool RefreshRequired
    {
        get => refreshRequired;
        private set => this.RaiseAndSetIfChanged(ref refreshRequired, value);
    }

    public bool Degrees
    {
        get => degrees;
        private set => this.RaiseAndSetIfChanged(ref degrees, value);
    }

    public string BannerText
    {
        get => bannerText;
        private set
        {
            this.RaiseAndSetIfChanged(ref bannerText, value);
            this.RaisePropertyChanged(nameof(HasBanner));
        }
    }

    public bool HasBanner => !string.IsNullOrEmpty(BannerText);

    public string ExportStatus
    {
        get => exportStatus;
        private set => this.RaiseAndSetIfChanged(ref exportStatus, value);
    }

    public string ThemeId
    {
        get => themeId;
        private set => this.RaiseAndSetIfChanged(ref themeId, value);
    }

    public string RootId
    {
        get => rootId;
        set
        {
            if (value is null || value == rootId || !Catalog.RootNames.Contains(value))
                return;
            this.RaiseAndSetIfChanged(ref rootId, value);
            ChangeExercise();
        }
    }

    public int PositionIndex
    {
        get => positionIndex;
        set
        {
            if (value == positionIndex || value < 0 || value >= visiblePositions.Length)
                return;
            this.RaiseAndSetIfChanged(ref positionIndex, value);
            ChangeExercise();
        }
    }

    public int DirectionIndex
    {
        get => directionIndex;
        set
        {
            if (value == directionIndex || value < 0 || value >= Directions.Count)
                return;
            this.RaiseAndSetIfChanged(ref directionIndex, value);
            ChangeExercise();
        }
    }

    public bool IsLibrary => section == "library";
    public bool IsTheory => section == "theory";
    public bool IsPractice => section == "practice";
    public bool IsDrills => section == "drills";
    public bool HasPlayer => IsPractice || IsDrills || IsWorkout;
    public bool IsRhythm => section == "rhythm";
    public bool IsChords => section == "chords";
    public bool IsEditor => section == "editor";
    public bool IsSettings => section == "settings";
    public bool ConfirmLeave => pendingSection is not null;
    private string? PendingSection
    {
        set
        {
            pendingSection = value;
            this.RaisePropertyChanged(nameof(ConfirmLeave));
        }
    }

    public void Navigate(string target)
    {
        if (target == section || IsSaving || ConfirmLeave || RefreshRequired)
            return;
        if (Editor?.IsDirty == true)
        {
            PendingSection = target;
            return;
        }
        if (target is "editor" or "drills" or "profile" && (Workspace is null || IsLoading))
            return;
        if (target == "workout" && Workout == null) return;
        if (HasPlayer)
            Player.Pause();
        if (IsWorkout) EndProgram();
        if (IsProfile) profileLoading?.Cancel();
        if (IsSettings)
        {
            Output.Leave();
            Input.Stop();
        }
        if (IsRhythm) Rhythm.Leave();
        if (IsChords) Chords.CloseTheory();
        Progress.Visible = false;

        if (target == "drills")
        {
            if (drillWorkspace == null)
                SetDrill(WorkspaceFactory.CreateDrill(Workspace!.Data.Tuning, SelectedDrill,
                    Math.Min(DrillStart, LastDrillStart), Player.PreviewAsync));
            BindExercise(drillWorkspace!, false);
        }
        else if (IsDrills && Workspace != null)
            BindExercise(Workspace, false);

        Editor = target == "editor" ? new EditorViewModel(Workspace!) : null;
        section = target;
        if (IsProfile) _ = RefreshProfileAsync();
        if (IsSettings) _ = Output.RefreshAsync();
        foreach (var name in new[] { nameof(IsLibrary), nameof(IsTheory), nameof(IsPractice), nameof(IsDrills),
            nameof(HasPlayer), nameof(IsProfile), nameof(InProfile), nameof(IsWorkout),
            nameof(IsRhythm), nameof(IsChords), nameof(IsEditor), nameof(IsSettings) })
            this.RaisePropertyChanged(name);
    }

    public bool CanClose()
    {
        if (IsSaving)
            return false;
        if (Editor?.IsDirty != true)
            return true;
        PendingSection = "close";
        return false;
    }

    private void FinishDraft(string? destination)
    {
        PendingSection = null;
        Editor = destination is null && Workspace is not null ? new EditorViewModel(Workspace) : null;
        if (destination == "close")
            CloseRequested?.Invoke();
        else if (destination is not null)
            Navigate(destination);
    }

    private void CancelDraft() => FinishDraft(pendingSection);

    private async Task SaveAsync()
    {
        if (gateway is null || Editor is not { IsDirty: true } draft || Workspace is null || IsSaving)
            return;
        var destination = pendingSection;
        PendingSection = null;
        IsSaving = true;
        try
        {
            var edit = draft.ReadEdit();
            await gateway.WriteAsync((s, ct) => s.Repository.SaveExerciseAsync(edit, ct), CancellationToken.None);
        }
        catch (Exception ex)
        {
            draft.Message = "Не удалось сохранить. " + ex.Message;
            IsSaving = false;
            return;
        }

        // A successful write must never be resubmitted if refreshing the UI fails.
        Editor = null;
        await RefreshAsync();
        if (!RefreshRequired)
        {
            FinishDraft(destination);
            if (Editor is not null)
                Editor.Message = "Изменения сохранены";
        }
    }

    private async Task RefreshAsync()
    {
        if (gateway is null || Workspace is null)
            return;
        IsSaving = true;
        try
        {
            var request = Workspace.Request with { Degrees = Degrees };
            var fresh = await gateway.ReadAsync(async (s, ct) =>
                (Scales: await s.Repository.GetScalesAsync(ct),
                 Position: await WorkspaceFactory.CreateAsync(s, request, Player.PreviewAsync, ct)),
                CancellationToken.None);
            Catalog.Refresh(fresh.Scales, fresh.Position.Lessons);
            Chords.Theory.Load(fresh.Position.Lessons);
            ApplyWorkspace(fresh.Position, preservePosition: true);
            RefreshRequired = false;
        }
        catch (Exception ex)
        {
            RefreshRequired = true;
            BannerText = "Изменения сохранены. Не удалось обновить экран. " + ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    public void ReportStartupFailure(string message) => BannerText = "Не удалось открыть базу. " + message;

    public async Task InitializeAsync(Application application)
    {
        if (gateway is null)
        {
            BannerText = "База теории не подключена.";
            return;
        }
        try
        {
            var initial = await gateway.ReadAsync(async (s, ct) =>
            {
                var repo = s.Repository;
                return (Roots: await repo.GetRootsAsync(ct), Categories: await repo.GetScaleCategoriesAsync(ct),
                    Scales: await repo.GetScalesAsync(ct), Positions: await repo.GetPositionsAsync(ct),
                    Tuning: await repo.GetDefaultTuningAsync(ct), Intervals: await repo.GetIntervalNamesAsync(ct),
                    Lessons: await repo.GetLessonsAsync(ct), Settings: await repo.GetUserSettingsAsync(ct));
            }, CancellationToken.None);
            Catalog.Load(initial.Roots, initial.Categories, initial.Scales, initial.Positions,
                initial.Tuning, initial.Intervals, initial.Lessons);
            Chords.Theory.Load(initial.Lessons);
            var settings = initial.Settings;
            Profile.Name = settings.Musician;
            Player.ApplySettings(settings);
            Input.Restore(settings.Input);
            Input.SettingsChanged += json => _ = SaveSettingAsync("local.input", json);
            await Output.RestoreAsync(settings.Output);
            Output.SettingsChanged += json => _ = SaveSettingAsync(UserSettingKeys.Output, json);
            Chords.Restore(settings.Chords);
            Chords.SettingsChanged += json => _ = SaveSettingAsync(UserSettingKeys.Chords, json);
            Simplified = settings.Simplified;
            ThemeId = ThemeCatalog.Parse(settings.ThemeId);
            foreach (var theme in ThemeCatalog.All)
                Themes.Add(new SelectableItem(theme.Id, theme.NameRu, null, OnTheme)
                {
                    Swatch = ThemeManager.Swatch(theme.Id),
                    IsSelected = theme.Id == ThemeId,
                });
            ThemeManager.Apply(application, ThemeId);
            persistSettings = true;
            Subscribe();
            var position = Catalog.Positions.FirstOrDefault(p => p.Id == PositionIds.One) ?? Catalog.Positions.First();
            await LoadAsync(new(Catalog.Root, Catalog.ScaleId, position.Id, RunDirection.Both, false));
        }
        catch (Exception ex)
        {
            ReportStartupFailure(ex.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (subscriptions.IsDisposed)
            return;

        // Complete the slider streams so Throttle emits the last value before the session closes.
        closing.OnNext(Unit.Default);
        subscriptions.Dispose();
        closing.Dispose();
        loading?.Cancel();
        profileLoading?.Cancel();
        Workout?.Dispose();
        Workout = null;
        Chords.Dispose();
        Output.Dispose();
        Input.Stop();
        Rhythm.Dispose();
        Player.Dispose();
        if (gateway is not null)
            await gateway.DisposeAsync().ConfigureAwait(false);
    }

    private void Subscribe()
    {
        subscriptions.Add(Observable.Interval(TimeSpan.FromMinutes(1)).Subscribe(_ => UiThread.Run(() =>
        {
            if (IsProfile) Profile.RefreshExperienceIfDue(DateTimeOffset.UtcNow);
        })));
        subscriptions.Add(this.WhenAnyValue(x => x.Profile.Name)
            .Skip(1)
            .TakeUntil(closing)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .Subscribe(name => _ = SaveSettingAsync(UserSettingKeys.Musician, name.Trim())));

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
            .Where(_ => !Player.Guided)
            .TakeUntil(closing)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .Subscribe(bpm => _ = SaveSettingAsync(
                UserSettingKeys.Bpm,
                ((int)Math.Round(bpm)).ToString(CultureInfo.InvariantCulture))));

        SubscribeVolume(this.WhenAnyValue(x => x.Player.MusicVolumePercent), UserSettingKeys.MusicVolume);
        SubscribeVolume(this.WhenAnyValue(x => x.Player.ClickVolumePercent), UserSettingKeys.ClickVolume);

        subscriptions.Add(this.WhenAnyValue(x => x.Player.PauseBars)
            .Skip(1)
            .Subscribe(bars => _ = SaveSettingAsync(UserSettingKeys.PauseBars, bars.ToString(CultureInfo.InvariantCulture))));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.Loop)
            .Skip(1)
            .Where(_ => !Player.Guided)
            .Subscribe(loop => _ = SaveSettingAsync(UserSettingKeys.Loop, loop ? "true" : "false")));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.MetronomeDivisionIndex)
            .Skip(1)
            .Subscribe(index => _ = SaveSettingAsync(UserSettingKeys.MetronomeEighths, index == 1 ? "true" : "false")));
        subscriptions.Add(this.WhenAnyValue(x => x.Player.Metronome)
            .Skip(1)
            .Where(_ => !Player.Guided)
            .Subscribe(metronome => _ = SaveSettingAsync(UserSettingKeys.Metronome, metronome ? "true" : "false")));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.ClickSoundsCsv)
            .Skip(1)
            .Subscribe(sounds => _ = SaveSettingAsync(UserSettingKeys.ClickSounds, sounds)));

        subscriptions.Add(this.WhenAnyValue(x => x.Player.CurrentIndex)
            .Subscribe(index => Exercise?.Highlight(index)));
    }

    private void SubscribeVolume(IObservable<double> changes, string key)
    {
        subscriptions.Add(changes.Skip(1)
            .TakeUntil(closing)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .Subscribe(volume => _ = SaveSettingAsync(key, (volume / 100d).ToString(CultureInfo.InvariantCulture))));
    }

    private void ChangeExercise()
    {
        if (restoring || Workspace is null)
            return;
        var direction = DirectionIndex switch { 1 => RunDirection.Up, 2 => RunDirection.Down, _ => RunDirection.Both };
        var root = Catalog.Roots.First(r => r.Id == RootId);
        var position = visiblePositions[PositionIndex].Id;
        if (Upper && PositionCatalog.BaseId(Workspace.Request.PositionId) == position)
            position = Workspace.Request.PositionId;
        _ = LoadAsync(new(root, Workspace.Request.ScaleId, position, direction, Degrees));
    }

    private async Task TrainAsync()
    {
        if (Workspace is null || IsLoading)
            return;
        var wanted = Workspace.Request.PositionId;
        if (Catalog.ScaleId != Workspace.Request.ScaleId)
        {
            bool seven = PositionBuilder.IsSeven(Catalog.Scale(Catalog.ScaleId));
            if (wanted != PositionIds.Neck && seven != (wanted.StartsWith("caged-") || wanted.StartsWith("3nps-")))
                wanted = seven ? "caged-e" : PositionIds.One;
        }
        var request = Workspace.Request with { ScaleId = Catalog.ScaleId, Root = Catalog.Root,
            PositionId = wanted, Degrees = Degrees };
        if (await LoadAsync(request))
            Navigate("practice");
    }

    private void SetSelectors(WorkspaceRequest request)
    {
        restoring = true;
        RootId = request.Root.Id;
        SetForms(request);
        DirectionIndex = request.Direction switch { RunDirection.Up => 1, RunDirection.Down => 2, _ => 0 };
        this.RaisePropertyChanged(nameof(RootId));
        this.RaisePropertyChanged(nameof(PositionIndex));
        this.RaisePropertyChanged(nameof(DirectionIndex));
        restoring = false;
    }

    private void ApplyWorkspace(PositionWorkspaceViewModel next, bool preservePosition)
    {
        SetSelectors(next.Request);
        Workspace = next;
        UpdateLabels();
        if (Zoom) next.Fretboard.SetZoom(true);
        CanTranspose = next.Request.PositionId != PositionIds.Neck && (Upper ||
            TheoryCalculator.CalculateCells(next.Data.Scale, next.Request.Root.PitchClass,
                next.Request.PositionId + PositionCatalog.Upper, next.Data.Tuning, next.Shape, []).Count > 0);
        this.RaisePropertyChanged(nameof(CanTranspose));
        this.RaisePropertyChanged(nameof(Upper));
        if (!IsDrills) BindExercise(next, preservePosition);
        BannerText = "";
    }

    private async Task<bool> LoadAsync(WorkspaceRequest request)
    {
        if (gateway is null)
            return false;
        loading?.Cancel();
        using var source = new CancellationTokenSource();
        loading = source;
        IsLoading = true;
        Player.Pause();
        try
        {
            var next = await gateway.ReadAsync(
                (s, ct) => WorkspaceFactory.CreateAsync(s, request, Player.PreviewAsync, ct), source.Token);
            if (source.IsCancellationRequested)
                return false;
            ApplyWorkspace(next, preservePosition: false);
            return true;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { return false; }
        catch (Exception ex)
        {
            if (!source.IsCancellationRequested)
            {
                if (Workspace is not null)
                    SetSelectors(Workspace.Request);
                BannerText = "Не удалось открыть позицию. " + ex.Message;
            }
            return false;
        }
        finally
        {
            if (loading == source)
            {
                loading = null;
                IsLoading = false;
            }
        }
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
                (session, token) => session.ExportSeedAsync(DatabaseLocator.SeedSqlFile(), token),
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
