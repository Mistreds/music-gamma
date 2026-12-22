using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public enum ChordGroup
{
    Basic, Barre, Power, Seventh, Suspended, Added, Sixth, Diminished, Extended, Altered, Inversion
}

public enum ChordLevel { Easy = 1, Intermediate, Advanced }

/// <summary>StringIndex follows tab order. Fret -1 mutes the string, 0 leaves it open.</summary>
public sealed record ChordString(int StringIndex, int Fret, int Finger, string Note)
{
    public GuitarStringTemplate String => Fretboard.StandardStrings[StringIndex];
    public int Midi => Fret >= 0 ? String.Midi + Fret : throw new InvalidOperationException("Muted string");
}

public sealed record ChordBarre(int Finger, int Fret, int FromString, int ThroughString);

public sealed record ChordTone(string Degree, string Name, int PitchClass, int Semitones)
{
    internal static ChordTone Create(RootEntity root, string degree)
    {
        int accidental = degree.Count(c => c == '#') - degree.Count(c => c == 'b');
        int number = int.Parse(degree.TrimStart('b', '#'));
        int simple = (number - 1) % 7 + 1;
        int offset = simple switch
        {
            1 => 0, 2 => 2, 3 => 4, 4 => 5, 5 => 7, 6 => 9, 7 => 11,
            _ => throw new ArgumentOutOfRangeException(nameof(degree))
        };
        offset += accidental;
        var label = new string(accidental < 0 ? 'b' : '#', Math.Abs(accidental)) + simple;
        string name = NoteSpelling.Spell(root.PitchClass.Value, root.UseFlats, offset, label);
        return new(degree, name, NoteSpelling.Wrap(root.PitchClass.Value + offset), offset + 12 * ((number - 1) / 7));
    }
}

/// <summary>One recommended grip per symbol, from the thick E string to the thin e.</summary>
public sealed record GuitarChord(string Symbol, string Name, ChordGroup Group, ChordLevel Level,
    RootEntity Root, IReadOnlyList<ChordTone> Formula, IReadOnlyList<ChordString> Strings)
{
    public IReadOnlyList<ChordTone> Tones { get; } = Formula.Where(t => Strings.Any(s => s.Note == t.Name)).ToArray();
    public IReadOnlyList<ChordString> Played { get; } = Strings.Where(s => s.Fret >= 0).ToArray();
    public IReadOnlyList<ChordBarre> Barres { get; } = Strings.Where(s => s.Finger > 0)
        .GroupBy(s => s.Finger).Where(g => g.Count() > 1)
        .Select(g => new ChordBarre(g.Key, g.First().Fret, g.First().StringIndex, g.Last().StringIndex))
        .OrderBy(b => b.Fret).ToArray();

    public bool Matches(string query)
    {
        var text = query.Trim().Replace('♯', '#').Replace('♭', 'b');
        if (Name.Contains(text, StringComparison.OrdinalIgnoreCase)) return true;
        var suffix = Symbol[Root.Id.Length..];
        if (suffix.StartsWith(text, StringComparison.OrdinalIgnoreCase)) return true;
        // Slash chords often leave the bass seventh out of the upper chord's symbol (Am/G).
        if (Group == ChordGroup.Inversion && Tones.Count == 4 && Played[0].Note == Tones[^1].Name &&
            Symbol.Replace("maj7/", "/").Replace("7/", "/").StartsWith(text, StringComparison.OrdinalIgnoreCase))
            return true;
        return (NoteSpelling.Name(Root.PitchClass.Value, false) + suffix).StartsWith(text, StringComparison.OrdinalIgnoreCase)
            || (NoteSpelling.Name(Root.PitchClass.Value, true) + suffix).StartsWith(text, StringComparison.OrdinalIgnoreCase);
    }
}
