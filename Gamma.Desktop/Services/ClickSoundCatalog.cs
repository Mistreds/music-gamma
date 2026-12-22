namespace Gamma.Desktop.Services;

public static class ClickSoundCatalog
{
    public static IReadOnlyList<ClickSound> All { get; } =
    [
        new("click", "Щелчок"),
        new("wood", "Дерево"),
        new("beep", "Бип"),
        new("rim", "Римшот"),
        new("cowbell", "Ковбелл"),
        new("tick", "Тик"),
    ];

    public static bool IsKnown(string id) => All.Any(sound => sound.Id == id);

    public readonly record struct ClickSound(string Id, string Name);
}
