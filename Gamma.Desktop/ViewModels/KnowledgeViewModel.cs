using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Desktop.ViewModels;

public sealed record NoteDegree(string Name, string Degree, bool IsTonic);

public sealed class KnowledgeViewModel(ScaleEntity scale, RootEntity root, TuningEntity tuning) : ViewModelBase
{
    public string Title => scale.NameRu;
    public string NameEn => scale.NameEn;
    public string Character => scale.Character;
    public string GuitarUse => scale.GuitarUse;
    public string Source => scale.Source;
    public string TonicText { get; } = BuildTonicText(tuning, root);

    public IReadOnlyList<NoteDegree> Pitches { get; } = scale.Steps.Select(step => new NoteDegree(
        NoteSpelling.Spell(root.PitchClass.Value, root.UseFlats, step.SemitoneOffset, step.DegreeLabel),
        step.DegreeLabel, step.SemitoneOffset == 0)).ToArray();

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
