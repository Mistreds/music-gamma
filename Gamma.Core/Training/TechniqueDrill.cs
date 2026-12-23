using Gamma.Core.Theory;

namespace Gamma.Core.Training;

public sealed record DrillSelection(string Id, int StartFret);

public readonly record struct DrillStep(int StringIndex, int Fret, int Finger, int Midi);

public sealed class TechniqueDrill
{
    private readonly record struct Placement(int StringIndex, int Offset, int Finger);
    private readonly Placement[] pattern;

    private TechniqueDrill(string id, string group, string name, int bpm, string cue, string practice,
        IEnumerable<Placement> steps)
    {
        Id = id;
        Group = group;
        Name = name;
        Bpm = bpm;
        Cue = cue;
        Practice = practice;
        pattern = steps.ToArray();
        Span = pattern.Max(p => p.Offset);
    }

    public string Id { get; }
    public string Group { get; }
    public string Name { get; }
    public int Bpm { get; }
    public string Cue { get; }
    public string Practice { get; }
    public int Span { get; }

    public IReadOnlyList<DrillStep> Build(TuningEntity tuning, int startFret)
    {
        if (startFret < 1 || startFret > tuning.FretCount - Span)
            throw new ArgumentOutOfRangeException(nameof(startFret));

        var strings = tuning.Strings.ToDictionary(s => s.StringIndex, s => s.Midi);
        return pattern.Select(p =>
        {
            int fret = startFret + p.Offset;
            return new DrillStep(p.StringIndex, fret, p.Finger, strings[p.StringIndex] + fret);
        }).ToArray();
    }

    public static IReadOnlyList<TechniqueDrill> All { get; } =
    [
        new("fan", "Растяжка", "Веер", 56,
            "Играйте 1–2–1–3–1–4–1–3 на каждой струне. На каждую долю возвращайтесь к указательному.",
            "Начните на струне D. Снимайте давление после каждой ноты и держите пальцы близко к струне. " +
            "Когда мизинец звучит так же чисто, как средний, повторите рисунок на G, B и тонкой e.",
            Across([3, 2, 1, 0], [0, 1, 2, 3], [1, 2, 1, 3, 1, 4, 1, 3])),
        new("whole-tones", "Растяжка", "Два целых тона", 48,
            "Играйте через лад пальцами 1–2–4–2. Слегка переносите вес руки к звучащему пальцу.",
            "Отработайте четыре ноты на одной струне. Ослабляйте указательный, когда тянетесь мизинцем. " +
            "Проверьте, что при возврате на средний палец нота звучит без дребезга.",
            Across([3, 2, 1, 0], [0, 2, 3, 4], [1, 2, 4, 2])),
        new("pinky-reach", "Растяжка", "Шаг мизинцем", 48,
            "Первые три пальца идут по соседним ладам. Между безымянным и мизинцем пропустите один лад.",
            "Сыграйте 1–2–3–4–3–2–1–2. Дайте кисти двигаться вслед за мизинцем. " +
            "Добейтесь одинаковой длительности нот по обе стороны от широкого шага.",
            Across([3, 2, 1, 0], [0, 1, 2, 4], [1, 2, 3, 4, 3, 2, 1, 2])),
        new("index-reach", "Растяжка", "Шаг указательным", 48,
            "Начните с мизинца. Спускайтесь 4–3–2–1, пропуская лад между средним и указательным.",
            "Начальный лад задаёт место указательного пальца. Мизинец ставьте на четыре лада выше. " +
            "На широком шаге освободите остальные пальцы и позвольте кисти сместиться к порожку.",
            Across([0, 1, 2, 3], [0, 2, 3, 4], [4, 3, 2, 1, 2, 3, 4, 3])),

        new("chromatic", "Синхронизация", "Хроматическая разминка", 60,
            "По одному пальцу на лад. Играйте 1–2–3–4 от басовой E к тонкой e, затем 4–3–2–1 обратно.",
            "Совместите постановку пальца с ударом медиатора. На развороте сыграйте верхнюю ноту дважды. " +
            "Сравните громкость двух ударов и сохраните пульс при смене струны.",
            Across(Fretboard.LowStringToTabIndex, [0, 1, 2, 3], [1, 2, 3, 4])
                .Concat(Across(Fretboard.LowStringToTabIndex.Reverse(), [0, 1, 2, 3], [4, 3, 2, 1]))),
        new("permutation", "Синхронизация", "Перестановка 1–3–2–4", 56,
            "Чередуйте пары 1–3 и 2–4. Перед нотой среднего пальца снимите безымянный со струны.",
            "Выделите фрагмент из двух соседних струн. На переходе 4–1 следите, чтобы мизинец " +
            "вовремя отпустил предыдущую ноту и обе струны не звучали вместе.",
            Across(Fretboard.LowStringToTabIndex, [0, 1, 2, 3], [1, 3, 2, 4])),
        new("ring-pinky", "Синхронизация", "Безымянный и мизинец", 52,
            "Играйте 2–3–4–3, затем 2–4–3–4. Следите за громкостью мизинца на слабой доле.",
            "Оставьте указательный свободным. Сначала сыграйте такт на одной струне, затем перенесите " +
            "тот же рисунок на следующую. Берите каждую ноту отдельным ударом.",
            Across([3, 2, 1, 0], [0, 1, 2, 3], [2, 3, 4, 3, 2, 4, 3, 4])),

        new("spider", "Координация", "Паук", 50,
            "Чередуйте две струны пальцами 1–2–3–4. Вторую четвёрку начните с соседней струны.",
            "Начните на E и A. Сыграйте 1 и 3 на басовой, 2 и 4 на соседней струне. Во второй половине " +
            "такта поменяйте роли струн. Ослабляйте палец сразу после звука, чтобы глушить предыдущую ноту.",
            Spider()),
        new("diagonals", "Координация", "Диагонали", 52,
            "На каждую следующую струну переходите на лад выше. На обратном пути разверните аппликатуру.",
            "Пройдите четыре струны пальцами 1–2–3–4, затем вернитесь по тем же струнам, снова начиная " +
            "с указательного. На дальней струне сыграйте 4 и 1 подряд, сохраняя ритм.",
            Diagonals()),
        new("shift", "Координация", "Смена позиции", 56,
            "После каждой четвёрки перемещайте всю кисть на один лад. Играйте одним и тем же набором пальцев.",
            "На струне G пройдите 1–2–3–4 трижды, каждый раз начиная на лад выше. " +
            "Четвёртую группу начните на лад ниже третьей. На следующем круге вернитесь в исходную позицию.",
            Shifts()),

        new("pedal", "Переменный штрих", "Педальная нота", 64,
            "Вниз играйте опорный бас, вверх отвечайте на двух более тонких струнах. Глушите бас между ударами.",
            "В первом такте играйте бас на E указательным пальцем. Между долями берите две ноты на A, " +
            "одну на D и снова на A. В каждом новом такте сдвигайте рисунок на одну струну.",
            Pedal()),
        new("string-skip", "Переменный штрих", "Через струну", 52,
            "Перескакивайте через одну струну. Вниз играйте на толстой, вверх на тонкой. Глушите промежуточную.",
            "Начните с пары E и D. Сыграйте 1–3–2–4, затем 3–2–4–1. " +
            "Держите кончик медиатора близко к струнам. Проверьте, что струна A остаётся тихой.",
            StringSkips()),
        new("three-per-string", "Переменный штрих", "По три ноты на струне", 60,
            "Играйте 1–2–4 без остановки штриха. Первая нота следующей струны каждый раз меняет направление удара.",
            "Играйте ровные восьмые. На басовой E удары идут вниз, вверх, вниз, на струне A — " +
            "вверх, вниз, вверх. Отметьте, как группы из трёх нот смещаются относительно щелчков метронома.",
            Across([5, 4, 3, 2, 1, 2, 3, 4], [0, 1, 2, 3], [1, 2, 4]))
    ];

    private static IEnumerable<Placement> Across(IEnumerable<int> strings, int[] offsets, int[] fingers)
    {
        foreach (int str in strings)
        foreach (int finger in fingers)
            yield return new(str, offsets[finger - 1], finger);
    }

    private static IEnumerable<Placement> Spider()
    {
        for (int bass = 5; bass >= 1; bass--)
        for (int side = 0; side < 2; side++)
        for (int i = 0; i < 4; i++)
            yield return new(bass - (i + side) % 2, i, i + 1);
    }

    private static IEnumerable<Placement> Diagonals()
    {
        for (int bass = 5; bass >= 3; bass--)
        {
            for (int i = 0; i < 4; i++) yield return new(bass - i, i, i + 1);
            for (int i = 0; i < 4; i++) yield return new(bass - 3 + i, i, i + 1);
        }
    }

    private static IEnumerable<Placement> Shifts()
    {
        foreach (int shift in new[] { 0, 1, 2, 1 })
        for (int i = 0; i < 4; i++)
            yield return new(2, shift + i, i + 1);
    }

    private static IEnumerable<Placement> StringSkips()
    {
        int[] fingers = [1, 3, 2, 4, 3, 2, 4, 1];
        for (int bass = 5; bass >= 2; bass--)
        for (int i = 0; i < fingers.Length; i++)
            yield return new(bass - 2 * (i % 2), fingers[i] - 1, fingers[i]);
    }

    private static IEnumerable<Placement> Pedal()
    {
        (int StringDistance, int Finger)[] answers = [(1, 2), (1, 4), (2, 3), (1, 4)];
        for (int bass = 5; bass >= 2; bass--)
        foreach (var (distance, finger) in answers)
        {
            yield return new(bass, 0, 1);
            yield return new(bass - distance, finger - 1, finger);
        }
    }
}
