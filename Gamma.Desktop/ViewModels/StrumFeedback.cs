using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Core.Training;

namespace Gamma.Desktop.ViewModels;

internal static class StrumFeedback
{
    public static string Describe(GuitarChord chord, ChordResult result)
    {
        if (result.Correct) return $"Верно! Звучание совпадает с {chord.Symbol}.";
        string Note(int midi) => NoteSpelling.WithOctave(NoteSpelling.Name(midi, chord.Root.UseFlats), midi);
        string Target(ChordString s) => NoteSpelling.WithOctave(s.Note, s.Midi);
        static string Position(int fret) => fret == 0 ? "открытая" : $"лад {fret}";
        var issues = result.Strings.Where(s => s.Status is not (StringStatus.Match or StringStatus.Muted)).ToArray();
        if (issues.Length == 1 && result.OtherNotes.Count == 0)
        {
            var issue = issues[0];
            var s = issue.Target;
            int number = s.StringIndex + 1;
            if (issue.Heard is int heard)
            {
                if (issue.Status == StringStatus.Extra)
                    return $"Лишняя {Note(heard)}. Вероятно, звучит открытая {number}-я струна. Приглушите её.";
                return $"Проверьте {number}-ю струну. Слышно {Note(heard)} ({Position(heard - s.String.Midi)}), " +
                    $"нужна {Target(s)} ({Position(s.Fret)}).";
            }
            return issue.Status == StringStatus.Uncertain
                ? $"Трудно различить {Target(s)}. Проверьте {number}-ю струну ({Position(s.Fret)}) отдельно."
                : $"Не слышно {Target(s)}. Проверьте, свободно ли звучит {number}-я струна ({Position(s.Fret)}).";
        }

        List<string> parts = [];
        foreach (var issue in issues)
        {
            var s = issue.Target;
            string detail = issue.Status switch
            {
                StringStatus.Extra => $"приглушите {Note(issue.Heard!.Value)}",
                StringStatus.WrongFret => $"{Note(issue.Heard!.Value)} → {Target(s)}",
                StringStatus.Uncertain => $"проверьте {Target(s)}",
                _ => $"не слышно {Target(s)}"
            };
            parts.Add($"{s.StringIndex + 1}-я · {detail}");
        }
        if (result.OtherNotes.Count > 0) parts.Add("Лишние звуки · " + string.Join(", ", result.OtherNotes.Select(Note)));
        return string.Join("    ", parts);
    }
}
