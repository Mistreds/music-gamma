namespace Gamma.Audio.Scheduling;

public readonly record struct ScheduledHit(int Index, double TimeSeconds, int Midi, bool Click, bool Accent,
    long Ordinal, int Lap, double Bpm);

/// <summary>
/// Eighth-note clock from the React player: step = 60/bpm/2, 0.18s lookahead, click on even steps, accent every 8.
/// </summary>
public sealed class TabScheduler
{
    public const double LookaheadSeconds = 0.18;
    public const double LeadInSeconds = 0.06;

    private double nextTime;
    private long ordinal;
    private int lap;
    public bool JoinEnds { get; set; }
    public double? NextLapBpm { get; set; }

    public double NextTime => nextTime;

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
        {
            Index = -1;
            ordinal = lap = 0;
            NextLapBpm = null;
        }
        nextTime = now + LeadInSeconds;
    }

    public void Pause() => PauseAt(Index, ordinal - 1, lap);

    public void PauseAt(int audibleIndex, long? audibleOrdinal = null, int audibleLap = 0)
    {
        IsPlaying = false;
        Completed = false;
        Index = audibleIndex;
        ordinal = (audibleOrdinal ?? audibleIndex) + 1;
        lap = audibleLap;
        NextLapBpm = null;
    }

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
        int length = Loop && JoinEnds && notes.Length > 1 && notes[0] == notes[^1] ? notes.Length - 1 : notes.Length;
        var guard = 0;
        while (nextTime < horizon && guard++ < 64)
        {
            var index = Index + 1;
            if (index >= length)
            {
                if (!Loop)
                {
                    IsPlaying = false;
                    Index = -1;
                    Completed = true;
                    return;
                }

                index = 0;
                lap++;
                if (NextLapBpm is double tempo)
                {
                    Bpm = tempo;
                    NextLapBpm = null;
                }
            }

            Index = index;
            var click = Metronome && ordinal % 2 == 0;
            into.Add(new ScheduledHit(index, nextTime, notes[index], click, ordinal % 8 == 0, ordinal, lap, Bpm));
            ordinal++;
            nextTime += StepSeconds;
        }
    }
}
