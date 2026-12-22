using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Data;

namespace Gamma.Tests.Theory;

public sealed class ExerciseEditTests
{
    [Fact]
    public async Task FailedSaveRollsBackEveryPartAndAllowsRetry()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var repo = session.Repository;
        const string id = "minor-pentatonic";
        var before = await repo.GetScaleAsync(id);
        var lesson = (await repo.GetLessonsAsync())[0];
        var edit = new ExerciseEdit(id,
            new ScaleTextUpdate("Черновик", before.NameEn, "Описание", "Пример", before.Source, null),
            [new(0, "1"), new(3, "b3"), new(7, "5")],
            [new(null, id, "1", "A", 5, 6, null, true, null, false)],
            new CustomTabWrite(id, "1", "A", [new(0, 5, 8, null), new(1, 5, 8, null), new(2, 5, 5, null)]),
            [new(lesson.Id, "Новый урок", lesson.Body), new("missing", "Ошибка", "")]);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.SaveExerciseAsync(edit));
        var original = await repo.GetScaleAsync(id);
        Assert.Equal(before.NameRu, original.NameRu);
        Assert.Equal(before.Steps, original.Steps);
        Assert.Equal(lesson, await repo.GetLessonAsync(lesson.Id));
        Assert.Empty(await repo.GetFretOverridesAsync(id, "1", "A"));
        Assert.Null(await repo.GetCustomTabAsync(id, "1", "A"));

        await repo.SaveExerciseAsync(edit with { Lessons = [edit.Lessons[0]] });
        var saved = await repo.GetPositionWorkspaceDataAsync(id, "A", "1");
        Assert.Equal("Черновик", saved.Scale.NameRu);
        Assert.Equal(3, saved.Scale.Steps.Count);
        Assert.Equal("Новый урок", (await repo.GetLessonAsync(lesson.Id)).Title);
        Assert.Equal("A", Assert.Single(saved.Overrides).RootId);
        Assert.Equal([8, 8, 5], saved.TabSteps.Select(s => s.Fret));
        Assert.Empty((await repo.GetPositionWorkspaceDataAsync(id, "C", "1")).TabSteps);
    }

    [Fact]
    public async Task SharedFingeringMovesWithTonicButKeepsLocalExceptions()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        const string scale = "minor-pentatonic";
        var repo = session.Repository;
        var local = new FretOverrideWrite(null, scale, "1", "A", 5, 6, null, true, null, false);
        var shared = local with { RootId = null, Fret = null, FretOffset = 1 };
        var exception = local with { RootId = "C", Fret = 9, IsEnabled = false };
        var c = RootCatalog.All.First(r => r.Id == "C");
        var cCell = new FretCell(5, 9);
        Task<IReadOnlyList<FretCell>> CellsInC() =>
            session.Calculator.VisibleCellsAsync(scale, c.PitchClass, "1", c.Id);

        await repo.SaveExerciseAsync(new(scale, null, null, [local], null, []));
        Assert.DoesNotContain(cCell, await CellsInC());
        await repo.SaveExerciseAsync(new(scale, null, null, [shared], null, []));
        Assert.Contains(cCell, await CellsInC());
        await repo.SaveExerciseAsync(new(scale, null, null, [exception], null, []));
        Assert.DoesNotContain(cCell, await CellsInC());
    }

    [Fact]
    public async Task FormulaEditRebuildsAutomaticRunButKeepsCustomNotes()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        const string scale = "minor-pentatonic";
        var repo = session.Repository;
        var tab = new CustomTabWrite(scale, "1", "A", [new(0, 5, 8, null), new(1, 5, 8, null), new(2, 5, 5, null)]);
        await repo.SaveExerciseAsync(new(scale, null, null, [], tab, []));
        await repo.SaveExerciseAsync(new(scale, null,
            [new(0, "1"), new(3, "b3"), new(6, "#4"), new(7, "5"), new(10, "b7")], [], null, []));
        var data = await repo.GetPositionWorkspaceDataAsync(scale, "A", "1");
        Assert.Equal([8, 8, 5], data.TabSteps.Select(s => s.Fret));
        var a = RootCatalog.All.First(r => r.Id == "A");
        var run = await session.Calculator.BuildRunAsync(scale, a.PitchClass, a.UseFlats, "1", RunDirection.Up, a.Id);
        Assert.Contains(run, note => note.Degree == "#4");
        Assert.DoesNotContain(run, note => note.Midi % 12 == 2); // D was replaced by D#.
    }

    [Theory]
    [InlineData("major-pentatonic", "C", "1")]
    [InlineData("minor-pentatonic", "E", "1")]
    [InlineData("blues-minor", "Bb", "3")]
    [InlineData("minor-pentatonic", "A", "neck")]
    public async Task DraftMatchesSavedRunWithLocalExceptions(string id, string rootId, string position)
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var repository = session.Repository;
        var calculator = session.Calculator;
        var root = RootCatalog.All.Single(x => x.Id == rootId);
        var data = await repository.GetPositionWorkspaceDataAsync(id, rootId, position);
        var shape = await calculator.LoadShapeAsync(id, position);
        var edits = new ExerciseEdit(id, null, null,
            [new(null, id, position, rootId, 5, 6, null, false, null, false),
             new(null, id, position, null, 5, 6, null, true, null, false)], null, []);
        var preview = TheoryCalculator.CalculateCells(data.Scale, root.PitchClass, position, data.Tuning, shape,
            edits.Overrides.Select(o => new FretOverrideEntity(0, id, position, o.RootId, o.StringIndex, o.Fret,
                o.FretOffset, o.IsEnabled, null, false)));
        Assert.DoesNotContain(preview, cell => cell.StringIndex == 5 && cell.Fret == 6);
        var expected = TheoryCalculator.BuildRun(data.Scale, root.PitchClass, root.UseFlats, RunDirection.Both,
            preview, data.Tuning);
        await repository.SaveExerciseAsync(edits);
        Assert.Equal(expected, await calculator.BuildRunAsync(id, root.PitchClass, root.UseFlats, position,
            RunDirection.Both, rootId));
    }
}
