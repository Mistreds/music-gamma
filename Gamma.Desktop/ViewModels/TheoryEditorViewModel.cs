using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed record TriadItem(string Roman, string Name, string Detail);

public sealed class LessonEditViewModel(LessonEntity lesson) : ReactiveObject
{
    private string title = lesson.Title;
    private string body = lesson.Body;

    public string Id => lesson.Id;
    public bool IsChanged => Title != lesson.Title || Body != lesson.Body;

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
}

public sealed class TheoryEditorViewModel : ViewModelBase
{
    public TheoryEditorViewModel(ScaleEntity scale, RootEntity root, IReadOnlyList<IntervalNameEntity> intervals,
        IReadOnlyList<LessonEntity> lessons)
    {
        Formula = string.Join("  ", scale.Steps.Select(step => step.DegreeLabel));
        Intervals = string.Join(" — ", Harmony.Intervals(scale,
            intervals.ToDictionary(item => item.SemitoneOffset, item => item.Name)));
        Skeleton = Harmony.Skeleton(scale);
        Relative = Harmony.RelativeHint(scale, root.PitchClass, root.UseFlats) ?? "";
        Triads = Harmony.DiatonicTriads(root.PitchClass, scale, root.UseFlats)
            .Select(t => new TriadItem(t.Roman, t.Name, $"{t.Degree} · {string.Join(' ', t.Notes)}")).ToArray();
        Lessons = lessons;
    }

    public string Formula { get; }
    public string Intervals { get; }
    public string Skeleton { get; }
    public string Relative { get; }
    public bool HasRelative => Relative.Length != 0;
    public bool HasTriads => Triads.Count > 0;
    public IReadOnlyList<TriadItem> Triads { get; }
    public IReadOnlyList<LessonEntity> Lessons { get; }
}
