using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Core.Training;
using Gamma.Data;

namespace Gamma.Desktop.ViewModels;

public static class WorkspaceFactory
{
    public static DrillWorkspaceViewModel CreateDrill(TuningEntity tuning, TechniqueDrill drill,
        int startFret, Func<int, Task> preview)
    {
        var notes = drill.Build(tuning, startFret).Select((step, i) =>
            new PlaybackNote(step.StringIndex, step.Fret, step.Midi, NoteSpelling.Name(step.Midi, false),
                "", step.Finger, i % 2 == 0 ? "Удар вниз" : "Удар вверх", i % 2 == 0 ? "↓" : "↑")).ToArray();
        var enabled = notes.Select(n => (n.StringIndex, n.Fret)).ToHashSet();
        var board = FretboardViewModel.Create(tuning, default, false, null, false, enabled, enabled);
        board.OnActivate = cell => cell.IsInScale ? preview(cell.Midi) : Task.CompletedTask;
        var tab = new TabStaffViewModel(tuning, notes, preview);
        board.SetFingers(notes, tab.CellFingers, showChanges: true);
        return new(drill, startFret, board, tab);
    }

    public static async Task<PositionWorkspaceViewModel> CreateAsync(
        TheorySession session, WorkspaceRequest request, Func<int, Task> preview, CancellationToken token)
    {
        var root = request.Root;
        var data = await session.Repository.GetPositionWorkspaceDataAsync(
            request.ScaleId, root.Id, request.PositionId, token);
        var shape = await session.Calculator.LoadShapeAsync(data.Scale.Id, request.PositionId, token);
        var box = TheoryCalculator.CalculateCells(data.Scale, root.PitchClass, request.PositionId, data.Tuning,
            shape, data.Overrides);
        if (box.Count == 0 && request.PositionId.EndsWith(PositionCatalog.Upper, StringComparison.Ordinal) &&
            data.TabSteps.Count == 0 && data.Overrides.Count == 0)
            return await CreateAsync(session, request with { PositionId = PositionCatalog.BaseId(request.PositionId) }, preview, token);
        var neck = request.PositionId == PositionIds.Neck
            ? box
            : await session.Calculator.VisibleCellsAsync(
                data.Scale.Id, root.PitchClass, PositionIds.Neck, root.Id, token);
        var board = FretboardViewModel.Create(data.Tuning, root.PitchClass, root.UseFlats, data.Scale,
            request.Degrees, box.Select(c => (c.StringIndex, c.Fret)).ToHashSet(),
            neck.Select(c => (c.StringIndex, c.Fret)).ToHashSet());
        board.OnActivate = cell => cell.IsInScale || cell.IsGhost ? preview(cell.Midi) : Task.CompletedTask;
        var tab = new TabStaffViewModel(data.Tuning, root, data.Scale, preview)
        {
            CellFingers = ExercisePlan.Fingers(data.Overrides, root, data.Tuning)
        };
        if (data.TabSteps.Count > 0)
            tab.ShowCustom(data.TabSteps);
        else
            tab.ShowGenerated(TheoryCalculator.BuildRun(data.Scale, root.PitchClass, root.UseFlats,
                request.Direction, box, data.Tuning));
        tab.PrepareRanges(request.Direction);
        board.SetFingers(tab.Notes, tab.CellFingers);
        var lessons = await session.Repository.GetLessonsAsync(token);
        return new PositionWorkspaceViewModel(request, data, shape, lessons, board, tab);
    }
}
