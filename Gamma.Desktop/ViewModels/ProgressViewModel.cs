using Gamma.Core.Training;
using ReactiveUI;

namespace Gamma.Desktop.ViewModels;

public sealed class HistoryRow(PracticeEntry entry, Func<PracticeEntry, Task> open)
{
    public PracticeEntry Entry => entry;
    public string Caption => $"{entry.Date.LocalDateTime:dd.MM.yy HH:mm}  ·  {entry.Title}" +
        (entry.Result.Mode == PracticeMode.Study ? "" : $"  ·  {entry.Result.Bpm} BPM");
    public string Detail
    {
        get
        {
            var r = entry.Result;
            var count = $"без оценки {r.Steps.Length - r.Rated}";
            var text = r.Mode switch
            {
                PracticeMode.Independent => "Самостоятельно",
                PracticeMode.Study => $"Разбор · с первого раза {r.Correct}/{r.Rated} · исправлений {r.Steps.Sum(s => s.Corrections)}",
                _ => $"Ноты {r.Correct}/{r.Rated} · ритм {r.InTime}/{r.Rated} · {count} · " +
                     $"пропуски {r.Steps.Count(s => s.Missed)} · лишние {r.Extras} · " +
                     $"рано {r.Steps.Count(s => !s.OnBeat && s.DeltaMs < 0)} · поздно {r.Steps.Count(s => !s.OnBeat && s.DeltaMs > 0)}"
            };
            var grade = PracticeRating.For(entry);
            return text + $" · {r.Seconds:0.#} с" + (r.Complete ? "" : " · неполный круг") +
                (grade.Xp > 0 ? $" · {MusicianProfileViewModel.RewardText(grade)}" : "");
        }
    }
    public ReactiveCommand<Unit, Unit> OpenCommand { get; } = ReactiveCommand.CreateFromTask(() => open(entry));
}

public sealed record ChartRow(string Date, double Pitch, double Rhythm, int Best)
{
    public string Notes => $"{Pitch:0}%";
    public string Timing => $"{Rhythm:0}%";
    public string Speed => Best == 0 ? "—" : $"{Best}";
}

public sealed class ProgressViewModel : ViewModelBase
{
    private bool visible;
    private string message = "";
    private readonly Func<PracticeEntry, Task> open;

    public ProgressViewModel(Func<PracticeEntry, Task> open, Action repeat)
    {
        this.open = open;
        CloseCommand = ReactiveCommand.Create(() => { Visible = false; });
        RepeatCommand = ReactiveCommand.Create(repeat);
    }

    public ReactiveCommand<Unit, Unit> RepeatCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseCommand { get; }
    public bool Visible { get => visible; set => this.RaiseAndSetIfChanged(ref visible, value); }
    public string Message { get => message; set => this.RaiseAndSetIfChanged(ref message, value); }
    public string Title { get; private set; } = "";
    public string Summary { get; private set; } = "";
    public string Recommendation { get; private set; } = "";
    public int? WeakIndex { get; private set; }
    public bool HasWeak => WeakIndex.HasValue;
    public bool HasChart => Chart.Count > 0;
    public bool Timed { get; private set; }
    public IReadOnlyList<HistoryRow> Rows { get; private set; } = [];
    public IReadOnlyList<ChartRow> Chart { get; private set; } = [];

    public void Show(IReadOnlyList<PracticeEntry> all, ExerciseKey key, PlayerBarViewModel player,
        IReadOnlyList<PlaybackNote> notes, string title)
    {
        var same = all.Where(e => e.Exercise == key && e.Result.Mode == player.Mode).ToArray();
        Timed = player.Timed;
        var speed = same.Where(e => !Timed || (e.Result.Bpm == player.Bpm &&
            Math.Abs(e.ToleranceMs - AttemptEvaluator.Tolerance(player.Bpm)) < .001)).ToArray();
        var stats = PracticeProgress.Calculate(speed.Select(e => e.Result));
        var best = PracticeProgress.Calculate(same.Select(e => e.Result)).BestBpm;
        Title = $"{title} · {player.Modes[player.ModeIndex]} · {player.Bpm:0} BPM";
        Summary = $"Время {TimeSpan.FromSeconds(stats.Seconds):hh\\:mm\\:ss} · полных кругов {stats.Rounds}";
        if (player.Checking)
            Summary += $" · ноты {stats.Correct}/{stats.Rated} · без оценки {stats.Unrated}";
        if (Timed)
            Summary += $" · ритм {stats.InTime}/{stats.Rated} · лучший чистый темп {(best > 0 ? best + " BPM" : "—")}";
        var weak = stats.Weak.FirstOrDefault(w => w.Index < notes.Count);
        WeakIndex = weak?.Index;
        Recommendation = weak is null ? "" :
            $"Шаг {key.Start + weak.Index + 1} · " +
            (weak.Index > 0 ? notes[weak.Index - 1].Pitch + " → " : "") +
            $"{notes[weak.Index].Pitch} · ошибок {weak.Errors} из {weak.Visits}. Повторите с соседними нотами на 10 BPM медленнее.";
        Chart = speed.Where(e => e.Result.Rated > 0).Take(12).Reverse().Select(e =>
        {
            var r = e.Result;
            var record = same.Where(s => s.Date <= e.Date && s.Result.Clean).Select(s => s.Result.Bpm).DefaultIfEmpty().Max();
            return new ChartRow(e.Date.LocalDateTime.ToString("dd.MM HH:mm"), 100d * r.Correct / r.Rated,
                100d * r.InTime / r.Rated, record);
        }).ToArray();
        Rows = all.Select(e => new HistoryRow(e, open)).ToArray();
        Message = all.Count == 0 ? "Сыграйте первый проход, чтобы увидеть его здесь." :
            same.Length == 0 ? "Для этого упражнения пока нет результатов." : "";
        foreach (var name in new[] { nameof(Title), nameof(Summary), nameof(Recommendation), nameof(Rows),
            nameof(Chart), nameof(Timed), nameof(HasChart), nameof(HasWeak) })
            this.RaisePropertyChanged(name);
        Visible = true;
    }
}
