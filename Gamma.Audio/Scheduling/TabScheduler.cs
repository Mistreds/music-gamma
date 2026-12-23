using Gamma.Core.Audio;

namespace Gamma.Audio.Scheduling;

public readonly record struct ScheduledHit(int Index, double TimeSeconds, int Midi, bool Click, bool Accent,
    long Ordinal, int Lap, double Bpm, int RestStep = 0)
{
    public bool IsRest => RestStep > 0;
}

/// <summary>
/// One eighth per step. With the metronome on, every pass starts on beat one of a 4/4 bar.
/// </summary>
public sealed class TabScheduler
{
    public const double LookaheadSeconds = 0.18;
    public const double LeadInSeconds = 0.06;
    private const int StepsPerBeat = 2;
    private const int StepsPerBar = 4 * StepsPerBeat;

    private double nextTime;
    private long ordinal;
    private int lap;
    // Keep Index on the last note while counting silent eighths between passes.
    private int restStep;
    public int PauseBars { get; set; }
    public bool MetronomeEighths { get; set; }
    public double? NextLapBpm { get; set; }
    public TempoRamp? Ramp { get; set; }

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
            return 60d / tempo / StepsPerBeat;
        }
    }

    public void Begin(double now, bool resume)
    {
        Completed = false;
        IsPlaying = true;
        if (!resume)
        {
            Index = -1;
            ordinal = lap = restStep = 0;
            NextLapBpm = null;
        }
        nextTime = now + LeadInSeconds;
    }

    public void Pause() => PauseAt(Index, ordinal - 1, lap, restStep);

    public void PauseAt(int audibleIndex, long? audibleOrdinal = null, int audibleLap = 0, int audibleRestStep = 0)
    {
        IsPlaying = false;
        Completed = false;
        Index = audibleIndex;
        ordinal = (audibleOrdinal ?? audibleIndex) + 1;
        lap = audibleLap;
        restStep = audibleRestStep;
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

                if (restStep < PauseBars * StepsPerBar)
                {
                    restStep++;
                    index = Index;
                }
                else
                {
                    restStep = 0;
                    index = 0;
                    lap++;
                    if (NextLapBpm is double tempo)
                    {
                        Bpm = tempo;
                        NextLapBpm = null;
                    }
                }
            }

            Index = index;
            // Derive the bar from the audible position so resuming after lookahead
            // cannot apply an increase twice. Count-in and silent breaks do not count.
            if (Ramp != null)
            {
                var barsPerLap = (notes.Length + StepsPerBar - 1) / StepsPerBar;
                Bpm = Ramp.BpmAt((long)lap * barsPerLap + index / StepsPerBar);
            }
            // Each pass and each explicit break start on beat one, even after a partial bar.
            var stepInBar = (restStep == 0 ? index : restStep - 1) % StepsPerBar;
            var click = Metronome && (MetronomeEighths || stepInBar % StepsPerBeat == 0);
            into.Add(new ScheduledHit(index, nextTime, notes[index], click, stepInBar == 0, ordinal, lap, Bpm, restStep));
            ordinal++;
            nextTime += StepSeconds;
        }
    }
}
