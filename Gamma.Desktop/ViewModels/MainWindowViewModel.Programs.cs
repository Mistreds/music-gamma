using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private WorkoutViewModel? workout;
    private (int Mode, double Tempo, bool Loop, bool Click) previousPlayer;
    private CancellationTokenSource? profileLoading;
    private Task<PracticeEntry?>? savedRound;
    private ProgramStepId? runningStep;
    private string reward = "";

    public MusicianProfileViewModel Profile { get; }
    public bool IsProfile => section == "profile";
    public bool IsWorkout => section == "workout";
    public bool InProfile => IsProfile || IsWorkout;
    public WorkoutViewModel? Workout
    {
        get => workout;
        private set => this.RaiseAndSetIfChanged(ref workout, value);
    }

    public string Reward
    {
        get => reward;
        private set => this.RaiseAndSetIfChanged(ref reward, value);
    }

    private async Task SaveChordCheckAsync()
    {
        if (gateway == null) return;
        var played = DateTimeOffset.UtcNow;
        try { await gateway.WriteAsync((s, ct) => s.Practice.AppendChordCheckAsync(played, ct), CancellationToken.None); }
        catch (Exception ex) { BannerText = "Не удалось записать время игры аккорда. " + ex.Message; }
    }

    private async Task RefreshProfileAsync()
    {
        if (gateway == null) return;
        using var request = new CancellationTokenSource();
        profileLoading = request;
        try
        {
            var data = await gateway.ReadAsync(async (session, ct) =>
                (History: await session.Practice.ReadAsync(ct), Scales: await session.Repository.GetScalesAsync(ct),
                 Rhythm: await session.Practice.ReadRhythmAsync(ct),
                 Since: await session.Practice.ReadTrackingSinceAsync(ct),
                 Chords: await session.Practice.ReadChordChecksAsync(ct)), request.Token);
            if (!request.IsCancellationRequested)
                Profile.Load(data.History, data.Scales, Catalog.RootNames, data.Rhythm, data.Since, data.Chords);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) { BannerText = "Не удалось открыть профиль. " + ex.Message; }
        finally { if (profileLoading == request) profileLoading = null; }
    }

    private async Task<PracticeWorkspaceViewModel> PrepareStepAsync(TrainingStep step, CancellationToken token)
    {
        if (step.Drill is { } d)
            return WorkspaceFactory.CreateDrill(Workspace!.Data.Tuning, Drills.Single(x => x.Id == d.Id),
                d.StartFret, Player.PreviewAsync);
        var root = Catalog.Roots.Single(r => r.Id == step.Root);
        var request = new WorkspaceRequest(root, step.Scale, step.Position, step.Direction, Degrees);
        return await gateway!.ReadAsync((s, ct) => WorkspaceFactory.CreateAsync(s, request, Player.PreviewAsync, ct), token);
    }

    private async Task OpenSkillAsync(TrainingStep step)
    {
        if (!IsProfile || IsLoading || Workspace == null || gateway == null) return;
        if (step.Pattern.HasValue)
        {
            Navigate("rhythm");
            if (IsRhythm) Rhythm.OpenPattern(step);
            return;
        }
        try
        {
            var next = await PrepareStepAsync(step, CancellationToken.None);
            if (!IsProfile) return;
            if (next is DrillWorkspaceViewModel drill)
            {
                SetDrill(drill);
                Navigate("drills");
            }
            else
            {
                ApplyWorkspace((PositionWorkspaceViewModel)next, false);
                Navigate("practice");
            }
            Player.Bpm = step.Bpm;
        }
        catch (Exception ex) { BannerText = "Не удалось открыть упражнение. " + ex.Message; }
    }

    private async Task StartProgramAsync(TrainingProgram program, int index, PracticeMode mode)
    {
        if (!IsProfile || IsLoading || profileLoading != null || Workspace == null || gateway == null || Workout != null) return;
        if (program.IsRhythm)
        {
            Navigate("rhythm");
            if (IsRhythm) await Rhythm.StartProgramAsync(program, index, Profile.RhythmModeIndex, Profile.Stages);
            return;
        }
        var session = new WorkoutViewModel(program, index, mode, Profile, OpenStageAsync, SetWorkoutLabels);
        previousPlayer = (Player.ModeIndex, Player.Bpm, Player.Loop, Player.Metronome);
        Workout = session;
        Navigate("workout");
        Player.Guided = true;
        Player.Loop = false;
        Player.ModeIndex = (int)mode;
        Player.Metronome = true;
        await session.GoAsync(index);
    }

    private void SetWorkoutLabels(bool fingers)
    {
        if (Exercise == null) return;
        Exercise.Fretboard.Fingers = fingers;
        Exercise.Fretboard.SetLabelMode(false);
    }

    private async Task OpenStageAsync(int index)
    {
        if (Workout is not { } session) return;
        var token = session.Token;
        Player.Pause();
        try
        {
            var next = await PrepareStepAsync(session.Program.Steps[index], token);
            if (token.IsCancellationRequested) return;
            if (!next.Tab.HasSteps) throw new InvalidOperationException("В позиции нет нот для игры.");
            if (session.Mode != PracticeMode.Independent && next.Tab.ActiveNotes.Count < 4)
                throw new InvalidOperationException("Для проверки нужны хотя бы четыре ноты. Дополните табулатуру в редакторе или выберите другое задание.");
            session.Describe(next);
            BindExercise(next, false);
            SetWorkoutLabels(session.Fingers);
            next.Fretboard.SetZoom(true);
            Player.Bpm = session.Step.Bpm;
            await Player.TogglePlayPauseAsync();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (Workout != session) return;
            Navigate("profile");
            BannerText = "Не удалось начать задание. " + ex.Message;
        }
    }

    private async void OnSessionFinished()
    {
        if (Workout is not { } session || savedRound == null) return;
        session.Busy = true;
        var entry = await savedRound;
        if (Workout != session) return;
        session.Busy = false;
        if (entry != null && entry.ProgramStep != session.StepId) return;
        await session.FinishAsync(entry, Exercise!.Tab.Notes);
    }

    private void EndProgram()
    {
        Workout?.Dispose();
        Workout = null;
        if (Workspace != null) BindExercise(Workspace, false);
        Player.ModeIndex = previousPlayer.Mode;
        Player.Bpm = previousPlayer.Tempo;
        Player.Loop = previousPlayer.Loop;
        Player.Metronome = previousPlayer.Click;
        Player.Guided = false;
    }
}
