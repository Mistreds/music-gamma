using Gamma.Core.Theory;
using Gamma.Data;

namespace Gamma.Desktop.ViewModels;

public static class WorkspaceFactory
{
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
