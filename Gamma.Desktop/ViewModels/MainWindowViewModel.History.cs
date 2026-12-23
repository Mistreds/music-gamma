using Gamma.Core.Theory;
using Gamma.Core.Training;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private ExerciseKey? running;
    private string runningTitle = "";
    private (TabStaffViewModel Tab, int Start, int Length, bool Fragment, double Bpm, bool Loop)? returnPoint;
    public ProgressViewModel Progress { get; }
    public ReactiveCommand<Unit, Unit> ProgressCommand { get; }
    public ReactiveCommand<Unit, Unit> ReturnCommand { get; }
    public bool CanReturn => returnPoint.HasValue;

    private static string Version(TabStaffViewModel tab) =>
        (tab.IsCustom ? "custom/" : "auto/") +
        string.Join(",", tab.Notes.Select(n => $"{n.StringIndex}.{n.Fret}.{n.Midi}.{n.Finger}"));

    private static ExerciseKey Key(PracticeWorkspaceViewModel workspace)
    {
        var tab = workspace.Tab;
        if (workspace is DrillWorkspaceViewModel drill)
            return new("", "", "", "", 0, tab.Start, tab.ActiveNotes.Count, Version(tab), tab.Fragment,
                new(drill.Drill.Id, drill.StartFret));
        var request = ((PositionWorkspaceViewModel)workspace).Request;
        return new(request.ScaleId, request.Root.Id, request.PositionId, request.Direction.ToString(),
            tab.RangeIndex, tab.Start, tab.ActiveNotes.Count, Version(tab), tab.Fragment);
    }

    private static string Caption(PracticeWorkspaceViewModel workspace)
    {
        var tab = workspace.Tab;
        var range = tab.Fragment ? $"шаги {tab.Start + 1}–{tab.Start + tab.ActiveNotes.Count}" : tab.RangeNames[tab.RangeIndex];
        if (workspace is DrillWorkspaceViewModel drill)
            return $"{drill.Drill.Group} · {drill.Drill.Name} · с лада {drill.StartFret} · {range}";
        var position = (PositionWorkspaceViewModel)workspace;
        return $"{position.Tonic} · {position.Name} · {position.Data.Position.NameRu} · {range}";
    }

    private void OnStartRound()
    {
        if (Exercise is null) return;
        running = Key(Exercise);
        runningTitle = Caption(Exercise);
        runningStep = Workout?.StepId;
        savedRound = null;
    }

    private void RecordRound(RoundResult result)
    {
        if (gateway is null || running is null) return;
        var entry = new PracticeEntry(DateTimeOffset.UtcNow, running, runningTitle, result,
            result.Mode == PracticeMode.Timed ? AttemptEvaluator.Tolerance(result.Bpm) : 0, runningStep);
        savedRound = SaveRoundAsync(entry, Exercise);
    }

    private async Task<PracticeEntry?> SaveRoundAsync(PracticeEntry entry, PracticeWorkspaceViewModel? source)
    {
        try
        {
            await gateway!.WriteAsync((s, ct) => s.Practice.AppendAsync(entry, ct), CancellationToken.None);
            if (entry.ProgramStep == null && source == Exercise && PracticeRating.IsChecked(entry))
            {
                var grade = PracticeRating.For(entry);
                var stars = grade.Stars > 0 ? $"{MusicianProfileViewModel.Stars(grade.Stars)}   {grade.Percent}%   " : "";
                Reward = stars + MusicianProfileViewModel.RewardText(grade);
            }
            return entry;
        }
        catch (Exception ex)
        {
            UiThread.Run(() => BannerText = "Не удалось записать результат. " + ex.Message);
            return null;
        }
    }

    private async Task ShowProgressAsync()
    {
        if (gateway is null || Workspace is null || IsLoading) return;
        Player.Pause();
        try
        {
            var entries = await gateway.ReadAsync((s, ct) => s.Practice.ReadAsync(ct), CancellationToken.None);
            if (HasPlayer && Exercise is { } active)
                Progress.Show(entries, Key(active), Player, active.Tab.ActiveNotes, Caption(active));
        }
        catch (Exception ex) { BannerText = "Не удалось прочитать историю. " + ex.Message; }
    }

    private async Task RecallAsync(PracticeEntry entry)
    {
        if (IsLoading || gateway is null || Workspace is null) return;
        var key = entry.Exercise;
        try
        {
            PracticeWorkspaceViewModel candidate;
            if (key.Drill is { } selection)
            {
                var drill = Drills.FirstOrDefault(d => d.Id == selection.Id);
                if (drill == null || selection.StartFret < 1 || selection.StartFret > Workspace.Data.Tuning.FretCount - drill.Span)
                {
                    Progress.Message = "Упражнение или выбранный лад больше недоступны.";
                    return;
                }
                candidate = WorkspaceFactory.CreateDrill(Workspace.Data.Tuning, drill, selection.StartFret, Player.PreviewAsync);
            }
            else
            {
                var request = new WorkspaceRequest(Catalog.Roots.First(r => r.Id == key.Root), key.Scale, key.Position,
                    Enum.Parse<RunDirection>(key.Direction), Degrees);
                candidate = await gateway.ReadAsync(
                    (s, ct) => WorkspaceFactory.CreateAsync(s, request, Player.PreviewAsync, ct), CancellationToken.None);
            }
            candidate.Tab.RangeIndex = key.Range;
            if (key.Fragment) candidate.Tab.SelectFragment(key.Start, key.Start + key.Length - 1);
            if (Key(candidate) != key)
            {
                Progress.Message = "Состав упражнения изменился. История сохранена, прежние шаги больше не совпадают.";
                return;
            }
            if (!HasPlayer || !Progress.Visible) return;
            if (candidate is DrillWorkspaceViewModel technique)
            {
                SetDrill(technique);
                Navigate("drills");
            }
            else
            {
                ApplyWorkspace((PositionWorkspaceViewModel)candidate, false);
                Navigate("practice");
            }
            Player.ModeIndex = (int)entry.Result.Mode;
            Player.Bpm = entry.Result.Bpm;
            Progress.Visible = false;
        }
        catch (Exception ex) { Progress.Message = "Не удалось открыть упражнение. " + ex.Message; }
    }

    private void RepeatWeak()
    {
        if (Exercise?.Tab is not { } tab || Progress.WeakIndex is not int index) return;
        returnPoint = (tab, tab.Start, tab.ActiveNotes.Count, tab.Fragment, Player.Bpm, Player.Loop);
        this.RaisePropertyChanged(nameof(CanReturn));
        var target = tab.Start + index;
        tab.SelectFragment(tab.Start + Math.Max(0, index - 2),
            tab.Start + Math.Min(tab.ActiveNotes.Count - 1, index + 1));
        Exercise.Highlight(target - tab.Start);
        Player.Bpm = Math.Max(48, Player.Bpm - 10);
        Player.Loop = true;
        Progress.Visible = false;
    }

    private void ReturnToExercise()
    {
        if (returnPoint is not { } point || Exercise?.Tab != point.Tab) return;
        if (point.Fragment) point.Tab.SelectFragment(point.Start, point.Start + point.Length - 1);
        else
        {
            point.Tab.ResetRange();
            point.Tab.RangeChanged?.Invoke();
        }
        Player.Bpm = point.Bpm;
        Player.Loop = point.Loop;
        returnPoint = null;
        this.RaisePropertyChanged(nameof(CanReturn));
    }
}
