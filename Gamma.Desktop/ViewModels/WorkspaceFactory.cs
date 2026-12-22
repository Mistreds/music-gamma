using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Data;
using Gamma.Desktop.Services;

namespace Gamma.Desktop.ViewModels;

public static class WorkspaceFactory
{
    public static async Task<PositionWorkspaceViewModel> CreateAsync(
        TheorySession session,
        TheoryGateway gateway,
        WorkspaceRequest request,
        bool editMode,
        Func<int, Task> preview,
        CancellationToken cancellationToken)
    {
        var repository = session.Repository;
        var data = await repository.GetPositionWorkspaceDataAsync(
            request.ScaleId,
            request.Root.Id,
            request.PositionId,
            cancellationToken).ConfigureAwait(false);
        var box = await session.Calculator.VisibleCellsAsync(
            data.Scale.Id,
            request.Root.PitchClass,
            request.PositionId,
            request.Root.Id,
            cancellationToken).ConfigureAwait(false);
        var neck = request.PositionId == PositionIds.Neck
            ? box
            : await session.Calculator.VisibleCellsAsync(
                data.Scale.Id,
                request.Root.PitchClass,
                PositionIds.Neck,
                request.Root.Id,
                cancellationToken).ConfigureAwait(false);
        var categories = await repository.GetScaleCategoriesAsync(cancellationToken).ConfigureAwait(false);
        var intervals = await repository.GetIntervalNamesAsync(cancellationToken).ConfigureAwait(false);
        var lessons = await repository.GetLessonsAsync(cancellationToken).ConfigureAwait(false);

        var enabled = new HashSet<(int StringIndex, int Fret)>(box.Select(cell => (cell.StringIndex, cell.Fret)));
        foreach (var item in data.Overrides)
        {
            if (!TryResolve(item, data.Tuning, request.Root.PitchClass, out var fret))
                continue;
            var key = (item.StringIndex, fret);
            if (item.IsEnabled)
                enabled.Add(key);
            else
                enabled.Remove(key);
        }

        var neckSet = neck.Select(cell => (cell.StringIndex, cell.Fret)).ToHashSet();
        var fretboard = FretboardViewModel.Create(
            data.Tuning,
            request.Root.PitchClass,
            request.Root.UseFlats,
            data.Scale,
            request.Degrees,
            enabled,
            neckSet);
        var tab = new TabStaffViewModel(
            data.Tuning,
            request.Root.PitchClass,
            request.Root.UseFlats,
            data.Scale,
            preview);
        if (data.TabSteps.Count > 0)
            tab.ShowCustom(data.TabSteps);
        else
        {
            var generated = await session.Calculator.BuildRunAsync(
                data.Scale.Id,
                request.Root.PitchClass,
                request.Root.UseFlats,
                request.PositionId,
                request.Direction,
                request.Root.Id,
                cancellationToken).ConfigureAwait(false);
            tab.ShowGenerated(generated);
        }

        var scaleId = data.Scale.Id;
        var positionId = data.Position.Id;
        var root = request.Root;
        var direction = request.Direction;
        tab.SaveAll = (steps, token) => SaveTabAsync(gateway, scaleId, positionId, root.Id, steps, token);
        tab.UpdateStep = (step, token) => UpdateStepAsync(gateway, step, token);
        tab.LoadGenerated = token => LoadGeneratedAsync(
            gateway,
            scaleId,
            root,
            positionId,
            direction,
            token);

        var categoryName = categories.FirstOrDefault(item => item.Id == data.Scale.CategoryId)?.NameRu ?? data.Scale.CategoryId;
        PositionWorkspaceViewModel? workspace = null;
        var knowledge = new KnowledgeViewModel(
            gateway,
            data.Scale,
            categoryName,
            request.Root,
            data.Tuning,
            updated => workspace?.ApplyScale(updated));
        var theory = new TheoryEditorViewModel(gateway, data.Scale, request.Root, intervals, lessons);
        var atlas = new NoteAtlasViewModel(data.Tuning);
        workspace = new PositionWorkspaceViewModel(
            gateway,
            data.Scale,
            data.Position.Id,
            request.Root.PitchClass,
            data.Tuning,
            data.Overrides,
            fretboard,
            tab,
            knowledge,
            theory,
            atlas)
        {
            preview = preview,
            IsEditMode = editMode,
        };
        return workspace;
    }

    private static async Task<CustomTabSequenceEntity> SaveTabAsync(
        TheoryGateway gateway,
        string scaleId,
        string positionId,
        string rootId,
        IReadOnlyList<CustomTabStepWrite> steps,
        CancellationToken cancellationToken)
    {
        CustomTabSequenceEntity? saved = null;
        await gateway.WriteAsync(async (session, token) =>
        {
            saved = await session.Repository.SaveCustomTabAsync(
                new CustomTabWrite(scaleId, positionId, rootId, steps),
                token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
        return saved ?? throw new InvalidOperationException("Таб не был сохранён.");
    }

    private static Task UpdateStepAsync(TheoryGateway gateway, TabStepEditViewModel step, CancellationToken cancellationToken)
    {
        if (step.StepId is not long id || !step.TryReadFret(36, out var fret))
            return Task.CompletedTask;

        return gateway.WriteAsync(async (session, token) =>
        {
            await session.Repository.UpdateCustomTabStepAsync(id, step.StringIndex, fret, step.Duration, token)
                .ConfigureAwait(false);
        }, cancellationToken);
    }

    private static async Task<IReadOnlyList<TabEvent>> LoadGeneratedAsync(
        TheoryGateway gateway,
        string scaleId,
        RootEntity root,
        string positionId,
        RunDirection direction,
        CancellationToken cancellationToken)
    {
        return await gateway.ReadAsync(
            (session, token) => session.Calculator.BuildRunAsync(
                scaleId,
                root.PitchClass,
                root.UseFlats,
                positionId,
                direction,
                root.Id,
                token),
            cancellationToken).ConfigureAwait(false);
    }

    private static bool TryResolve(FretOverrideEntity item, TuningEntity tuning, PitchClass root, out int fret) =>
        FretOverridePlacement.TryResolve(item, tuning, root, out fret);
}
