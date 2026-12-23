using Gamma.Core.Audio;

namespace Gamma.Core.Training;

public enum PracticeMode { Independent, Study, Timed }

public sealed record StepResult(int Index, int Target, int? Played, double? DeltaMs, bool OnBeat,
    bool Unrated = false, int Corrections = 0, int Extras = 0)
{
    public bool Pitch => !Unrated && Target == Played && Corrections == 0;
    public bool Missed => !Unrated && Played == null;
    public string Mark => Unrated ? "?" : Missed ? "–" : !Pitch ? "×" :
        !OnBeat ? DeltaMs < 0 ? "‹" : "›" : Extras > 0 ? "+" : "✓";
}

public sealed record RoundResult(PracticeMode Mode, int Bpm, double Seconds, bool Complete, StepResult[] Steps)
{
    public int Rated => Steps.Count(s => !s.Unrated);
    public int Correct => Steps.Count(s => s.Pitch);
    public int InTime => Steps.Count(s => s.OnBeat && !s.Unrated);
    public int Extras => Steps.Sum(s => s.Extras);
    public bool Clean => Mode == PracticeMode.Timed && Complete && Rated > 0 && Rated == Steps.Length &&
        Correct == Rated && InTime == Rated && Extras == 0;
}

public sealed class AttemptEvaluator
{
    private readonly List<DetectedNote> attacks = [];
    private PlaybackPulse? previous;
    public int Corrections { get; private set; }

    public static double Tolerance(double bpm) => Math.Min(80, 7500 / bpm);

    public StepResult? Study(int index, int target, DetectedNote note)
    {
        if (note.Midi is null) return null;
        if (note.Midi != target)
        {
            Corrections++;
            return null;
        }
        var result = new StepResult(index, target, note.Midi, null, true, Corrections: Corrections);
        Corrections = 0;
        return result;
    }

    public void Add(DetectedNote note, int delayMs)
    {
        if (attacks.Count >= 128) attacks.RemoveAt(0);
        attacks.Add(note with { TimeSeconds = note.TimeSeconds - delayMs / 1000d });
    }

    public StepResult Timed(PlaybackPulse pulse, int target, double? nextTime = null)
    {
        double half = 15 / pulse.Bpm;
        double start = previous is { } last && last.Session == pulse.Session && last.Ordinal + 1 == pulse.Ordinal
            ? (last.TimeSeconds + pulse.TimeSeconds) / 2 : pulse.TimeSeconds - half;
        previous = pulse;
        double end = nextTime.HasValue ? (pulse.TimeSeconds + nextTime.Value) / 2 : pulse.TimeSeconds + half;
        var candidates = attacks.Where(a => a.TimeSeconds >= start - .000001 && a.TimeSeconds < end)
            .OrderBy(a => a.Midi == null).ThenBy(a => Math.Abs(a.TimeSeconds - pulse.TimeSeconds)).ToArray();
        attacks.RemoveAll(a => a.TimeSeconds < end);
        if (candidates.Length == 0) return new(pulse.Index, target, null, null, false);
        var hit = candidates[0];
        double delta = (hit.TimeSeconds - pulse.TimeSeconds) * 1000;
        bool onBeat = Math.Abs(delta) <= Tolerance(pulse.Bpm) + 1e-6;
        return new(pulse.Index, target, hit.Midi, Math.Round(delta, 2), onBeat, hit.Midi == null,
            Extras: candidates.Skip(1).Count(a => a.Midi != null));
    }
}
