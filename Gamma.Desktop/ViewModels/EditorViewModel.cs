using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class EditorViewModel : ViewModelBase
{
    private readonly PositionWorkspaceViewModel source;
    private readonly List<FretOverrideEntity> overrides;
    private readonly List<FretOverrideEntity> pending = [];
    private readonly RootEntity root;
    private readonly PositionWorkspaceData data;
    private ScaleEntity scale;
    private string name;
    private string character;
    private string guitarUse;
    private bool allRoots;
    private bool dirty;
    private string message = "";
    private string formulaError = "";
    private KnowledgeViewModel preview;

    public EditorViewModel(PositionWorkspaceViewModel source)
    {
        this.source = source;
        data = source.Data;
        root = source.Request.Root;
        scale = data.Scale;
        name = scale.NameRu;
        character = scale.Character;
        guitarUse = scale.GuitarUse;
        overrides = [.. data.Overrides];
        preview = new(scale, root, data.Tuning);
        Formula = new FormulaViewModel(scale, root, FormulaChanged);
        Lessons = source.Lessons.Select(item => new LessonEditViewModel(item)).ToArray();
        foreach (var lesson in Lessons)
            lesson.PropertyChanged += (_, _) => UpdateDirtyState();

        Fretboard = FretboardViewModel.Create(data.Tuning, root.PitchClass, root.UseFlats, scale,
            source.Fretboard.UseDegrees, new HashSet<(int, int)>(), new HashSet<(int, int)>(), editable: true);
        Fretboard.Simple = source.Fretboard.Simple;
        Fretboard.OnActivate = ToggleFretAsync;
        Tab = new TabStaffViewModel(data.Tuning, root, scale, source.Tab.Preview, UpdateDirtyState);
        if (data.TabSteps.Count > 0)
            Tab.ShowCustom(data.TabSteps);
        Recalculate();
    }

    private int tool;
    public IReadOnlyList<string> Tools { get; } = ["Добавить / убрать", "Авто · палец", "Палец 1", "Палец 2", "Палец 3", "Палец 4"];
    public int Tool
    {
        get => tool;
        set
        {
            if (value < 0) return;
            this.RaiseAndSetIfChanged(ref tool, value);
            Fretboard.Fingers = tool > 0;
            Fretboard.SetLabelMode(false);
        }
    }

    public string Caption => $"{root.Id} · {data.Scale.NameRu} · {data.Position.NameRu}";
    public string LocalLabel => $"Только {root.Id}";
    public FormulaViewModel Formula { get; }
    public FretboardViewModel Fretboard { get; }
    public TabStaffViewModel Tab { get; }
    public IReadOnlyList<LessonEditViewModel> Lessons { get; }

    public bool IsDirty
    {
        get => dirty;
        private set => this.RaiseAndSetIfChanged(ref dirty, value);
    }

    public bool AllRoots
    {
        get => allRoots;
        set => this.RaiseAndSetIfChanged(ref allRoots, value);
    }

    public string Message
    {
        get => message;
        set => this.RaiseAndSetIfChanged(ref message, value);
    }

    public string FormulaError
    {
        get => formulaError;
        private set => this.RaiseAndSetIfChanged(ref formulaError, value);
    }

    public string Name
    {
        get => name;
        set => UpdateText(ref name, value);
    }

    public string Character
    {
        get => character;
        set => UpdateText(ref character, value);
    }

    public string GuitarUse
    {
        get => guitarUse;
        set => UpdateText(ref guitarUse, value);
    }

    public KnowledgeViewModel Preview
    {
        get => preview;
        private set => this.RaiseAndSetIfChanged(ref preview, value);
    }

    public string Changes => pending.Count == 0 ? "" :
        $"Правки грифа · только {root.Id} — {pending.Count(o => o.RootId is not null)}, все тоники — {pending.Count(o => o.RootId is null)}";

    private void UpdateText(ref string field, string value,
        [System.Runtime.CompilerServices.CallerMemberName] string property = "")
    {
        value ??= "";
        if (field == value)
            return;
        this.RaiseAndSetIfChanged(ref field, value, property);
        scale = scale with { NameRu = name, Character = character, GuitarUse = guitarUse };
        Preview = new(scale, root, data.Tuning);
        UpdateDirtyState();
    }

    private bool TabChanged => Tab.IsEdited && (Tab.IsCustom || data.TabSteps.Count > 0);
    private bool TextChanged => Name != data.Scale.NameRu || Character != data.Scale.Character || GuitarUse != data.Scale.GuitarUse;
    private bool FormulaChangedFromSource => !data.Scale.Steps.SequenceEqual(scale.Steps);

    private void UpdateDirtyState()
    {
        IsDirty = pending.Count > 0 || TextChanged || FormulaError.Length > 0 || FormulaChangedFromSource ||
            TabChanged || Lessons.Any(lesson => lesson.IsChanged);
        Message = "";
    }

    private void FormulaChanged()
    {
        if (!Formula.TryReadSteps(out var steps, out var error))
        {
            FormulaError = error;
            UpdateDirtyState();
            return;
        }

        FormulaError = "";
        scale = scale with
        {
            Steps = steps.Select((s, i) => new ScaleStepEntity(i, s.SemitoneOffset, s.DegreeLabel)).ToArray(),
        };
        Preview = new(scale, root, data.Tuning);
        UpdateDirtyState();
        Recalculate();
    }

    private void Recalculate()
    {
        var cells = TheoryCalculator.CalculateCells(scale, root.PitchClass, data.Position.Id,
            data.Tuning, source.Shape, overrides);
        Fretboard.Refresh(scale, cells.ToHashSet());
        Tab.CellFingers = ExercisePlan.Fingers(overrides, root, data.Tuning);
        Tab.Refresh(scale, TheoryCalculator.BuildRun(scale, root.PitchClass, root.UseFlats,
            source.Request.Direction, cells, data.Tuning));
        Fretboard.SetFingers(Tab.Notes, Tab.CellFingers);
    }

    private Task ToggleFretAsync(FretCellViewModel cell)
    {
        if (Tool > 0 && (!cell.IsInScale || cell.Fret == 0))
        {
            Message = "Выберите зажатую ноту в позиции.";
            return Task.CompletedTask;
        }
        var scope = AllRoots ? null : root.Id;
        bool Matches(FretOverrideEntity item) => item.StringIndex == cell.StringIndex &&
            FretOverridePlacement.TryResolve(item, data.Tuning, root.PitchClass, out var fret) && fret == cell.Fret;

        var existing = overrides.LastOrDefault(o => o.RootId == scope && Matches(o));
        // A second click undoes the draft change, including the scope of any original override.
        if (Tool == 0 && existing is not null && pending.Remove(existing))
        {
            overrides.Remove(existing);
            if (existing.Id != 0)
                overrides.Add(data.Overrides.Single(o => o.Id == existing.Id));
            RefreshOverrides();
            return Task.CompletedTask;
        }

        var shadowed = AllRoots && overrides.Any(o => o.RootId is not null && Matches(o));
        var enabled = !cell.IsInScale;
        if (shadowed)
        {
            var global = TheoryCalculator.CalculateCells(scale, root.PitchClass, data.Position.Id,
                data.Tuning, source.Shape, overrides.Where(o => o.RootId is null));
            enabled = !global.Contains(new FretCell(cell.StringIndex, cell.Fret));
        }

        var open = data.Tuning.Strings.First(s => s.StringIndex == cell.StringIndex).Midi;
        var offset = cell.Fret - NoteSpelling.Wrap(root.PitchClass.Value - open);
        var item = new FretOverrideEntity(existing?.Id ?? 0, scale.Id, data.Position.Id, scope,
            cell.StringIndex, AllRoots ? null : cell.Fret, AllRoots ? existing?.FretOffset ?? offset : null,
            Tool > 0 || enabled, Tool == 0 ? existing?.Finger : Tool == 1 ? null : Tool - 1,
            existing?.Accent ?? false, existing?.LegacyLimit);
        if (existing is not null)
        {
            overrides.Remove(existing);
            pending.Remove(existing);
        }
        overrides.Add(item);
        pending.Add(item);
        RefreshOverrides();
        if (shadowed)
            Message = $"Общая правка изменена. Для {root.Id} действует отдельное исключение.";
        return Task.CompletedTask;
    }

    private void RefreshOverrides()
    {
        UpdateDirtyState();
        this.RaisePropertyChanged(nameof(Changes));
        Recalculate();
    }

    public ExerciseEdit ReadEdit()
    {
        if (string.IsNullOrWhiteSpace(Name))
            throw new InvalidOperationException("Введите название гаммы.");
        if (Lessons.Any(lesson => string.IsNullOrWhiteSpace(lesson.Title)))
            throw new InvalidOperationException("Введите заголовок каждого урока.");
        if (!Formula.TryReadSteps(out var steps, out var error))
            throw new InvalidOperationException(error);

        var text = TextChanged ? new ScaleTextUpdate(Name.Trim(), scale.NameEn, Character.Trim(), GuitarUse.Trim(),
            scale.Source, scale.RelativeHintTemplate) : null;
        return new ExerciseEdit(scale.Id, text,
            FormulaChangedFromSource ? steps : null,
            pending.Select(o => new FretOverrideWrite(o.Id == 0 ? null : o.Id, o.ScaleId, o.PositionId, o.RootId,
                o.StringIndex, o.Fret, o.FretOffset, o.IsEnabled, o.Finger, o.Accent)).ToArray(),
            TabChanged ? new CustomTabWrite(scale.Id, data.Position.Id, root.Id, Tab.ReadSteps()) : null,
            Lessons.Where(l => l.IsChanged).Select(l => new LessonWrite(l.Id, l.Title.Trim(), l.Body)).ToArray());
    }
}
