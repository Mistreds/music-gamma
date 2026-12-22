using Gamma.Core.Training;

namespace Gamma.Core.Audio;

public interface IRhythmPlayback
{
    RhythmClock RhythmClock { get; }
    void BeginRhythm(RhythmPlan plan, bool example, bool metronome, double? resumeSeconds);
}
