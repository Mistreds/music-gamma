using Gamma.Core.Audio;
using Gamma.Core.Theory;

namespace Gamma.Core.Training;

public enum StringStatus { Muted, Match, Missing, Uncertain, WrongFret, Extra }

public sealed record StringCheck(ChordString Target, StringStatus Status, int? Heard = null);

public sealed record ChordResult(IReadOnlyList<StringCheck> Strings, IReadOnlyList<int> OtherNotes)
{
    public bool Correct => OtherNotes.Count == 0 &&
        Strings.All(s => s.Status is StringStatus.Muted or StringStatus.Match);
}

public static class ChordJudge
{
    // Match absolute pitches of the grip, including doubled tones and intentional omissions.
    // Only suggest a string for an unexpected note when there is a unique nearby explanation.
    public static ChordResult Compare(GuitarChord chord, DetectedStrum strum)
    {
        if (strum.Quality != StrumQuality.Clear)
            throw new ArgumentException("Cannot grade an indistinct attack.", nameof(strum));

        var notes = strum.Notes.ToHashSet();
        var checks = chord.Strings.Select(s =>
        {
            if (s.Fret < 0) return new StringCheck(s, StringStatus.Muted);
            if (notes.Remove(s.Midi) || strum.Overlaps.Contains(s.Midi))
                return new StringCheck(s, StringStatus.Match, s.Midi);
            return new StringCheck(s, strum.Uncertain.Contains(s.Midi) ? StringStatus.Uncertain : StringStatus.Missing);
        }).ToArray();

        var candidates = checks.Where(c => c.Status is StringStatus.Missing or StringStatus.Uncertain or StringStatus.Muted)
            .SelectMany(c => notes.Where(n => Plausible(c.Target, n)), (c, n) => (Check: c, Midi: n)).ToList();
        foreach (var (check, midi) in candidates)
        {
            if (candidates.Count(pair => pair.Midi == midi || pair.Check == check) != 1) continue;
            var target = check.Target;
            checks[Array.IndexOf(checks, check)] = new(target,
                target.Fret < 0 ? StringStatus.Extra : StringStatus.WrongFret, midi);
            notes.Remove(midi);
        }
        return new(checks, notes.Order().ToArray());
    }

    private static bool Plausible(ChordString target, int midi)
    {
        int fret = midi - target.String.Midi;
        return fret == 0 || (target.Fret >= 0 && fret > 0 && Math.Abs(target.Fret - fret) <= 2);
    }
}
