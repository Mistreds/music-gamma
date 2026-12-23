using Gamma.Core.Primitives;
using Gamma.Core.Themes;

namespace Gamma.Core.Theory;

public static class UserSettingKeys
{
    public const string Theme = "theme";
    public const string Bpm = "bpm";
    public const string PauseBars = "pauseBars";
    public const string Loop = "loop";
    public const string MetronomeEighths = "metronomeEighths";
    public const string Metronome = "metronome";
    public const string MusicVolume = "musicVolume";
    public const string ClickVolume = "clickVolume";
    public const string ClickSounds = "clickSounds";
    public const string Chords = "local.chords";
    public const string Output = "local.output";
    public const string Musician = "local.musician";
}

public static class UserSettingDefaults
{
    public const string ThemeId = ThemeCatalog.DefaultId;
    public const int Bpm = 80;
    public const bool Loop = true;
    public const bool Metronome = false;
    public const double MusicVolume = 0.8;
    public const double ClickVolume = 0.75;
    public const string ClickSounds = "click";
}

public static class PositionIds
{
    public const string Neck = "neck";
    public const string One = "1";
    public const string Two = "2";
    public const string Three = "3";
    public const string Four = "4";
    public const string Five = "5";
}

public sealed record GuitarStringTemplate(string Id, string Name, int Midi);

public static class Fretboard
{
    public const int FretCount = 24;
    public const string StandardTuningId = "standard";

    public static IReadOnlyList<int> InlayFrets { get; } = [3, 5, 7, 9, 12, 15, 17, 19, 21, 24];

    /// <summary>Pentatonic box row 0 is the low E string. Values are tab string indexes (0 = high e).</summary>
    public static IReadOnlyList<int> LowStringToTabIndex { get; } = [5, 4, 3, 2, 1, 0];

    public static IReadOnlyList<GuitarStringTemplate> StandardStrings { get; } =
    [
        new("e", "1 (e)", 64),
        new("B", "2 (B)", 59),
        new("G", "3 (G)", 55),
        new("D", "4 (D)", 50),
        new("A", "5 (A)", 45),
        new("E", "6 (E)", 40),
    ];
}

public static class RootCatalog
{
    public static IReadOnlyList<RootEntity> All { get; } =
    [
        new("C", new PitchClass(0), false, 0),
        new("C#", new PitchClass(1), false, 1),
        new("Db", new PitchClass(1), true, 2),
        new("D", new PitchClass(2), false, 3),
        new("Eb", new PitchClass(3), true, 4),
        new("E", new PitchClass(4), false, 5),
        new("F", new PitchClass(5), true, 6),
        new("F#", new PitchClass(6), false, 7),
        new("Gb", new PitchClass(6), true, 8),
        new("G", new PitchClass(7), false, 9),
        new("Ab", new PitchClass(8), true, 10),
        new("A", new PitchClass(9), false, 11),
        new("Bb", new PitchClass(10), true, 12),
        new("B", new PitchClass(11), false, 13),
    ];
}

public static class PositionCatalog
{
    public const string Upper = "@12";
    public static string BaseId(string id) => id.EndsWith(Upper, StringComparison.Ordinal) ? id[..^3] : id;
    public static IReadOnlyList<PositionEntity> All { get; } = Build();

    private static List<PositionEntity> Build()
    {
        List<PositionEntity> positions = [new(PositionIds.Neck, "Весь гриф", 0, null)];
        for (int i = 1; i <= 5; i++)
            positions.Add(new($"{i}", $"Позиция {i}", i, i - 1));
        foreach (var form in "EDCAG")
            positions.Add(new($"caged-{char.ToLowerInvariant(form)}", $"CAGED · {form}", positions.Count, null));
        for (int i = 1; i <= 7; i++)
            positions.Add(new($"3nps-{i}", $"3NPS · {i}", positions.Count, null));
        foreach (var form in positions.Skip(1).ToArray())
            positions.Add(new(form.Id + Upper, form.NameRu + " · +12", positions.Count, null));
        return positions;
    }
}
