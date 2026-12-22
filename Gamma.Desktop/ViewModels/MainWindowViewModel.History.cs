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

    private static ExerciseKey Key(PositionWorkspaceViewModel workspace)
    {
        var request = workspace.Request;
        var tab = workspace.Tab;
        return new(request.ScaleId, request.Root.Id, request.PositionId, request.Direction.ToString(),
            tab.RangeIndex, tab.Start, tab.ActiveNotes.Count, Version(tab), tab.Fragment);
    }

    private static string Caption(PositionWorkspaceViewModel workspace)
    {
        var tab = workspace.Tab;
        var range = tab.Fragment ? $"шаги {tab.Start + 1}–{tab.Start + tab.ActiveNotes.Count}" : tab.RangeNames[tab.RangeIndex];
        return $"{workspace.Tonic} · {workspace.Name} · {workspace.Data.Position.NameRu} · {range}";
    }

    private void OnStartRound()
    {
        if (Workspace is null) return;
        running = Key(Workspace);
        runningTitle = Caption(Workspace);
    }

    private async void RecordRound(RoundResult result)
    {
        if (gateway is null || running is null) return;
        var entry = new PracticeEntry(DateTimeOffset.UtcNow, running, runningTitle, result,
            result.Mode == PracticeMode.Timed ? AttemptEvaluator.Tolerance(result.Bpm) : 0);
        try
        {
            await gateway.WriteAsync((s, ct) => s.Practice.AppendAsync(entry, ct), CancellationToken.None);
        }
        catch (Exception ex) { UiThread.Run(() => BannerText = "Не удалось записать результат. " + ex.Message); }
    }

    private async Task ShowProgressAsync()
    {
        if (gateway is null || Workspace is null || IsLoading) return;
        Player.Pause();
        try
        {
            var entries = await gateway.ReadAsync((s, ct) => s.Practice.ReadAsync(ct), CancellationToken.None);
            if (IsPractice && Workspace is { } active)
                Progress.Show(entries, Key(active), Player, active.Tab.ActiveNotes, Caption(active));
        }
        catch (Exception ex) { BannerText = "Не удалось прочитать историю. " + ex.Message; }
    }

    private async Task RecallAsync(PracticeEntry entry)
    {
        if (IsLoading || gateway is null) return;
        var key = entry.Exercise;
        try
        {
            var request = new WorkspaceRequest(Catalog.Roots.First(r => r.Id == key.Root), key.Scale, key.Position,
                Enum.Parse<RunDirection>(key.Direction), Degrees);
            var candidate = await gateway.ReadAsync(
                (s, ct) => WorkspaceFactory.CreateAsync(s, request, Player.PreviewAsync, ct), CancellationToken.None);
            candidate.Tab.RangeIndex = key.Range;
            if (key.Fragment) candidate.Tab.SelectFragment(key.Start, key.Start + key.Length - 1);
            if (Key(candidate) != key)
            {
                Progress.Message = "Состав упражнения изменился. История сохранена, прежние шаги больше не совпадают.";
                return;
            }
            if (!IsPractice || !Progress.Visible) return;
            ApplyWorkspace(candidate, false);
            Player.ModeIndex = (int)entry.Result.Mode;
            Player.Bpm = entry.Result.Bpm;
            Progress.Visible = false;
        }
        catch (Exception ex) { Progress.Message = "Не удалось открыть упражнение. " + ex.Message; }
    }

    private void RepeatWeak()
    {
        if (Workspace?.Tab is not { } tab || Progress.WeakIndex is not int index) return;
        returnPoint = (tab, tab.Start, tab.ActiveNotes.Count, tab.Fragment, Player.Bpm, Player.Loop);
        this.RaisePropertyChanged(nameof(CanReturn));
        var target = tab.Start + index;
        tab.SelectFragment(tab.Start + Math.Max(0, index - 2),
            tab.Start + Math.Min(tab.ActiveNotes.Count - 1, index + 1));
        Workspace.Highlight(target - tab.Start);
        Player.Bpm = Math.Max(48, Player.Bpm - 10);
        Player.Loop = true;
        Progress.Visible = false;
    }

    private void ReturnToExercise()
    {
        if (returnPoint is not { } point || Workspace?.Tab != point.Tab) return;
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
