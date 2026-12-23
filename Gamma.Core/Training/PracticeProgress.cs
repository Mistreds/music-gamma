namespace Gamma.Core.Training;

public sealed record ExerciseKey(string Scale, string Root, string Position, string Direction,
    int Range, int Start, int Length, string Version, bool Fragment, DrillSelection? Drill = null);

public sealed record PracticeEntry(DateTimeOffset Date, ExerciseKey Exercise, string Title,
    RoundResult Result, double ToleranceMs, ProgramStepId? ProgramStep = null);

public sealed record WeakStep(int Index, int Errors, int Visits)
{
    public double Rate => (double)Errors / Visits;
}

public sealed record PracticeProgress(int Rounds, double Seconds, int Correct, int InTime,
    int Rated, int Unrated, int BestBpm, WeakStep[] Weak)
{
    public static PracticeProgress Calculate(IEnumerable<RoundResult> rounds)
    {
        var list = rounds.ToArray();
        var steps = list.SelectMany(r => r.Steps).Where(s => !s.Unrated);
        var weak = steps.GroupBy(s => s.Index)
            .Select(g => new WeakStep(g.Key, g.Count(s => !s.Pitch || !s.OnBeat || s.Extras > 0), g.Count()))
            .Where(s => s.Errors > 0).OrderByDescending(s => s.Rate)
            .ThenByDescending(s => s.Visits).ThenBy(s => s.Index).ToArray();
        return new(list.Count(r => r.Complete), list.Sum(r => r.Seconds),
            list.Sum(r => r.Correct), list.Sum(r => r.InTime), list.Sum(r => r.Rated),
            list.Sum(r => r.Steps.Length - r.Rated), list.Where(r => r.Clean).Select(r => r.Bpm).DefaultIfEmpty().Max(), weak);
    }
}

public sealed class TempoPolicy
{
    private int streak, lastTempo;
    public void Reset() => streak = lastTempo = 0;

    public int? Next(RoundResult result, int goal)
    {
        if (result.Bpm != lastTempo) streak = 0;
        lastTempo = result.Bpm;
        if (!result.Clean || goal <= result.Bpm)
        {
            streak = 0;
            return null;
        }
        if (++streak < 3) return null;
        streak = 0;
        return Math.Min(Math.Min(160, goal), result.Bpm + 5);
    }
}
