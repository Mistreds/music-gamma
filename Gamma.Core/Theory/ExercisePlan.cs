using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public sealed record ExercisePlan(string Label, IReadOnlyList<TabEvent> Notes)
{
    internal static IReadOnlyList<TabEvent> InDirection(IReadOnlyList<TabEvent> ascending, RunDirection direction) =>
        direction switch
        {
            // The top note ends the ascent and is picked again to start the descent.
            RunDirection.Both => [.. ascending, .. ascending.Reverse()],
            RunDirection.Down => [.. ascending.Reverse()],
            _ => ascending
        };

    public static IReadOnlyList<ExercisePlan> Ranges(IReadOnlyList<TabEvent> events, RunDirection direction)
    {
        List<ExercisePlan> ranges = [new("Вся позиция", events)];
        var rise = events.OrderBy(n => n.Midi).DistinctBy(n => n.Midi).ToArray();
        for (int i = 0; i < rise.Length; i++)
        {
            if (rise[i].Degree != "1") continue;
            for (int j = i + 1; j < rise.Length; j++)
            {
                if (rise[j].Degree != "1") continue;
                var section = rise[i..(j + 1)];
                var low = NoteSpelling.WithOctave(rise[i].Name, rise[i].Midi);
                var high = NoteSpelling.WithOctave(rise[j].Name, rise[j].Midi);
                ranges.Add(new($"Тоники {low}–{high}", InDirection(section, direction)));
            }
        }
        return ranges;
    }

    public static Dictionary<FretCell, int?> Fingers(IEnumerable<FretOverrideEntity> overrides,
        RootEntity root, TuningEntity tuning)
    {
        Dictionary<FretCell, int?> result = [];
        foreach (var item in overrides.OrderBy(o => o.RootId != null))
            if (FretOverridePlacement.TryResolve(item, tuning, root.PitchClass, out int fret))
                result[new(item.StringIndex, fret)] = item.IsEnabled ? item.Finger : null;
        return result;
    }

    public static string Check(IReadOnlyList<TabEvent> steps, ScaleEntity scale, RootEntity root)
    {
        if (steps.Count == 0) return "Нет доступных нот.";
        var heights = steps.Select(s => s.Midi).ToHashSet();
        for (int m = heights.Min(); m < heights.Max(); m++)
        {
            if (heights.Contains(m) || Harmony.DegreeAt(root.PitchClass, m, scale) == null) continue;
            var name = NoteSpelling.WithOctave(Harmony.NoteAt(root.PitchClass, root.UseFlats, scale, m), m);
            return $"Пропуск {name}. Выберите другое расположение или добавьте ноту в редакторе.";
        }
        return steps.Any(s => s.Degree == "") ? "В проходе есть ноты вне гаммы." : "";
    }
}
