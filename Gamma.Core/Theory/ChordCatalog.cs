using Gamma.Core.Primitives;
using static Gamma.Core.Theory.ChordGroup;
using static Gamma.Core.Theory.ChordLevel;

namespace Gamma.Core.Theory;

public static class ChordCatalog
{
    // One digit per string, E A D G B e. Matching finger numbers indicate a barre.
    // In a movable grip zero is a reference fret. Open grips keep their absolute frets.
    private sealed record Grip(string Frets, string Fingers, ChordLevel OpenLevel = Easy)
    {
        public int Shift(int bass)
        {
            int first = Frets.AsSpan().IndexOfAnyExcept('x');
            int lowest = Frets.Where(c => c != 'x').Min() - '0';
            int open = Fretboard.StandardStrings[Fretboard.LowStringToTabIndex[first]].Midi;
            int firstPosition = -lowest;
            return firstPosition + NoteSpelling.Wrap(bass - open - (Frets[first] - '0') - firstPosition);
        }

        public ChordString[] Place(int shift, ChordTone[] tones, bool movable)
        {
            // At the nut the open strings take over the index finger's work.
            bool atNut = movable && Frets.Any(c => c != 'x' && c - '0' + shift == 0);
            return Fretboard.LowStringToTabIndex.Select((index, i) =>
            {
                if (Frets[i] == 'x') return new ChordString(index, -1, 0, "");
                int fret = Frets[i] - '0' + shift;
                int finger = fret == 0 ? 0 : Fingers[i] - '0' - (atNut ? 1 : 0);
                int pitch = (Fretboard.StandardStrings[index].Midi + fret) % 12;
                var tone = tones.Single(t => t.PitchClass == pitch);
                return new ChordString(index, fret, finger, tone.Name);
            }).ToArray();
        }
    }

    private sealed record Form(string Suffix, string Name, ChordGroup Group, ChordLevel Level,
        string Degrees, Grip Shape, Grip? Alternate = null, string Bass = "1");

    // The full formula is independent of the voicing. GuitarChord.Tones lists what actually sounds.
    private static readonly Form[] Forms =
    [
        new("", "Мажор", Barre, Intermediate, "1 3 5", new("022100", "134211"), new("x0222x", "x1333x")),
        new("m", "Минор", Barre, Intermediate, "1 b3 5", new("022000", "134111"), new("x02210", "x13421")),
        new("5", "Квинтаккорд", Power, Easy, "1 5", new("022xxx", "134xxx"), new("x022xx", "x134xx")),

        new("7", "Доминантсептаккорд", Seventh, Intermediate, "1 3 5 b7", new("020100", "131211"), new("x02020", "x13141")),
        new("maj7", "Большой мажорный септаккорд", Seventh, Intermediate, "1 3 5 7", new("0x110x", "1x342x"), new("x0212x", "x1324x")),
        new("m7", "Малый минорный септаккорд", Seventh, Intermediate, "1 b3 5 b7", new("020000", "131111"), new("x02010", "x13121")),
        new("mMaj7", "Большой минорный септаккорд", Seventh, Advanced, "1 b3 5 7", new("021000", "132111"), new("x02110", "x14231")),

        new("sus2", "С задержанием на секунду", Suspended, Intermediate, "1 2 5", new("x02200", "x13411"), new("xx0230", "xx1341")),
        new("sus4", "С задержанием на кварту", Suspended, Intermediate, "1 4 5", new("022200", "133311"), new("x02230", "x12341")),
        new("7sus2", "Септаккорд с секундой", Suspended, Intermediate, "1 2 5 b7", new("x02000", "x13111")),
        new("7sus4", "Септаккорд с квартой", Suspended, Intermediate, "1 4 5 b7", new("020200", "131411"), new("x02030", "x13141")),
        new("maj7sus2", "Большая септима и секунда", Suspended, Advanced, "1 2 5 7", new("x02100", "x13211")),
        new("9sus4", "Нонаккорд с квартой", Suspended, Intermediate, "1 4 5 b7 9", new("x33333", "x11111")),

        new("add9", "Мажор с ноной", Added, Intermediate, "1 3 5 9", new("x32033", "x32144")),
        new("madd9", "Минор с ноной", Added, Advanced, "1 b3 5 9", new("x53x55", "x21x34")),
        new("add11", "Мажор с ундецимой", Added, Advanced, "1 3 5 11", new("x54233", "x43122")),
        new("madd11", "Минор с ундецимой", Added, Advanced, "1 b3 5 11", new("0x2203", "1x2314")),

        new("6", "Мажор с секстой", Sixth, Intermediate, "1 3 5 6", new("x02222", "x13333")),
        new("m6", "Минор с секстой", Sixth, Advanced, "1 b3 5 6", new("x02212", "x13324")),
        new("6/9", "Мажор с секстой и ноной", Sixth, Intermediate, "1 3 5 6 9", new("x32233", "x21134")),
        new("m6/9", "Минор с секстой и ноной", Sixth, Advanced, "1 b3 5 6 9", new("x31233", "x31244")),

        new("dim", "Уменьшённое трезвучие", Diminished, Intermediate, "1 b3 b5", new("x0121x", "x1243x")),
        new("aug", "Увеличенное трезвучие", Diminished, Intermediate, "1 3 #5", new("x0322x", "x1423x"), new("0x211x", "1x423x")),
        new("dim7", "Уменьшённый септаккорд", Diminished, Intermediate, "1 b3 b5 bb7", new("x2313x", "x2314x")),
        new("m7b5", "Полууменьшённый", Diminished, Intermediate, "1 b3 b5 b7", new("x0101x", "x1324x")),

        new("9", "Доминантнонаккорд", Extended, Intermediate, "1 3 5 b7 9", new("x32333", "x21333")),
        new("maj9", "Большой мажорный с ноной", Extended, Advanced, "1 3 5 7 9", new("x32433", "x21433")),
        new("m9", "Минорный нонаккорд", Extended, Advanced, "1 b3 5 b7 9", new("x3133x", "x2134x")),
        new("mMaj9", "Минор с большой септимой и ноной", Extended, Advanced, "1 b3 5 7 9", new("x3143x", "x2143x")),
        new("11", "Ундецимаккорд", Extended, Advanced, "1 3 5 b7 9 11", new("x32331", "x32441")),
        new("m11", "Минорный ундецимаккорд", Extended, Advanced, "1 b3 5 b7 9 11", new("x31331", "x21331")),
        new("13", "Терцдецимаккорд", Extended, Advanced, "1 3 5 b7 9 11 13", new("0x0122", "1x1234")),
        new("maj13", "Большой мажорный с 13-й", Extended, Advanced, "1 3 5 7 9 11 13", new("0x1122", "1x2233")),
        new("m13", "Минорный с 13-й", Extended, Advanced, "1 b3 5 b7 9 11 13", new("0x0022", "1x1134")),

        new("7b5", "Септаккорд с пониженной квинтой", Altered, Intermediate, "1 3 b5 b7", new("x0102x", "x1213x")),
        new("7#5", "Септаккорд с повышенной квинтой", Altered, Advanced, "1 3 #5 b7", new("x0302x", "x1413x")),
        new("maj7b5", "Большая септима и пониженная квинта", Altered, Intermediate, "1 3 b5 7", new("x0112x", "x1234x")),
        new("maj7#5", "Большая септима и повышенная квинта", Altered, Advanced, "1 3 #5 7", new("x0312x", "x1423x")),
        new("7b9", "Септаккорд с малой ноной", Altered, Advanced, "1 3 5 b7 b9", new("x3232x", "x2131x")),
        new("7#9", "Септаккорд с увеличенной ноной", Altered, Advanced, "1 3 5 b7 #9", new("x3234x", "x2134x")),
        new("7sus4b9", "Кварта и малая нона", Altered, Advanced, "1 4 5 b7 b9", new("x3332x", "x2341x")),
        new("7#11", "Увеличенная ундецима", Altered, Advanced, "1 3 5 b7 #11", new("x3435x", "x1324x")),
        new("7b13", "Малая терцдецима", Altered, Advanced, "1 3 5 b7 b13", new("0x011x", "1x123x")),
        new("maj7#11", "Большая септима и увеличенная ундецима", Altered, Advanced, "1 3 5 7 #11", new("x3445x", "x1234x")),
        new("9b5", "Нонаккорд с пониженной квинтой", Altered, Advanced, "1 3 b5 b7 9", new("x32332", "x21331")),
        new("9#5", "Нонаккорд с повышенной квинтой", Altered, Advanced, "1 3 #5 b7 9", new("x32334", "x21334")),
        new("m9b5", "Полууменьшённый с ноной", Altered, Advanced, "1 b3 b5 b7 9", new("x31332", "x31442")),
        new("maj9#11", "Большой нонаккорд с увеличенной 11-й", Altered, Advanced, "1 3 5 7 9 #11", new("x32432", "x21431")),
        new("13b9", "Терцдецимаккорд с малой ноной", Altered, Advanced, "1 3 5 b7 b9 11 13", new("0x0121", "1x1232")),
        new("13#9", "Терцдецимаккорд с увеличенной ноной", Altered, Advanced, "1 3 5 b7 #9 11 13", new("0x0123", "1x1234")),

        new("", "Мажор с терцией в басу", Inversion, Intermediate, "1 3 5", new("xx2010", "xx3121"), Bass: "3"),
        new("", "Мажор с квинтой в басу", Inversion, Intermediate, "1 3 5", new("xx5553", "xx3331"), Bass: "5"),
        new("m", "Минор с терцией в басу", Inversion, Intermediate, "1 b3 5", new("xx101x", "xx213x"), Bass: "b3"),
        new("m", "Минор с квинтой в басу", Inversion, Intermediate, "1 b3 5", new("xx5543", "xx3421"), Bass: "5"),
        new("7", "Доминантсептаккорд с терцией в басу", Inversion, Advanced, "1 3 5 b7", new("xx2313", "xx2314"), Bass: "3"),
        new("7", "Доминантсептаккорд с квинтой в басу", Inversion, Intermediate, "1 3 5 b7", new("xx5556", "xx1112"), Bass: "5"),
        new("7", "Доминантсептаккорд с септимой в басу", Inversion, Intermediate, "1 3 5 b7", new("x3423x", "x2413x"), Bass: "b7"),
        new("m7", "Минорный септаккорд с терцией в басу", Inversion, Intermediate, "1 b3 5 b7", new("xx1313", "xx1314"), Bass: "b3"),
        new("m7", "Минорный септаккорд с квинтой в басу", Inversion, Intermediate, "1 b3 5 b7", new("xx5546", "xx2314"), Bass: "5"),
        new("m7", "Минорный септаккорд с септимой в басу", Inversion, Intermediate, "1 b3 5 b7", new("xx8888", "xx1111"), Bass: "b7"),
        new("maj7", "Большой септаккорд с терцией в басу", Inversion, Advanced, "1 3 5 7", new("xx2413", "xx2413"), Bass: "3"),
        new("maj7", "Большой септаккорд с квинтой в басу", Inversion, Intermediate, "1 3 5 7", new("xx5557", "xx1113"), Bass: "5"),
        new("maj7", "Большой септаккорд с септимой в басу", Inversion, Intermediate, "1 3 5 7", new("xx9988", "xx2311"), Bass: "7"),
    ];

    private static readonly Dictionary<string, Grip> Open = new()
    {
        ["C"] = new("x32010", "x32010"), ["D"] = new("xx0232", "xx0132"),
        ["E"] = new("022100", "023100"), ["G"] = new("320003", "210003"),
        ["A"] = new("x02220", "x01230"), ["Am"] = new("x02210", "x02310"),
        ["Dm"] = new("xx0231", "xx0231"), ["Em"] = new("022000", "023000"),
        ["E5"] = new("022xxx", "012xxx"), ["A5"] = new("x022xx", "x012xx"),
        ["D5"] = new("xx023x", "xx012x"),
        ["C7"] = new("x32310", "x32410", Intermediate), ["D7"] = new("xx0212", "xx0213"),
        ["E7"] = new("020100", "020100"), ["G7"] = new("320001", "320001"),
        ["A7"] = new("x02020", "x01020"), ["B7"] = new("x21202", "x21304", Intermediate),
        ["Cmaj7"] = new("x32000", "x32000"), ["Dmaj7"] = new("xx0222", "xx0123"),
        ["Emaj7"] = new("021100", "031200"), ["Fmaj7"] = new("xx3210", "xx3210"),
        ["Amaj7"] = new("x02120", "x02130"), ["Gmaj7"] = new("320002", "310002"),
        ["Am7"] = new("x02010", "x02010"), ["Em7"] = new("020000", "020000"),
        ["Dm7"] = new("xx0211", "xx0211"), ["Bm7"] = new("x20202", "x10203"),
        ["Asus2"] = new("x02200", "x01200"), ["Dsus2"] = new("xx0230", "xx0120"),
        ["Asus4"] = new("x02230", "x01230"), ["Dsus4"] = new("xx0233", "xx0123"),
        ["Esus4"] = new("022200", "012300"), ["A7sus4"] = new("x02030", "x01020"),
        ["D7sus4"] = new("xx0213", "xx0213"), ["E7sus4"] = new("020200", "010200"),
        ["Cadd9"] = new("x32033", "x21034"), ["Gadd9"] = new("320203", "320104"),
        ["Aadd9"] = new("x02420", "x01420"), ["Amadd9"] = new("x02410", "x02410", Intermediate),
        ["Emadd9"] = new("024000", "013000"), ["E6"] = new("022120", "023140", Intermediate),
        ["G6"] = new("320000", "320000"), ["D6"] = new("xx0202", "xx0102"),
        ["A6"] = new("x02222", "x01111", Intermediate), ["A/E"] = new("002220", "001230"),
        ["Em6"] = new("022020", "012030"), ["Am6"] = new("x02212", "x02314"),
        ["C/E"] = new("032010", "032010"), ["C/G"] = new("332010", "342010"),
        ["D/F#"] = new("2x0232", "1x0234", Intermediate), ["D/A"] = new("x00232", "x00132"),
        ["G/B"] = new("x20003", "x10003"), ["G/D"] = new("xx0003", "xx0003"),
        ["Am/C"] = new("x32210", "x42310"), ["Am/E"] = new("002210", "002310"),
        ["Em/G"] = new("322000", "312000"), ["Em/B"] = new("x22000", "x12000"),
        ["D7/C"] = new("x30232", "x30142"),
        ["Am7/G"] = new("302010", "302010"), ["Em7/D"] = new("xx0000", "xx0000"),
        ["Cmaj7/B"] = new("x22010", "x23010"), ["Gmaj7/F#"] = new("2x0003", "1x0002"),
        ["Dmaj7/C#"] = new("x40222", "x30111", Intermediate),
    };

    public static IReadOnlyList<GuitarChord> All { get; } = Build();

    private static List<GuitarChord> Build()
    {
        var chords = new List<GuitarChord>();
        foreach (var form in Forms)
        foreach (var root in RootCatalog.All)
        {
            // Prefer Db major and C# minor. Enharmonic spellings share one practice card.
            if (root.Id == "Gb" || root.Id == (form.Degrees.Contains("b3") ? "Db" : "C#")) continue;
            var tones = form.Degrees.Split(' ').Select(d => ChordTone.Create(root, d)).ToArray();
            var bass = tones.Single(t => t.Degree == form.Bass);
            string symbol = root.Id + form.Suffix + (form.Bass == "1" ? "" : "/" + bass.Name);
            var group = form.Group;
            var level = form.Level;
            int shift = 0;
            bool fixedGrip = Open.TryGetValue(symbol, out var grip);
            if (grip is not null)
            {
                if (group == Barre) group = Basic;
                level = grip.OpenLevel;
            }
            else
            {
                grip = form.Shape;
                shift = grip.Shift(bass.PitchClass);
                if (form.Alternate is { } other)
                {
                    int alternateShift = other.Shift(bass.PitchClass);
                    if (alternateShift < shift) (grip, shift) = (other, alternateShift);
                }
            }
            chords.Add(new(symbol, form.Name, group, level, root, tones, grip.Place(shift, tones, !fixedGrip)));
        }
        return chords;
    }
}
