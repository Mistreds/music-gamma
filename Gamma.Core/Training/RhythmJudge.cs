namespace Gamma.Core.Training;

public enum RhythmGrade { OnTime, Early, Late, Missed }

public readonly record struct RhythmResult(long Tick, RhythmGrade Grade, double? DeltaMs, int Extras);

/// <summary>All times in seconds relative to the first downbeat, after input delay compensation.</summary>
public sealed class RhythmJudge(RhythmPlan plan)
{
    private readonly Queue<double> strikes = new();
    private long next;
    private double? previousClickOffset;
    private int previousClick = int.MinValue;
    public bool CountInAudible { get; private set; }
    public int OnTime { get; private set; }
    public int Early { get; private set; }
    public int Late { get; private set; }
    public int Missed { get; private set; }
    public int Extra { get; private set; }
    public int Total => OnTime + Early + Late + Missed;
    public double Accuracy => Total == 0 ? 0 : 100d * OnTime / (Total + Extra);

    public void Add(double seconds)
    {
        // A loopback or an open mic can hear the click. Detect repeated, precisely
        // aligned attacks during the count-in instead of awarding them points.
        if (seconds < -Math.Min(.18, plan.TickSeconds * plan.PreviousLength(0) / 2))
        {
            double beat = 4 * plan.TickSeconds;
            int index = (int)Math.Round(seconds / beat);
            double offset = seconds - index * beat;
            if (index >= -plan.Beats && index < 0 && Math.Abs(offset) < .12)
            {
                if (previousClick != index && previousClickOffset is double previous && Math.Abs(previous - offset) < .016)
                    CountInAudible = true;
                previousClickOffset = offset;
                previousClick = index;
            }
            return;
        }
        strikes.Enqueue(seconds);
    }

    // Halfway boundaries prevent one strike from filling two targets, even across a bar line.
    public bool TryEvaluate(double through, out RhythmResult result)
    {
        result = default;
        double target = next * plan.TickSeconds;
        int length = plan.At(next).Length;
        double right = length * plan.TickSeconds / 2;
        if (through < target + Math.Min(right, .18)) return false;
        double left = plan.PreviousLength(next) * plan.TickSeconds / 2;
        double tolerance = Math.Min(.08, Math.Min(left, right) * .5);
        double? best = null;
        int count = 0;
        while (strikes.TryPeek(out double t) && t < target + Math.Min(right, .18))
        {
            strikes.Dequeue();
            count++;
            double delta = t - target;
            if (delta < -Math.Min(.18, left)) continue;
            if (best == null || Math.Abs(delta) < Math.Abs(best.Value)) best = delta;
        }

        int extras = count - (best.HasValue ? 1 : 0);
        Extra += extras;
        RhythmGrade grade;
        if (!best.HasValue) { grade = RhythmGrade.Missed; Missed++; }
        else if (Math.Abs(best.Value) <= tolerance + 1e-8) { grade = RhythmGrade.OnTime; OnTime++; }
        else if (best < 0) { grade = RhythmGrade.Early; Early++; }
        else { grade = RhythmGrade.Late; Late++; }
        result = new(next, grade, best * 1000, extras);
        next += length;
        return true;
    }
}
