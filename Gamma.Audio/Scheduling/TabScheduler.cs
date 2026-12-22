namespace Gamma.Audio.Scheduling;

public readonly record struct ScheduledHit(int Index, double TimeSeconds, int Midi, bool Click, bool Accent);

/// <summary>
/// Eighth-note clock from the React player: step = 60/bpm/2, 0.18s lookahead, click on even steps, accent every 8.
/// </summary>
public sealed class TabScheduler
{
    public const double LookaheadSeconds = 0.18;
    public const double LeadInSeconds = 0.06;

    private double nextTime;

    public double Bpm { get; set; } = 80;

    public bool Loop { get; set; } = true;

    public bool Metronome { get; set; }

    public bool IsPlaying { get; private set; }

    public bool Completed { get; private set; }

    public int Index { get; private set; } = -1;

    public double StepSeconds
    {
        get
        {
            var tempo = Bpm;
            if (tempo < 1)
                tempo = 1;
            return 60d / tempo / 2d;
        }
    }

    public void Begin(double now, bool resume)
    {
        Completed = false;
        IsPlaying = true;
        if (!resume)
            Index = -1;
        nextTime = now + LeadInSeconds;
    }

    public void Pause() => IsPlaying = false;

    public void Stop()
    {
        IsPlaying = false;
        Completed = false;
        Index = -1;
    }

    public void Collect(double now, ReadOnlySpan<int> notes, List<ScheduledHit> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (!IsPlaying || notes.Length == 0)
            return;

        var horizon = now + LookaheadSeconds;
        var step = StepSeconds;
        var guard = 0;
        while (nextTime < horizon && guard++ < 64)
        {
            var index = Index + 1;
            if (index >= notes.Length)
            {
                if (!Loop)
                {
                    IsPlaying = false;
                    Index = -1;
                    Completed = true;
                    return;
                }

                index = 0;
            }

            Index = index;
            var click = Metronome && index % 2 == 0;
            into.Add(new ScheduledHit(index, nextTime, notes[index], click, index % 8 == 0));
            nextTime += step;
        }
    }
}
