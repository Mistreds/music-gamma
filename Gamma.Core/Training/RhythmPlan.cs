namespace Gamma.Core.Training;

public enum RhythmPattern { Quarters, Eighths, Sixteenths, Gallop, ReverseGallop, Strum, Changes }
public enum PickStyle { Pattern, Down, Alternate }
public enum RhythmSound { LowE, Muted, Em, Riff }

public readonly record struct RhythmHit(int Length, bool Up, int Fret);

/// <summary>One repeating score. A tick is a sixteenth, including subdivisions without an attack.</summary>
public sealed class RhythmPlan
{
    private static readonly RhythmPattern[] Sequence =
        [RhythmPattern.Quarters, RhythmPattern.Eighths, RhythmPattern.Gallop, RhythmPattern.ReverseGallop];
    private static readonly int[] Riff = [0, 3, 5, 3];
    private readonly RhythmHit[] cycle;

    public int Beats { get; }
    public int BarTicks => Beats * 4;
    public int Bpm { get; }
    public double TickSeconds => 15d / Bpm;
    public RhythmPattern Pattern { get; }
    public RhythmSound Sound { get; }

    public RhythmPlan(int beats, int bpm, RhythmPattern pattern, PickStyle style, RhythmSound sound)
    {
        if (beats is < 2 or > 4 || (pattern == RhythmPattern.Strum && beats != 4))
            throw new ArgumentOutOfRangeException(nameof(beats));
        if (bpm is < 48 or > 160) throw new ArgumentOutOfRangeException(nameof(bpm));
        Beats = beats;
        Bpm = bpm;
        Pattern = pattern;
        Sound = sound;
        // Two copies keep alternate picking continuous across odd-length measures.
        cycle = new RhythmHit[2 * BarTicks * (pattern == RhythmPattern.Changes ? Sequence.Length : 1)];
        int ordinal = 0;
        for (int tick = 0; tick < cycle.Length;)
        {
            var current = PatternAt(tick);
            int sub = tick % 4;
            int length = current switch
            {
                RhythmPattern.Quarters => 4,
                RhythmPattern.Eighths => 2,
                RhythmPattern.Sixteenths => 1,
                RhythmPattern.Gallop => sub == 0 ? 2 : 1,
                RhythmPattern.ReverseGallop => sub == 2 ? 2 : 1,
                RhythmPattern.Strum => tick % BarTicks is 0 or 6 ? 4 : 2,
                _ => throw new ArgumentOutOfRangeException(nameof(pattern))
            };
            bool up = style switch
            {
                PickStyle.Down => false,
                PickStyle.Alternate => ordinal % 2 == 1,
                _ => current is RhythmPattern.Strum or RhythmPattern.Eighths ? sub == 2 : sub % 2 == 1
            };
            int fret = sound == RhythmSound.Riff ? Riff[tick % BarTicks / 4] : 0;
            cycle[tick] = new(length, up, fret);
            ordinal++;
            tick += length;
        }
    }

    public RhythmPattern PatternAt(long tick) => Pattern == RhythmPattern.Changes
        ? Sequence[Math.Max(0, tick) / BarTicks % Sequence.Length] : Pattern;

    public RhythmHit At(long tick) => cycle[(tick % cycle.Length + cycle.Length) % cycle.Length];

    public int PreviousLength(long tick)
    {
        for (int i = 1; i <= 4; i++)
            if (At(tick - i).Length > 0) return i;
        throw new InvalidOperationException();
    }
}

public readonly record struct RhythmClock(double Elapsed, double Timestamp);
