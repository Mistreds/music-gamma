using Gamma.Core.Theory;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed record LessonDegree(string Name, int Number, bool InChord);

public sealed class ChordTheoryViewModel(Func<IReadOnlyList<int>, int, Action<int>?, Task> play, Action stop) : ViewModelBase
{
    private static readonly Dictionary<string, string[]> Examples = new()
    {
        ["chord-triad"] = ["C"],
        ["chord-third"] = ["C", "Cm", "C5", "E", "Em", "E5"],
        ["chord-seventh"] = ["Cmaj7", "C7", "Cm7", "CmMaj7", "C"],
        ["chord-symbols"] = ["C", "Csus2", "Csus4", "Cadd9", "C6", "C6/9"],
        ["chord-alterations"] = ["C", "Caug", "Cm", "Cdim", "Cm7b5", "Cdim7"],
        ["chord-extensions"] = ["C9", "Cadd9", "Cmaj9", "C11", "C13", "C7#9"],
        ["chord-bass"] = ["C", "C/E", "C/G", "F"],
        ["chord-key"] = ["G7", "C", "Dm", "Em", "F", "G", "Am", "Bdim"],
    };

    private static readonly Dictionary<string, GuitarChord> BySymbol = ChordCatalog.All.ToDictionary(c => c.Symbol);
    private LessonEntity[] lessons = [];
    private GuitarChord? exercise;
    private int index = -1;
    public IReadOnlyList<SelectableItem> Topics { get; private set; } = [];
    public IReadOnlyList<SelectableItem> Variants { get; private set; } = [];
    public IReadOnlyList<SelectableItem> Notes { get; private set; } = [];
    public IReadOnlyList<LessonDegree> Scale { get; } = "CDEFGAB".Select((letter, i) =>
        new LessonDegree(letter.ToString(), i + 1, BySymbol["C"].Formula.Any(t => t.Name == letter.ToString()))).ToArray();
    public bool ShowScale => index >= 0 && index < lessons.Length && lessons[index].Id == "chord-triad";
    public bool HasExercise => exercise != null;
    public bool IsExercise => index < 0;
    public string ExerciseLabel => $"Разбор {exercise?.Symbol}";
    public bool HasNext => index + 1 < lessons.Length;
    public string NextLabel => IsExercise ? "К первому уроку" : "Следующий урок  →";
    public string Title => IsExercise ? $"Разбор {Chord.Symbol}" : lessons[index].Title;
    public string Body => IsExercise ? Describe(Chord) : lessons[index].Body;
    public string Introduction => Body.ReplaceLineEndings("\n").Split("\n\n", 2)[0];
    public string Details => Body.ReplaceLineEndings("\n").Split("\n\n", 2).ElementAtOrDefault(1) ?? "";
    public GuitarChord Chord { get; private set; } = BySymbol["C"];
    public ChordTone Focus { get; private set; } = BySymbol["C"].Formula[1];
    public string ChordTitle => $"{Chord.Symbol}   ·   {Chord.Name}";
    public string FocusText => $"{Focus.Name} — {Interval(Focus.Degree)}. " +
        (Focus.Semitones == 0 ? "От этой ноты считаем ступени." :
            $"От {Chord.Root.Id} вверх на {Focus.Semitones} {SemitoneWord(Focus.Semitones)}.");
    public string Voicing
    {
        get
        {
            var omitted = Chord.Formula.Except(Chord.Tones).Select(t => $"{t.Name} ({t.Degree})").ToArray();
            string notes = string.Join("  ", Chord.Played.Select(s => s.Note));
            return $"На струнах   {notes}" +
                   (omitted.Length > 0 ? $"\nВ этой форме пропускаем {string.Join(" и ", omitted)}." : "");
        }
    }

    // Keep the register fixed for comparisons, including tones omitted from a particular grip.
    private int Midi(ChordTone tone) => 48 + Chord.Root.PitchClass.Value + tone.Semitones;

    public Task PlayFormulaAsync() => play(Chord.Formula.Select(Midi).ToArray(), 390, i => SelectTone(Notes[i]));
    public Task PlayGripAsync() => play(Chord.Played.Select(s => s.Midi).ToArray(), 20, null);

    public void Load(IReadOnlyList<LessonEntity> rows)
    {
        lessons = rows.Where(l => Examples.ContainsKey(l.Id)).ToArray();
        Topics = lessons.Select((lesson, i) => new SelectableItem(lesson.Id, lesson.Title, $"{i + 1:00}",
            _ => ShowLesson(i))).ToArray();
        this.RaisePropertyChanged(nameof(Topics));
    }

    public void Open(GuitarChord? current, bool explain)
    {
        exercise = current;
        this.RaisePropertyChanged(nameof(HasExercise));
        this.RaisePropertyChanged(nameof(ExerciseLabel));
        if ((explain && current != null) || lessons.Length == 0) ShowExercise();
        else ShowLesson(0);
    }

    public void ShowExercise()
    {
        var current = exercise ?? BySymbol["C"];
        var compare = new List<string> { current.Symbol };
        foreach (var suffix in new[] { "", "m", "maj7", "7", "m7" })
        {
            string symbol = current.Root.Id + suffix;
            if (symbol != current.Symbol && BySymbol.ContainsKey(symbol)) compare.Add(symbol);
        }
        SetPage(-1, compare);
    }

    public void Next()
    {
        if (HasNext) ShowLesson(index + 1);
    }

    private void ShowLesson(int i) => SetPage(i, Examples[lessons[i].Id]);

    private void SetPage(int page, IReadOnlyList<string> examples)
    {
        index = page;
        for (int i = 0; i < Topics.Count; i++) Topics[i].IsSelected = i == page;
        Variants = examples.Select(symbol => new SelectableItem(symbol, symbol, null, Choose)).ToArray();
        Choose(Variants[0]);
        this.RaisePropertyChanged(nameof(Variants));
        this.RaisePropertyChanged(nameof(ShowScale));
        this.RaisePropertyChanged(nameof(IsExercise));
        this.RaisePropertyChanged(nameof(HasNext));
        this.RaisePropertyChanged(nameof(NextLabel));
    }

    private void Choose(SelectableItem variant)
    {
        stop();
        foreach (var item in Variants) item.IsSelected = item == variant;
        Chord = BySymbol[variant.Id];
        Notes = Chord.Formula.Select(t => new SelectableItem(t.Degree, t.Name, t.Degree, item =>
        {
            SelectTone(item);
            _ = play([Midi(t)], 0, null);
        })).ToArray();
        var primary = Chord.Group == ChordGroup.Inversion ? Chord.Played[0].Note :
            Chord.Formula.Count == 3 && Chord.Formula[1].Degree is "3" or "b3" &&
            Chord.Formula[2].Degree == "5" ? Chord.Formula[1].Name : Chord.Formula[^1].Name;
        SelectTone(Notes.First(n => n.Label == primary));
        this.RaisePropertyChanged(nameof(Notes));
        this.RaisePropertyChanged(nameof(Chord));
        this.RaisePropertyChanged(nameof(ChordTitle));
        this.RaisePropertyChanged(nameof(Voicing));
        this.RaisePropertyChanged(nameof(Body));
        this.RaisePropertyChanged(nameof(Introduction));
        this.RaisePropertyChanged(nameof(Details));
        this.RaisePropertyChanged(nameof(Title));
    }

    private void SelectTone(SelectableItem item)
    {
        foreach (var note in Notes) note.IsSelected = note == item;
        Focus = Chord.Formula.Single(t => t.Degree == item.Id);
        this.RaisePropertyChanged(nameof(Focus));
        this.RaisePropertyChanged(nameof(FocusText));
    }

    private static string Describe(GuitarChord chord)
    {
        string Find(string degree) => chord.Formula.FirstOrDefault(t => t.Degree == degree)?.Name ?? "";
        string third = Find("3"), minor = Find("b3");
        var parts = new List<string> { $"{chord.Root.Id} — основной тон." };
        if (chord.Group == ChordGroup.Power) parts.Add("Играем основной тон и квинту. Без терции нет деления на мажор и минор.");
        else if (third != "") parts.Add($"{third} — большая терция, как в мажоре.");
        else if (minor != "") parts.Add($"{minor} — малая терция, как в миноре.");
        else parts.Add($"Вместо терции здесь {chord.Formula[1].Name} ({chord.Formula[1].Degree}).");
        foreach (var t in chord.Formula.Where(t => t.Degree is not ("1" or "3" or "b3" or "2" or "4" or "5")))
            parts.Add($"{t.Name} — {Interval(t.Degree)} ({t.Degree}).");
        if (chord.Group == ChordGroup.Inversion) parts.Add($"После косой черты указан бас. Начни с ноты {chord.Played[0].Note}.");
        return string.Join(" ", parts);
    }

    private static string SemitoneWord(int n) => n is 1 or 21 ? "полутон" : n is 2 or 3 or 4 ? "полутона" : "полутонов";

    private static string Interval(string degree) => degree switch
    {
        "1" => "основной тон", "2" => "большая секунда", "b3" => "малая терция", "3" => "большая терция",
        "4" => "чистая кварта", "b5" => "уменьшённая квинта", "5" => "чистая квинта", "#5" => "увеличенная квинта",
        "6" => "большая секста", "bb7" => "уменьшённая септима", "b7" => "малая септима", "7" => "большая септима",
        "b9" => "малая нона", "9" => "большая нона", "#9" => "увеличенная нона", "11" => "чистая ундецима",
        "#11" => "увеличенная ундецима", "b13" => "малая терцдецима", "13" => "большая терцдецима",
        _ => throw new ArgumentOutOfRangeException(nameof(degree))
    };
}
