using System.Collections.ObjectModel;
using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Desktop.Services;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed record TriadItem(string Roman, string Name, string Detail);

public sealed class LessonEditViewModel : ReactiveObject
{
    private readonly TheoryEditorViewModel owner;
    private string title;
    private string body;
    private bool isEditMode;

    public LessonEditViewModel(TheoryEditorViewModel owner, LessonEntity lesson)
    {
        this.owner = owner;
        Id = lesson.Id;
        title = lesson.Title;
        body = lesson.Body;
        SaveCommand = ReactiveCommand.CreateFromTask(() => this.owner.SaveLessonAsync(this));
    }

    public string Id { get; }

    public ReactiveCommand<Unit, Unit> SaveCommand { get; }

    public string Title
    {
        get => title;
        set => this.RaiseAndSetIfChanged(ref title, value);
    }

    public string Body
    {
        get => body;
        set => this.RaiseAndSetIfChanged(ref body, value);
    }

    public bool IsEditMode
    {
        get => isEditMode;
        set => this.RaiseAndSetIfChanged(ref isEditMode, value);
    }
}

public sealed class TheoryEditorViewModel : ViewModelBase
{
    private readonly TheoryGateway gateway;
    private readonly IReadOnlyDictionary<int, string> intervalNames;
    private readonly PitchClass root;
    private readonly bool flat;
    private readonly string rootId;
    private ScaleEntity scale;
    private bool isEditMode;
    private string header = "";
    private string formula = "";
    private string intervals = "";
    private string skeleton = "";
    private string relative = "";
    private bool hasRelative;
    private bool hasTriads;
    private string statusMessage = "";

    public TheoryEditorViewModel(
        TheoryGateway gateway,
        ScaleEntity scale,
        RootEntity rootEntity,
        IReadOnlyList<IntervalNameEntity> intervalNameRows,
        IReadOnlyList<LessonEntity> lessons)
    {
        this.gateway = gateway;
        this.scale = scale;
        root = rootEntity.PitchClass;
        flat = rootEntity.UseFlats;
        rootId = rootEntity.Id;
        intervalNames = intervalNameRows.ToDictionary(item => item.SemitoneOffset, item => item.Name);
        foreach (var lesson in lessons.OrderBy(item => item.SortOrder))
            Lessons.Add(new LessonEditViewModel(this, lesson));
        Refresh(scale);
    }

    public ObservableCollection<TriadItem> Triads { get; } = [];

    public ObservableCollection<LessonEditViewModel> Lessons { get; } = [];

    public string Header
    {
        get => header;
        private set => this.RaiseAndSetIfChanged(ref header, value);
    }

    public string Formula
    {
        get => formula;
        private set => this.RaiseAndSetIfChanged(ref formula, value);
    }

    public string Intervals
    {
        get => intervals;
        private set => this.RaiseAndSetIfChanged(ref intervals, value);
    }

    public string Skeleton
    {
        get => skeleton;
        private set => this.RaiseAndSetIfChanged(ref skeleton, value);
    }

    public string Relative
    {
        get => relative;
        private set => this.RaiseAndSetIfChanged(ref relative, value);
    }

    public bool HasRelative
    {
        get => hasRelative;
        private set => this.RaiseAndSetIfChanged(ref hasRelative, value);
    }

    public bool HasTriads
    {
        get => hasTriads;
        private set => this.RaiseAndSetIfChanged(ref hasTriads, value);
    }

    public bool MissingTriads => !HasTriads;

    public bool IsEditMode
    {
        get => isEditMode;
        set
        {
            this.RaiseAndSetIfChanged(ref isEditMode, value);
            foreach (var lesson in Lessons)
                lesson.IsEditMode = value;
        }
    }

    public string StatusMessage
    {
        get => statusMessage;
        set => this.RaiseAndSetIfChanged(ref statusMessage, value);
    }

    public void Refresh(ScaleEntity updated)
    {
        scale = updated;
        Header = $"Теория · {rootId} — {updated.NameRu}";
        var steps = updated.Steps.Select(step => step.SemitoneOffset).ToArray();
        Formula = string.Join("  ", updated.Steps.Select(step => step.DegreeLabel));
        Intervals = string.Join(" — ", Harmony.ConsecutiveIntervals(steps, intervalNames));
        Skeleton = Harmony.ChordTones(steps);
        var hint = Harmony.RelativeHint(updated, root, flat);
        Relative = hint ?? "";
        HasRelative = !string.IsNullOrEmpty(hint);
        Triads.Clear();
        foreach (var triad in Harmony.DiatonicTriads(root, updated, flat))
            Triads.Add(new TriadItem(triad.Roman, triad.Name, $"{triad.Degree} · {string.Join(' ', triad.Notes)}"));
        HasTriads = Triads.Count > 0;
        this.RaisePropertyChanged(nameof(MissingTriads));
    }

    public async Task SaveLessonAsync(LessonEditViewModel lesson)
    {
        try
        {
            await gateway.WriteAsync(
                (session, token) => session.Repository.UpdateLessonAsync(lesson.Id, lesson.Title.Trim(), lesson.Body, token),
                CancellationToken.None).ConfigureAwait(false);
            UiThread.Run(() => StatusMessage = "Урок записан в базу.");
        }
        catch (Exception ex)
        {
            UiThread.Run(() => StatusMessage = "Не удалось сохранить урок. " + ex.Message);
        }
    }
}
