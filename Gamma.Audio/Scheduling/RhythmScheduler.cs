using Gamma.Core.Training;

namespace Gamma.Audio.Scheduling;

public readonly record struct RhythmEvent(long Tick, double Time, bool Click, bool Accent, RhythmHit Hit);

public sealed class RhythmScheduler
{
    private readonly RhythmPlan plan;
    private readonly bool example, metronome;
    private long next;
    public double Origin { get; }

    public RhythmScheduler(RhythmPlan plan, bool example, bool metronome, double now, double? resumeSeconds)
    {
        this.plan = plan;
        this.example = example;
        this.metronome = metronome;
        double position = resumeSeconds ?? -plan.BarTicks * plan.TickSeconds;
        Origin = now + TabScheduler.LeadInSeconds - position;
        next = (long)Math.Floor(position / plan.TickSeconds + 1e-9) + 1;
        if (!resumeSeconds.HasValue) next = -plan.BarTicks;
    }

    public void Collect(double now, List<RhythmEvent> into)
    {
        while (next < plan.EndTick && Origin + next * plan.TickSeconds < now + TabScheduler.LookaheadSeconds)
        {
            long tick = next++;
            bool click = tick % plan.TicksPerBeat == 0 && (metronome || tick < 0);
            var hit = tick < 0 || !example ? default : plan.At(tick);
            if (click || hit.Length > 0)
                into.Add(new(tick, Origin + tick * plan.TickSeconds, click, tick % plan.BarTicks == 0, hit));
        }
    }
}
