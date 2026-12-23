namespace Gamma.Core.Training;

public enum RhythmPattern
{
    Quarters, Eighths, Sixteenths, Gallop, ReverseGallop, Strum, Changes,
    QuarterTriplets, EighthTriplets, SixteenthTriplets, Shuffle, EighthsAndTriplets
}
public enum PickStyle { Pattern, Down, Alternate }
public enum RhythmSound { LowE, Muted, Em, Riff }
public enum RhythmMode { Checked, Example, Metronome }

public readonly record struct RhythmHit(int Length, bool Up, int Fret);

/// <summary>One repeating score. Straight patterns use four ticks per beat, triplet patterns use six.</summary>
public sealed class RhythmPlan
{
    private static readonly RhythmPattern[] Sequence =
        [RhythmPattern.Quarters, RhythmPattern.Eighths, RhythmPattern.Gallop, RhythmPattern.ReverseGallop];
    private static readonly int[] Riff = [0, 3, 5, 3];
    private readonly RhythmHit[] cycle;

    public int Beats { get; }
    public int TicksPerBeat { get; }
    public int BarTicks => Beats * TicksPerBeat;
    public const int RoundBars = 4;
    public long EndTick { get; }
    public int Bpm { get; }
    public double BeatSeconds => 60d / Bpm;
    public double TickSeconds => BeatSeconds / TicksPerBeat;
    public RhythmPattern Pattern { get; }
    public RhythmSound Sound { get; }

    public RhythmPlan(int beats, int bpm, RhythmPattern pattern, PickStyle style, RhythmSound sound, bool singleRound = false)
    {
        if (beats is < 2 or > 4 || (pattern == RhythmPattern.Strum && beats != 4))
            throw new ArgumentOutOfRangeException(nameof(beats));
        if (bpm is < 48 or > 160) throw new ArgumentOutOfRangeException(nameof(bpm));
        Beats = beats;
        Bpm = bpm;
        Pattern = pattern;
        Sound = sound;
        TicksPerBeat = pattern is RhythmPattern.QuarterTriplets or RhythmPattern.EighthTriplets or
            RhythmPattern.SixteenthTriplets or RhythmPattern.Shuffle or RhythmPattern.EighthsAndTriplets ? 6 : 4;
        EndTick = singleRound ? RoundBars * BarTicks : long.MaxValue;
        int bars = pattern switch
        {
            RhythmPattern.Changes => Sequence.Length,
            RhythmPattern.EighthsAndTriplets => 2,
            // In 3/4 the second group of quarter-note triplets crosses the bar line.
            RhythmPattern.QuarterTriplets when beats == 3 => 2,
            _ => 1
        };
        // Two copies keep alternate picking continuous across odd-length measures.
        cycle = new RhythmHit[2 * BarTicks * bars];
        int ordinal = 0;
        for (int tick = 0; tick < cycle.Length;)
        {
            var current = PatternAt(tick);
            int sub = tick % TicksPerBeat;
            int length = current switch
            {
                RhythmPattern.Quarters => TicksPerBeat,
                RhythmPattern.Eighths => TicksPerBeat / 2,
                RhythmPattern.Sixteenths => 1,
                RhythmPattern.Gallop => sub == 0 ? 2 : 1,
                RhythmPattern.ReverseGallop => sub == 2 ? 2 : 1,
                RhythmPattern.Strum => tick % BarTicks is 0 or 6 ? 4 : 2,
                RhythmPattern.QuarterTriplets => 4,
                RhythmPattern.EighthTriplets => 2,
                RhythmPattern.SixteenthTriplets => 1,
                RhythmPattern.Shuffle => sub == 0 ? 4 : 2,
                _ => throw new ArgumentOutOfRangeException(nameof(pattern))
            };
            bool up = style switch
            {
                PickStyle.Down => false,
                PickStyle.Alternate => ordinal % 2 == 1,
                _ when current is RhythmPattern.QuarterTriplets or RhythmPattern.EighthTriplets or
                    RhythmPattern.SixteenthTriplets => ordinal % 2 == 1,
                _ when current == RhythmPattern.Shuffle => sub == 4,
                _ when current is RhythmPattern.Strum or RhythmPattern.Eighths => sub == TicksPerBeat / 2,
                _ => sub % 2 == 1
            };
            int fret = sound == RhythmSound.Riff ? Riff[tick % BarTicks / TicksPerBeat] : 0;
            cycle[tick] = new(length, up, fret);
            ordinal++;
            tick += length;
        }
    }

    public RhythmPattern PatternAt(long tick)
    {
        long bar = Math.Max(0, tick) / BarTicks;
        return Pattern switch
        {
            RhythmPattern.Changes => Sequence[bar % Sequence.Length],
            RhythmPattern.EighthsAndTriplets => bar % 2 == 0 ? RhythmPattern.Eighths : RhythmPattern.EighthTriplets,
            _ => Pattern
        };
    }

    public int TripletGroupTicks(long tick) => PatternAt(tick) switch
    {
        RhythmPattern.QuarterTriplets => TicksPerBeat * 2,
        RhythmPattern.EighthTriplets or RhythmPattern.Shuffle => TicksPerBeat,
        RhythmPattern.SixteenthTriplets => TicksPerBeat / 2,
        _ => 0
    };

    public RhythmHit At(long tick) => cycle[(tick % cycle.Length + cycle.Length) % cycle.Length];

    public int PreviousLength(long tick)
    {
        for (int i = 1; i <= TicksPerBeat; i++)
            if (At(tick - i).Length > 0) return i;
        throw new InvalidOperationException();
    }
}

public readonly record struct RhythmClock(double Elapsed, double Timestamp);
