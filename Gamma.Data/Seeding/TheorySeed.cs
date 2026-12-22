namespace Gamma.Data.Seeding;

internal readonly record struct StepSeed(int SemitoneOffset, string DegreeLabel);

internal readonly record struct LessonSeed(string Id, string Title, string Body);

internal sealed record ScaleSeed(
    string Id,
    string CategoryId,
    string NameRu,
    string NameEn,
    string Character,
    string GuitarUse,
    string Source,
    string? RelativeHintTemplate,
    int? RelativePcOffset,
    IReadOnlyList<StepSeed> Steps);

internal static class TheorySeed
{
    private const string RelativeMajorPent =
        "Относительная мажорная пентатоника — {note} (те же ноты, тоника на b3).";

    private const string RelativeMinorPent =
        "Относительная минорная пентатоника — {note} (те же ноты, тоника на 6).";

    private const string RelativeAeolian =
        "Относительный минор (эолийский) — {note}.";

    private const string RelativeIonian =
        "Относительный мажор (ионийский) — {note}.";

    private const string DorianHint =
        "Как натуральный минор, но с натуральной 6. Родственен миксолидийскому на IV.";

    private const string MixolydianHint =
        "Мажор с b7. Это V лад мажора: {note} Ionian.";

    internal static readonly (string Id, string NameRu)[] Categories =
    [
        ("pentatonic", "Пентатоника"),
        ("mode", "Лады"),
        ("scale", "Гаммы"),
        ("symmetric", "Симметричные"),
    ];

    internal static readonly (string Alias, string ScaleId)[] Aliases =
    [
        ("blues", "blues-minor"),
    ];

    internal static readonly string[] IntervalNames =
    [
        "1", "м2", "б2", "м3", "б3", "ч4", "тт", "ч5", "м6", "б6", "м7", "б7",
    ];

    /// <summary>
    /// Minor-pentatonic CAGED boxes. Row 0 is the low E string. Offsets match src/theory/positions.ts.
    /// </summary>
    internal static readonly int[][][] PentBoxes =
    [
        [
            [0, 3],
            [0, 2],
            [0, 2],
            [0, 2],
            [0, 3],
            [0, 3],
        ],
        [
            [3, 5],
            [2, 5],
            [2, 5],
            [2, 4],
            [3, 5],
            [3, 5],
        ],
        [
            [5, 7],
            [5, 7],
            [5, 7],
            [4, 7],
            [5, 8],
            [5, 7],
        ],
        [
            [7, 10],
            [7, 10],
            [7, 9],
            [7, 9],
            [8, 10],
            [7, 10],
        ],
        [
            [-2, 0],
            [-2, 0],
            [-3, 0],
            [-3, 0],
            [-2, 0],
            [-2, 0],
        ],
    ];

    internal static readonly LessonSeed[] Lessons =
    [
        new(
            "intervals",
            "Интервалы",
            "Полутон — один лад. Тон — два лада. Ступени от тоники: 1 (унисон), b3 (малая терция, 3 полутона), 3 (большая, 4), 4 (5), 5 (7), b7 (10). На гитаре удобно считать по одной струне: 1 лад = m2, 2 лада = M2, 3 = m3, 4 = M3, 5 = P4, 7 = P5."),
        new(
            "degrees",
            "Зачем ступени, а не только ноты",
            "A C D E G в A minor pent — это 1 b3 4 5 b7. Та же форма на 3-м ладу — G Bb C D F. Выучив ступени, ты переносишь бокс, а не заново учишь ноты. В импровизации сильные доли сажай на 1, 3/b3, 5, b7."),
        new(
            "pent-vs-modes",
            "Пентатоника и лады",
            "Минорная пентатоника — это эолийский / дорийский / фригийский без 2 и 6. Поэтому она «безопасна»: нет нот, которые сильно спорят с аккордом. Mixolydian добавляет большую 3 и 6 к мажорному звучанию при том же b7. Dorian — минор с яркой 6. Не начинай рок-рифф с локрийского."),
        new(
            "caged",
            "Пять позиций",
            "Пять боксов минорной пентатоники — это один гриф, разрезанный на удобный захват. Позиция 1: тоника указательным на 6-й струне (A — 5-й лад). Сдвиг на N ладов = новая тональность. Цель не вызубрить пять клеток, а связать соседние: слайд из конца бокса 1 в бокс 2."),
        new(
            "relative",
            "Относительные гаммы",
            "C major pentatonic = A minor pentatonic. Разница только в том, какую ноту ты считаешь домом. В мажоре дом — C (1), в миноре — A (1). На грифе это одни и те же точки. Тонику подсвечивай и пой её вслух."),
        new(
            "practice",
            "Как заниматься",
            "8 мин — выбранный бокс вверх/вниз под клик. 5 мин — соедини две соседние позиции. 5 мин — один аккорд (для A pent: Am или A7) и попадания в 1 и 5 на «раз». Темп сначала 60–80, восьмые ровные. Громкость и атака важнее лишних нот."),
    ];

    internal static IReadOnlyList<ScaleSeed> Scales { get; } =
    [
        Scale(
            "minor-pentatonic", "pentatonic", "Минорная пентатоника", "Minor pentatonic",
            [0, 3, 5, 7, 10], ["1", "b3", "4", "5", "b7"],
            "Пять нот без полутонов: 1 b3 4 5 b7. Домашняя гамма рока и блюза.",
            "Риффы и соло поверх минора и доминанты с той же тоникой (Am, A7). Пять боксов CAGED.",
            "Wikipedia · Pentatonic scale; jazzguitar.be",
            RelativeMajorPent, 3),
        Scale(
            "major-pentatonic", "pentatonic", "Мажорная пентатоника", "Major pentatonic",
            [0, 2, 4, 7, 9], ["1", "2", "3", "5", "6"],
            "Мажор без 4 и 7: 1 2 3 5 6. Те же ноты, что у относительной минорной пентатоники.",
            "Кантри, классический рок, мажорные темы. C major pent = A minor pent.",
            "Wikipedia · Pentatonic scale",
            RelativeMinorPent, -3),
        Scale(
            "egyptian", "pentatonic", "Египетская / suspended", "Suspended pentatonic",
            [0, 2, 5, 7, 10], ["1", "2", "4", "5", "b7"],
            "Второй лад мажорной пентатоники: 1 2 4 5 b7. Нет терции — звук «подвешенный».",
            "Открытые риффы, саспенд-гармония, фолк и модальный рок.",
            "Wikipedia · Pentatonic scale (modes)"),
        Scale(
            "man-gong", "pentatonic", "Man Gong / blues minor pent", "Blues minor pentatonic",
            [0, 3, 5, 8, 10], ["1", "b3", "4", "b6", "b7"],
            "Третий лад мажорной пентатоники: 1 b3 4 b6 b7.",
            "Тёмный пентатонический цвет, японские/блюзовые окраски без классической квинты как опоры.",
            "Wikipedia · Pentatonic scale (modes)"),
        Scale(
            "ritusen", "pentatonic", "Ritsusen / yo", "Ritsusen (yo) pentatonic",
            [0, 2, 5, 7, 9], ["1", "2", "4", "5", "6"],
            "Четвёртый лад мажорной пентатоники: 1 2 4 5 6. Японский yo / «blues major».",
            "Модальные темы, фолк, отсутствие терции даёт нейтральный лад.",
            "Wikipedia · Pentatonic scale (modes)"),
        Scale(
            "blues-minor", "scale", "Блюзовая (минорная)", "Minor blues (hexatonic)",
            [0, 3, 5, 6, 7, 10], ["1", "b3", "4", "b5", "5", "b7"],
            "Минорная пентатоника плюс blue note b5/#4. Шесть звуков, не пять.",
            "Блюз, рок, джаз поверх I7–IV7–V7. b5 — проходящая, не точка опоры.",
            "Wikipedia · Blues scale; Open Music Theory",
            "Родственная мажорная блюзовая гамма — {note}.", 3),
        Scale(
            "blues-major", "scale", "Блюзовая мажорная", "Major blues",
            [0, 2, 3, 4, 7, 9], ["1", "2", "b3", "3", "5", "6"],
            "Мажорная пентатоника плюс b3 между 2 и 3.",
            "Мажорный блюз и кантри-рок: «синяя» терция гнётся к большой.",
            "Wikipedia · Blues scale (Greenblatt)",
            "Родственная минорная блюзовая гамма — {note}.", -3),
        Scale(
            "ionian", "mode", "Ионийский (мажор)", "Ionian (major)",
            [0, 2, 4, 5, 7, 9, 11], ["1", "2", "3", "4", "5", "6", "7"],
            "Натуральный мажор: 1 2 3 4 5 6 7. Устойчивая тоника с большим 3 и 7.",
            "Поп, классика, светлые темы. На гитаре — пять CAGED-форм и 3NPS.",
            "Wikipedia · Mode (music)",
            RelativeAeolian, 9),
        Scale(
            "dorian", "mode", "Дорийский", "Dorian",
            [0, 2, 3, 5, 7, 9, 10], ["1", "2", "b3", "4", "5", "6", "b7"],
            "Минор со светлой 6: 1 2 b3 4 5 6 b7.",
            "Santana, фанк, модальный рок. Работает, когда в риффе есть натуральная 6.",
            "Wikipedia · Mode (music)",
            DorianHint, null),
        Scale(
            "phrygian", "mode", "Фригийский", "Phrygian",
            [0, 1, 3, 5, 7, 8, 10], ["1", "b2", "b3", "4", "5", "b6", "b7"],
            "Минор с b2: 1 b2 b3 4 5 b6 b7. Испанский / тёмный.",
            "Метал, фламенко-окраски, риффы с полутоном к тонике.",
            "Wikipedia · Mode (music)"),
        Scale(
            "lydian", "mode", "Лидийский", "Lydian",
            [0, 2, 4, 6, 7, 9, 11], ["1", "2", "3", "#4", "5", "6", "7"],
            "Мажор с #4: 1 2 3 #4 5 6 7. Парящий, «киношный».",
            "Саундтреки, прог, светлый цвет без доминантового тяготения 4→3.",
            "Wikipedia · Mode (music)"),
        Scale(
            "mixolydian", "mode", "Миксолидийский", "Mixolydian",
            [0, 2, 4, 5, 7, 9, 10], ["1", "2", "3", "4", "5", "6", "b7"],
            "Мажор с b7: 1 2 3 4 5 6 b7. Главный «роковый мажор».",
            "I–bVII–IV, блюз-рок, AC/DC-тип риффов. Не путать с минорной пентатоникой.",
            "Wikipedia · Mode (music)",
            MixolydianHint, -7),
        Scale(
            "aeolian", "mode", "Эолийский (натуральный минор)", "Aeolian (natural minor)",
            [0, 2, 3, 5, 7, 8, 10], ["1", "2", "b3", "4", "5", "b6", "b7"],
            "Натуральный минор: 1 2 b3 4 5 b6 b7.",
            "Хард-рок и метал (i–bVI–bVII). Относительный минор мажора на VI ступени.",
            "Wikipedia · Mode (music)",
            RelativeIonian, 3),
        Scale(
            "locrian", "mode", "Локрийский", "Locrian",
            [0, 1, 3, 5, 6, 8, 10], ["1", "b2", "b3", "4", "b5", "b6", "b7"],
            "1 b2 b3 4 b5 b6 b7. Уменьшённая тоника — почти не используется как «дом».",
            "Редко как тональный центр; иногда поверх m7b5. Не стартовая гамма для рока.",
            "Wikipedia · Mode (music)"),
        Scale(
            "natural-minor", "scale", "Натуральный минор", "Natural minor",
            [0, 2, 3, 5, 7, 8, 10], ["1", "2", "b3", "4", "5", "b6", "b7"],
            "Те же ступени, что у эолийского лада: 1 2 b3 4 5 b6 b7. Отдельное имя для урока гамм.",
            "Минорные тональности без вводного тона. На грифе совпадает с Aeolian.",
            "Wikipedia · Minor scale; musictheory.net lesson 22",
            RelativeIonian, 3),
        Scale(
            "harmonic-minor", "scale", "Гармонический минор", "Harmonic minor",
            [0, 2, 3, 5, 7, 8, 11], ["1", "2", "b3", "4", "5", "b6", "7"],
            "Минор с вводным 7: 1 2 b3 4 5 b6 7. Увеличенная секунда b6–7.",
            "Метал, неоклассика, каденции V–i в миноре.",
            "Standard pitch-class formula (harmonic minor)"),
        Scale(
            "melodic-minor", "scale", "Мелодический минор (восх.)", "Melodic minor (ascending)",
            [0, 2, 3, 5, 7, 9, 11], ["1", "2", "b3", "4", "5", "6", "7"],
            "Минор с 6 и 7: 1 2 b3 4 5 6 7. Джазовая «мелодика».",
            "Джаз и фьюжн; в классике вниз часто играют натуральный минор.",
            "Standard pitch-class formula (jazz melodic minor)"),
        Scale(
            "whole-tone", "symmetric", "Целотонная", "Whole tone",
            [0, 2, 4, 6, 8, 10], ["1", "2", "3", "#4", "#5", "b7"],
            "Только целые тоны. Две транспозиции на весь гриф.",
            "Доминанты с #5/b5, импрессионизм, «плавающий» переход.",
            "Standard hexatonic whole-tone set"),
        Scale(
            "diminished-wh", "symmetric", "Уменьшённая WH", "Octatonic WH",
            [0, 2, 3, 5, 6, 8, 9, 11], ["1", "2", "b3", "4", "b5", "b6", "6", "7"],
            "Чередование тон–полутон. Восемь звуков.",
            "Джаз, металл, уменьшённые проходы к доминанте.",
            "Octatonic collection (WH)"),
        Scale(
            "diminished-hw", "symmetric", "Уменьшённая HW", "Octatonic HW",
            [0, 1, 3, 4, 6, 7, 9, 10], ["1", "b2", "b3", "3", "#4", "5", "6", "b7"],
            "Чередование полутон–тон. Не то же самое, что WH: это лад для доминанты 7b9.",
            "Джаз/фьюжн поверх 7b9. WH — на dim7, HW — на доминанте.",
            "Octatonic collection (HW); Open Music Theory"),
    ];

    private static ScaleSeed Scale(
        string id,
        string categoryId,
        string nameRu,
        string nameEn,
        int[] semitones,
        string[] degrees,
        string character,
        string guitarUse,
        string source,
        string? relativeHintTemplate = null,
        int? relativePcOffset = null)
    {
        if (semitones.Length != degrees.Length)
            throw new InvalidOperationException($"Scale '{id}' steps and degrees differ in length.");

        var steps = new StepSeed[semitones.Length];
        for (var i = 0; i < semitones.Length; i++)
            steps[i] = new StepSeed(semitones[i], degrees[i]);

        return new ScaleSeed(
            id,
            categoryId,
            nameRu,
            nameEn,
            character,
            guitarUse,
            source,
            relativeHintTemplate,
            relativePcOffset,
            steps);
    }
}
