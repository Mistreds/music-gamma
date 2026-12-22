using System.Globalization;
using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public static class Harmony
{
    private static readonly string[] Roman = ["I", "II", "III", "IV", "V", "VI", "VII"];

    public static IReadOnlyList<string> NotesOf(PitchClass root, IReadOnlyList<int> steps, bool flat)
    {
        var names = new string[steps.Count];
        for (var i = 0; i < steps.Count; i++)
            names[i] = NoteSpelling.Name(root.Value + steps[i], flat);
        return names;
    }

    public static HashSet<int> PitchClassSet(PitchClass root, IReadOnlyList<int> steps)
    {
        var set = new HashSet<int>(steps.Count);
        foreach (var step in steps)
            set.Add(NoteSpelling.Wrap(root.Value + step));
        return set;
    }

    public static string? DegreeAt(PitchClass root, int pitchClass, ScaleEntity scale)
    {
        var interval = NoteSpelling.Wrap(pitchClass - root.Value);
        var index = -1;
        for (var i = 0; i < scale.Steps.Count; i++)
        {
            if (scale.Steps[i].SemitoneOffset == interval)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return null;

        var label = scale.Steps[index].DegreeLabel;
        if (!string.IsNullOrEmpty(label))
            return label;

        return (uint)interval < (uint)NoteSpelling.DegreeLabels.Count
            ? NoteSpelling.DegreeLabels[interval]
            : null;
    }

    public static string NoteAt(PitchClass root, bool flat, ScaleEntity scale, int pitch) =>
        NoteSpelling.Spell(root.Value, flat, pitch - root.Value, DegreeAt(root, pitch, scale));

    public static string Skeleton(ScaleEntity scale) => string.Join("  ", scale.Steps
        .Where(s => NoteSpelling.DegreeIndex(s.DegreeLabel) is 0 or 2 or 4 or 6)
        .GroupBy(s => NoteSpelling.DegreeIndex(s.DegreeLabel))
        .Select(g => g.OrderBy(s => s.DegreeLabel.Length).First().DegreeLabel));

    public static IReadOnlyList<string> Intervals(ScaleEntity scale, IReadOnlyDictionary<int, string> names)
    {
        var steps = scale.Steps;
        var fallback = ConsecutiveIntervals(steps.Select(s => s.SemitoneOffset).ToArray(), names);
        return steps.Select((s, i) =>
        {
            var next = steps[(i + 1) % steps.Count];
            int a = NoteSpelling.DegreeIndex(s.DegreeLabel), b = NoteSpelling.DegreeIndex(next.DegreeLabel);
            if (a < 0 || b < 0)
                return fallback[i];
            int semitones = NoteSpelling.Wrap(next.SemitoneOffset - s.SemitoneOffset);
            if (steps.Count == 1) return "ч8";
            int letters = (b - a + 7) % 7;
            int[] major = [0, 2, 4, 5, 7, 9, 11];
            var perfect = letters is 0 or 3 or 4;
            var quality = (semitones - major[letters]) switch
            {
                0 => perfect ? "ч" : "б",
                -1 => perfect ? "ум" : "м",
                1 => "ув",
                -2 when !perfect => "ум",
                _ => null
            };
            return quality is null ? fallback[i] : quality + (letters + 1);
        }).ToArray();
    }

    public static string ChordTones(IReadOnlyList<int> steps)
    {
        var has = (int interval) => steps.Contains(interval);
        List<string> parts = ["1"];
        if (has(4))
            parts.Add("3");
        else if (has(3))
            parts.Add("b3");
        if (has(7))
            parts.Add("5");
        else if (has(6))
            parts.Add("b5");
        if (has(10))
            parts.Add("b7");
        else if (has(11))
            parts.Add("7");
        return string.Join("  ", parts);
    }

    public static TriadQuality TriadQualityOf(int third, int fifth)
    {
        if (third == 4 && fifth == 7)
            return TriadQuality.Maj;
        if (third == 3 && fifth == 7)
            return TriadQuality.Min;
        if (third == 3 && fifth == 6)
            return TriadQuality.Dim;
        if (third == 4 && fifth == 8)
            return TriadQuality.Aug;
        if (fifth == 6)
            return TriadQuality.Dim;
        if (third == 4)
            return TriadQuality.Maj;
        return TriadQuality.Min;
    }

    public static IReadOnlyList<Triad> DiatonicTriads(PitchClass root, ScaleEntity scale, bool flat)
    {
        var steps = scale.Steps;
        if (steps.Count != 7)
            return [];

        var triads = new Triad[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i].SemitoneOffset;
            var third = steps[(i + 2) % steps.Count].SemitoneOffset - step;
            var fifth = steps[(i + 4) % steps.Count].SemitoneOffset - step;
            var wrappedThird = NoteSpelling.Wrap(third);
            var wrappedFifth = NoteSpelling.Wrap(fifth);
            var quality = TriadQualityOf(wrappedThird, wrappedFifth);
            var suffix = quality switch
            {
                TriadQuality.Min => "m",
                TriadQuality.Dim => "dim",
                TriadQuality.Aug => "aug",
                _ => "",
            };
            var degree = string.IsNullOrEmpty(steps[i].DegreeLabel)
                ? FallbackDegree(step, i)
                : steps[i].DegreeLabel;
            var tonic = NoteAt(root, flat, scale, root.Value + step);
            triads[i] = new Triad(
                degree,
                RomanOf(i, quality),
                tonic + suffix,
                quality,
                [
                    tonic,
                    NoteAt(root, flat, scale, root.Value + step + wrappedThird),
                    NoteAt(root, flat, scale, root.Value + step + wrappedFifth),
                ]);
        }

        return triads;
    }

    public static string? RelativeHint(ScaleEntity scale, PitchClass root, bool flat)
    {
        var template = scale.RelativeHintTemplate;
        if (string.IsNullOrEmpty(template))
            return null;
        if (scale.RelativePcOffset is not int offset || !template.Contains("{note}", StringComparison.Ordinal))
            return template;

        var note = NoteAt(root, flat, scale, root.Value + offset);
        return template.Replace("{note}", note, StringComparison.Ordinal);
    }

    public static IReadOnlyList<string> ConsecutiveIntervals(
        IReadOnlyList<int> steps,
        IReadOnlyDictionary<int, string> intervalNames)
    {
        var names = new string[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var start = steps[i];
            var end = i + 1 < steps.Count ? steps[i + 1] : 12;
            var gap = end - start;
            names[i] = intervalNames.TryGetValue(gap, out var name)
                ? name
                : gap.ToString(CultureInfo.InvariantCulture);
        }

        return names;
    }

    private static string RomanOf(int index, TriadQuality quality)
    {
        var baseRoman = (uint)index < (uint)Roman.Length
            ? Roman[index]
            : (index + 1).ToString(CultureInfo.InvariantCulture);
        return quality switch
        {
            TriadQuality.Min => baseRoman.ToLowerInvariant(),
            TriadQuality.Dim => baseRoman.ToLowerInvariant() + "°",
            TriadQuality.Aug => baseRoman + "+",
            _ => baseRoman,
        };
    }

    private static string FallbackDegree(int step, int index) =>
        (uint)step < (uint)NoteSpelling.DegreeLabels.Count
            ? NoteSpelling.DegreeLabels[step]
            : (index + 1).ToString(CultureInfo.InvariantCulture);
}
