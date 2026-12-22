using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Data;

namespace Gamma.Tests.Theory;

public sealed class FretOverrideTabTests
{
    [Fact]
    public async Task ToggleOnAMinorPentatonicPosition1_UpdatesCellsAndAutoTab_AndKeepsCustomTab()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var root = new PitchClass(9);
        const string scaleId = "minor-pentatonic";
        const string positionId = "1";
        var lowE = (await session.Repository.GetDefaultTuningAsync()).Strings.Single(item => item.StringIndex == 5).Midi;
        var offset = RelativeOffset(lowE, root.Value, 5);
        var cell = new FretCell(5, 5);

        var before = await session.Calculator.VisibleCellsAsync(scaleId, root, positionId, "A");
        var beforeRun = await session.Calculator.BuildRunAsync(scaleId, root, false, positionId, RunDirection.Up, "A");
        Assert.Contains(cell, before);
        Assert.Contains(beforeRun, note => note.StringIndex == cell.StringIndex && note.Fret == cell.Fret);

        await session.Repository.UpsertFretOverrideAsync(new FretOverrideWrite(
            null,
            scaleId,
            positionId,
            null,
            cell.StringIndex,
            null,
            offset,
            false,
            null,
            false));

        var hidden = await session.Calculator.VisibleCellsAsync(scaleId, root, positionId, "A");
        var hiddenRun = await session.Calculator.BuildRunAsync(scaleId, root, false, positionId, RunDirection.Up, "A");
        Assert.DoesNotContain(cell, hidden);
        Assert.DoesNotContain(hiddenRun, note => note.StringIndex == cell.StringIndex && note.Fret == cell.Fret);

        var seeded = await session.Calculator.BoxCellsAsync(root, 0);
        Assert.Contains(cell, seeded);

        var saved = await session.Repository.SaveCustomTabAsync(new CustomTabWrite(
            scaleId,
            positionId,
            "A",
            [
                new CustomTabStepWrite(0, 0, 12, "4"),
                new CustomTabStepWrite(1, 1, 10, "8"),
            ]));

        var auto = await session.Calculator.BuildRunAsync(scaleId, root, false, positionId, RunDirection.Up, "A");
        Assert.DoesNotContain(auto, note => note.StringIndex == cell.StringIndex && note.Fret == cell.Fret);

        var stored = await session.Repository.GetCustomTabAsync(scaleId, positionId, "A");
        Assert.NotNull(stored);
        Assert.Equal(saved.Steps.Select(step => (step.StringIndex, step.Fret, step.Duration)), stored.Steps.Select(step => (step.StringIndex, step.Fret, step.Duration)));
        Assert.NotEqual(
            stored.Steps.Select(step => (step.StringIndex, step.Fret)).ToArray(),
            auto.Select(note => (note.StringIndex, note.Fret)).ToArray());

        await session.Repository.SaveCustomTabAsync(new CustomTabWrite(scaleId, positionId, "A", []));
        var workspace = await session.Repository.GetPositionWorkspaceDataAsync(scaleId, "A", positionId);
        Assert.Empty(workspace.TabSteps);
        var autoAfterReset = await session.Calculator.BuildRunAsync(scaleId, root, false, positionId, RunDirection.Up, "A");
        Assert.DoesNotContain(autoAfterReset, note => note.StringIndex == cell.StringIndex && note.Fret == cell.Fret);
        Assert.Contains(cell, await session.Calculator.BoxCellsAsync(root, 0));
    }

    [Fact]
    public async Task RelativeOverrideFollowsTheKey_AndRootSpecificRowStaysOnThatRoot()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        const string scaleId = "minor-pentatonic";
        const string positionId = "1";
        var a = new PitchClass(9);
        var c = new PitchClass(0);

        await session.Repository.UpsertFretOverrideAsync(new FretOverrideWrite(
            null,
            scaleId,
            positionId,
            null,
            5,
            null,
            1,
            true,
            null,
            false));

        var aCells = await session.Calculator.VisibleCellsAsync(scaleId, a, positionId, "A");
        var cCells = await session.Calculator.VisibleCellsAsync(scaleId, c, positionId, "C");
        Assert.Contains(new FretCell(5, 6), aCells);
        Assert.Contains(new FretCell(5, 9), cCells);
        Assert.DoesNotContain(new FretCell(5, 6), cCells);

        var aRun = await session.Calculator.BuildRunAsync(scaleId, a, false, positionId, RunDirection.Up, "A");
        var cRun = await session.Calculator.BuildRunAsync(scaleId, c, false, positionId, RunDirection.Up, "C");
        Assert.Contains(aRun, note => note.StringIndex == 5 && note.Fret == 6);
        Assert.Contains(cRun, note => note.StringIndex == 5 && note.Fret == 9);

        await session.Repository.UpsertFretOverrideAsync(new FretOverrideWrite(
            null,
            scaleId,
            positionId,
            "A",
            5,
            5,
            null,
            false,
            null,
            false));

        var aAfterSpecific = await session.Calculator.VisibleCellsAsync(scaleId, a, positionId, "A");
        var cAfterSpecific = await session.Calculator.VisibleCellsAsync(scaleId, c, positionId, "C");
        var aWithoutRoot = await session.Calculator.VisibleCellsAsync(scaleId, a, positionId);
        Assert.DoesNotContain(new FretCell(5, 5), aAfterSpecific);
        Assert.Contains(new FretCell(5, 6), aAfterSpecific);
        Assert.Contains(new FretCell(5, 8), cAfterSpecific);
        Assert.Contains(new FretCell(5, 9), cAfterSpecific);
        Assert.Contains(new FretCell(5, 5), aWithoutRoot);
        Assert.DoesNotContain(
            await session.Calculator.BuildRunAsync(scaleId, a, false, positionId, RunDirection.Up, "A"),
            note => note.StringIndex == 5 && note.Fret == 5);
    }

    private static int RelativeOffset(int openMidi, int rootPc, int fret) =>
        fret - NoteSpelling.Wrap(rootPc - NoteSpelling.Wrap(openMidi));
}
