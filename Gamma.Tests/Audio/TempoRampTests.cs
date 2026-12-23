using Gamma.Audio.Scheduling;
using Gamma.Core.Audio;
using Gamma.Core.Training;

namespace Gamma.Tests.Audio;

public sealed class TempoRampTests
{
    [Fact]
    public void ChangesOnDownbeatsAndClampsTheFinalIncrease()
    {
        var player = new TabScheduler { Bpm = 80, Ramp = new(80, 2, 7, 90), Metronome = true, Loop = false };
        player.Begin(3, false);
        List<ScheduledHit> hits = [];
        player.Collect(50, new int[42], hits);
        Assert.Equal(42, hits.Count);
        double time = 3 + TabScheduler.LeadInSeconds;
        foreach (var hit in hits)
        {
            double expected = hit.Index < 16 ? 80 : hit.Index < 32 ? 87 : 90;
            Assert.Equal(expected, hit.Bpm);
            Assert.Equal(time, hit.TimeSeconds, 8);
            Assert.Equal(hit.Index % 8 == 0, hit.Accent);
            Assert.Equal(hit.Index % 2 == 0, hit.Click);
            time += 30 / expected;
        }
        Assert.True(player.Completed);
        Assert.Equal(time, player.NextTime, 8);
        Assert.Equal(110, new TempoRamp(110, 1, 5, 90).BpmAt(10));
    }

    [Fact]
    public void RestsDoNotAccelerateAndLookaheadDoesNotAdvanceTheResumedTempo()
    {
        var player = new TabScheduler { Bpm = 60, Ramp = new(60, 1, 10, 100), PauseBars = 1 };
        player.Begin(0, false);
        List<ScheduledHit> hits = [];
        var notes = new int[11];
        player.Collect(30, notes, hits);
        Assert.All(hits.Skip(11).Take(8), h => Assert.True(h.IsRest && h.Bpm == 70));
        Assert.True(hits[19] is { Lap: 1, Index: 0, Bpm: 80, Accent: true });
        foreach (var point in new[] { 6, 7, 12, 18, 19, 26 })
        {
            var heard = hits[point];
            player.PauseAt(heard.Index, heard.Ordinal, heard.Lap, heard.RestStep);
            player.Begin(40, true);
            List<ScheduledHit> resumed = [];
            player.Collect(40, notes, resumed);
            Assert.Equal(hits[point + 1] with { TimeSeconds = 40 + TabScheduler.LeadInSeconds }, Assert.Single(resumed));
        }
        player.Begin(50, false);
        hits.Clear();
        player.Collect(50, notes, hits);
        Assert.Equal(60, Assert.Single(hits).Bpm);
    }

    [Fact]
    public void EarlyAttackAcrossTempoChangeIsStillAssignedOnce()
    {
        var evaluator = new AttemptEvaluator();
        evaluator.Add(new(.32, 60, 1), 0);
        var first = evaluator.Timed(new(1, 0, 0, 0, 0, 0, 60, true), 60);
        var second = evaluator.Timed(new(1, 1, 0, 1, 0, .5, 120, true), 60);
        Assert.True(first.Missed);
        Assert.True(second.Pitch && !second.OnBeat);
        Assert.Equal(-180, second.DeltaMs);
    }
}
