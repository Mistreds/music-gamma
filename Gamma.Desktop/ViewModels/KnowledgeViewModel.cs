using System.Collections.ObjectModel;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class DegreeStepViewModel : ReactiveObject
{
    private static readonly string[][] DegreeAliases =
    [
        ["1"],
        ["b2", "#1"],
        ["2"],
        ["b3", "#2"],
        ["3"],
        ["4"],
        ["b5", "#4"],
        ["5"],
        ["#5", "b6"],
        ["6"],
        ["b7", "#6"],
        ["7"],
    ];

    private readonly IReadOnlyList<string> noteNames;
    private int noteIndex;
    private string label;

    public DegreeStepViewModel(
        int stepOrder,
        int semitoneOffset,
        string degreeLabel,
        IReadOnlyList<string> noteNames,
        Func<DegreeStepViewModel, Task> save,
        Action<DegreeStepViewModel> remove)
    {
        StepOrder = stepOrder;
        this.noteNames = noteNames;
        noteIndex = NoteSpelling.Wrap(semitoneOffset);
        label = degreeLabel;
        DegreeOptions = DegreeChoices.Contains(degreeLabel)
            ? DegreeChoices
            : [degreeLabel, .. DegreeChoices];
        SaveCommand = ReactiveCommand.CreateFromTask(() => save(this));
        RemoveCommand = ReactiveCommand.Create(() => remove(this));
    }

    public static IReadOnlyList<string> DegreeChoices { get; } = BuildDegreeChoices();

    public int StepOrder { get; }

    public IReadOnlyList<string> NoteNames => noteNames;

    public IReadOnlyList<string> DegreeOptions { get; }

    public ReactiveCommand<Unit, Unit> SaveCommand { get; }

    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }

    public int NoteIndex
    {
        get => noteIndex;
        set
        {
            if (value < 0 || value > 11 || value == noteIndex)
                return;

            var previous = noteIndex;
            noteIndex = value;
            this.RaisePropertyChanged(nameof(NoteIndex));
            if (IsAlias(previous, Label))
                Label = PreferredDegree(noteIndex, Label);
        }
    }

    public string Label
    {
        get => label;
        set => this.RaiseAndSetIfChanged(ref label, value);
    }

    public bool TryRead(out ScaleStepWrite step)
    {
        if ((uint)noteIndex < 12 && !string.IsNullOrWhiteSpace(Label))
        {
            step = new ScaleStepWrite(noteIndex, Label.Trim());
            return true;
        }

        step = new ScaleStepWrite(0, "");
        return false;
    }

    private static string PreferredDegree(int offset, string previousLabel)
    {
        var aliases = DegreeAliases[NoteSpelling.Wrap(offset)];
        if (previousLabel.Contains('#'))
        {
            foreach (var alias in aliases)
            {
                if (alias.Contains('#'))
                    return alias;
            }
        }

        if (previousLabel.Contains('b'))
        {
            foreach (var alias in aliases)
            {
                if (alias.Contains('b'))
                    return alias;
            }
        }

        return aliases[0];
    }

    private static bool IsAlias(int offset, string degreeLabel)
    {
        foreach (var alias in DegreeAliases[NoteSpelling.Wrap(offset)])
        {
            if (alias == degreeLabel)
                return true;
        }

        return false;
    }

    private static string[] BuildDegreeChoices()
    {
        var list = new List<string>();
        foreach (var group in DegreeAliases)
        {
            foreach (var alias in group)
            {
                if (!list.Contains(alias))
                    list.Add(alias);
            }
        }

        return [.. list];
    }
}

public sealed class KnowledgeViewModel : ViewModelBase
{
    private readonly TheoryGateway gateway;
    private readonly string scaleId;
    private readonly string rootId;
    private readonly PitchClass root;
    private readonly bool flat;
    private readonly IReadOnlyList<string> noteNames;
    private readonly Action<ScaleEntity> onScaleChanged;
    private ScaleEntity scale;
    private string nameEn;
    private string source;
    private string? hint;
    private bool isEditMode;
    private string nameRu;
    private string character;
    private string guitarUse;
    private string statusMessage = "";
    private string kicker;
    private string title;
    private string notesText;
    private string degreesText;
    private string tonicText;

    public KnowledgeViewModel(
        TheoryGateway gateway,
        ScaleEntity scale,
        string categoryName,
        RootEntity rootEntity,
        TuningEntity tuning,
        Action<ScaleEntity> onScaleChanged)
    {
        this.gateway = gateway;
        this.scale = scale;
        this.onScaleChanged = onScaleChanged;
        scaleId = scale.Id;
        rootId = rootEntity.Id;
        root = rootEntity.PitchClass;
        flat = rootEntity.UseFlats;
        noteNames = NoteNamesFrom(root.Value, flat);
        nameEn = scale.NameEn;
        source = scale.Source;
        hint = scale.RelativeHintTemplate;
        nameRu = scale.NameRu;
        character = scale.Character;
        guitarUse = scale.GuitarUse;
        kicker = $"{categoryName} · {rootEntity.Id}";
        title = $"{rootEntity.Id} — {scale.NameRu}";
        notesText = string.Join("  ", Harmony.NotesOf(root, scale.Steps.Select(step => step.SemitoneOffset).ToArray(), flat));
        degreesText = string.Join("  ", scale.Steps.Select(step => step.DegreeLabel));
        tonicText = BuildTonicText(tuning, rootEntity);
        FillDegrees(scale);
        SaveTextCommand = ReactiveCommand.CreateFromTask(SaveTextAsync);
        SaveDegreesCommand = ReactiveCommand.CreateFromTask(SaveDegreesAsync);
        AddNoteCommand = ReactiveCommand.Create(AddNote);
    }

    public ObservableCollection<DegreeStepViewModel> Degrees { get; } = [];

    public ReactiveCommand<Unit, Unit> SaveTextCommand { get; }

    public ReactiveCommand<Unit, Unit> SaveDegreesCommand { get; }

    public ReactiveCommand<Unit, Unit> AddNoteCommand { get; }

    public string Kicker
    {
        get => kicker;
        private set => this.RaiseAndSetIfChanged(ref kicker, value);
    }

    public string Title
    {
        get => title;
        private set => this.RaiseAndSetIfChanged(ref title, value);
    }

    public string NotesText
    {
        get => notesText;
        private set => this.RaiseAndSetIfChanged(ref notesText, value);
    }

    public string DegreesText
    {
        get => degreesText;
        private set => this.RaiseAndSetIfChanged(ref degreesText, value);
    }

    public string TonicText
    {
        get => tonicText;
        private set => this.RaiseAndSetIfChanged(ref tonicText, value);
    }

    public string SourceText => $"Источник формул: {source}. Гриф и таб считаются локально, не с Songsterr.";

    public string NameRu
    {
        get => nameRu;
        set => this.RaiseAndSetIfChanged(ref nameRu, value);
    }

    public string Character
    {
        get => character;
        set => this.RaiseAndSetIfChanged(ref character, value);
    }

    public string GuitarUse
    {
        get => guitarUse;
        set => this.RaiseAndSetIfChanged(ref guitarUse, value);
    }

    public bool IsEditMode
    {
        get => isEditMode;
        set => this.RaiseAndSetIfChanged(ref isEditMode, value);
    }

    public string StatusMessage
    {
        get => statusMessage;
        set => this.RaiseAndSetIfChanged(ref statusMessage, value);
    }

    public void RefreshSummary(ScaleEntity updated)
    {
        scale = updated;
        nameEn = updated.NameEn;
        source = updated.Source;
        hint = updated.RelativeHintTemplate;
        NameRu = updated.NameRu;
        Character = updated.Character;
        GuitarUse = updated.GuitarUse;
        Title = $"{rootId} — {updated.NameRu}";
        NotesText = string.Join("  ", Harmony.NotesOf(root, updated.Steps.Select(step => step.SemitoneOffset).ToArray(), flat));
        DegreesText = string.Join("  ", updated.Steps.Select(step => step.DegreeLabel));
        this.RaisePropertyChanged(nameof(SourceText));
    }

    private async Task SaveTextAsync()
    {
        try
        {
            var update = new ScaleTextUpdate(NameRu.Trim(), nameEn, Character.Trim(), GuitarUse.Trim(), source, hint);
            await gateway.WriteAsync(
                (session, token) => session.Repository.UpdateScaleTextAsync(scaleId, update, token),
                CancellationToken.None).ConfigureAwait(false);
            scale = scale with
            {
                NameRu = update.NameRu,
                Character = update.Character,
                GuitarUse = update.GuitarUse,
            };
            UiThread.Run(() =>
            {
                RefreshSummary(scale);
                onScaleChanged(scale);
                StatusMessage = "Текст гаммы записан в базу.";
            });
        }
        catch (Exception ex)
        {
            UiThread.Run(() => StatusMessage = "Не удалось сохранить текст. " + ex.Message);
        }
    }

    private async Task SaveDegreesAsync()
    {
        if (!TryReadSteps(out var steps, out var error))
        {
            StatusMessage = error;
            return;
        }

        await PersistStepsAsync(steps, reorderEditors: true).ConfigureAwait(false);
    }

    private async Task SaveStepAsync(DegreeStepViewModel step)
    {
        if (!step.TryRead(out var write))
        {
            StatusMessage = "У ноты нужна ступень.";
            return;
        }

        if (TryReadSteps(out var steps, out _))
        {
            await PersistStepsAsync(steps, reorderEditors: true).ConfigureAwait(false);
            return;
        }

        if (Conflicts(step, write.SemitoneOffset))
        {
            StatusMessage = "Одна и та же нота не может входить в гамму дважды.";
            return;
        }

        try
        {
            await gateway.WriteAsync(
                (session, token) => session.Repository.UpdateScaleStepAsync(
                    scaleId,
                    step.StepOrder,
                    write.SemitoneOffset,
                    write.DegreeLabel,
                    token),
                CancellationToken.None).ConfigureAwait(false);
            var updated = scale.Steps.ToArray();
            var index = Array.FindIndex(updated, item => item.StepOrder == step.StepOrder);
            if (index >= 0)
                updated[index] = new ScaleStepEntity(step.StepOrder, write.SemitoneOffset, write.DegreeLabel);
            scale = scale with { Steps = updated };
            UiThread.Run(() =>
            {
                RefreshSummary(scale);
                onScaleChanged(scale);
                StatusMessage = "Нота и ступень записаны в базу.";
            });
        }
        catch (Exception ex)
        {
            UiThread.Run(() => StatusMessage = "Не удалось сохранить ноту. " + ex.Message);
        }
    }

    private async Task PersistStepsAsync(IReadOnlyList<ScaleStepWrite> steps, bool reorderEditors)
    {
        try
        {
            await gateway.WriteAsync(
                (session, token) => session.Repository.ReplaceScaleStepsAsync(scaleId, steps, token),
                CancellationToken.None).ConfigureAwait(false);
            scale = scale with { Steps = ToEntities(steps) };
            UiThread.Run(() =>
            {
                RefreshSummary(scale);
                if (reorderEditors)
                    FillDegrees(scale);
                onScaleChanged(scale);
                StatusMessage = "Ноты и ступени записаны в базу.";
            });
        }
        catch (Exception ex)
        {
            UiThread.Run(() => StatusMessage = "Не удалось сохранить ноты и ступени. " + ex.Message);
        }
    }

    private void AddNote()
    {
        var used = new HashSet<int>();
        foreach (var degree in Degrees)
        {
            if (degree.TryRead(out var step))
                used.Add(NoteSpelling.Wrap(step.SemitoneOffset));
        }

        if (used.Count >= 12)
        {
            StatusMessage = "В гамме уже все 12 нот.";
            return;
        }

        var offset = 0;
        while (used.Contains(offset))
            offset++;

        var label = NoteSpelling.DegreeLabels[offset];
        Degrees.Add(new DegreeStepViewModel(Degrees.Count, offset, label, noteNames, SaveStepAsync, RemoveStep));
        StatusMessage = "Новая нота появится в гамме после записи.";
    }

    private void RemoveStep(DegreeStepViewModel step)
    {
        if (Degrees.Count <= 1)
        {
            StatusMessage = "В гамме должна остаться хотя бы одна нота.";
            return;
        }

        Degrees.Remove(step);
        StatusMessage = "Нота убрана из списка. Запишите изменения в базу.";
    }

    private bool TryReadSteps(out IReadOnlyList<ScaleStepWrite> steps, out string error)
    {
        if (Degrees.Count == 0)
        {
            steps = [];
            error = "Нужна хотя бы одна нота.";
            return false;
        }

        var list = new List<ScaleStepWrite>(Degrees.Count);
        var seen = new HashSet<int>();
        foreach (var degree in Degrees)
        {
            if (!degree.TryRead(out var step))
            {
                steps = [];
                error = "У каждой ноты нужна ступень.";
                return false;
            }

            var offset = NoteSpelling.Wrap(step.SemitoneOffset);
            if (!seen.Add(offset))
            {
                steps = [];
                error = "Одна и та же нота не может входить в гамму дважды.";
                return false;
            }

            list.Add(new ScaleStepWrite(offset, step.DegreeLabel));
        }

        list.Sort(static (left, right) => left.SemitoneOffset.CompareTo(right.SemitoneOffset));
        steps = list;
        error = "";
        return true;
    }

    private bool Conflicts(DegreeStepViewModel current, int semitoneOffset)
    {
        var offset = NoteSpelling.Wrap(semitoneOffset);
        foreach (var degree in Degrees)
        {
            if (ReferenceEquals(degree, current) || !degree.TryRead(out var step))
                continue;
            if (NoteSpelling.Wrap(step.SemitoneOffset) == offset)
                return true;
        }

        return false;
    }

    private void FillDegrees(ScaleEntity sourceScale)
    {
        Degrees.Clear();
        foreach (var step in sourceScale.Steps.OrderBy(item => item.StepOrder))
            Degrees.Add(new DegreeStepViewModel(step.StepOrder, step.SemitoneOffset, step.DegreeLabel, noteNames, SaveStepAsync, RemoveStep));
    }

    private static string[] NoteNamesFrom(int rootPitch, bool useFlats)
    {
        var source = useFlats ? NoteSpelling.FlatNames : NoteSpelling.SharpNames;
        var names = new string[12];
        for (var i = 0; i < 12; i++)
            names[i] = source[NoteSpelling.Wrap(rootPitch + i)];
        return names;
    }

    private static IReadOnlyList<ScaleStepEntity> ToEntities(IReadOnlyList<ScaleStepWrite> steps)
    {
        var entities = new ScaleStepEntity[steps.Count];
        for (var i = 0; i < steps.Count; i++)
            entities[i] = new ScaleStepEntity(i, steps[i].SemitoneOffset, steps[i].DegreeLabel);
        return entities;
    }

    private static string BuildTonicText(TuningEntity tuning, RootEntity rootEntity)
    {
        var name = NoteSpelling.Name(rootEntity.PitchClass.Value, rootEntity.UseFlats);
        var places = new List<string>();
        foreach (var guitarString in tuning.Strings.OrderBy(item => item.StringIndex))
        {
            for (var fret = 0; fret <= tuning.FretCount; fret++)
            {
                if (NoteSpelling.Wrap(guitarString.Midi + fret) == rootEntity.PitchClass.Value)
                    places.Add($"{guitarString.StringId} лад {fret}");
            }
        }

        return $"Тоника {name} на грифе. {string.Join(" · ", places)}";
    }
}
