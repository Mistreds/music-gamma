using Gamma.Audio;
using Gamma.Audio.Scheduling;
using Gamma.Audio.Synthesis;
using Gamma.Core.Primitives;

namespace Gamma.Tests.Audio;

public sealed class PlaybackEngineTests
{
    private static readonly string[] ClickIds = ["click", "wood", "beep", "rim", "cowbell", "tick"];

    [Fact]
    public void Midi69IsConcertA()
    {
        Assert.Equal(440d, NoteSpelling.Frequency(69), 6);
        Assert.Equal(880d, NoteSpelling.Frequency(81), 6);
    }

    [Fact]
    public void PluckDecaysThroughTheLowpassEnvelope()
    {
        var mixer = new LiveMixer { MusicVolume = 1, ClickVolume = 1 };
        mixer.Enqueue(VoiceFactory.Guitar(69, 0, 0.45, LiveMixer.SampleRate));
        var pcm = mixer.RenderSeconds(0.5);

        var attack = Rms(pcm.AsSpan(400, 1600));
        var tail = Rms(pcm.AsSpan(19_000, 2_000));
        Assert.True(attack > 0.02d, $"attack rms {attack}");
        Assert.True(attack > tail * 8d, $"attack {attack} tail {tail}");
    }

    [Fact]
    public void OrdinaryBeatsKeepUpWithGuitarAndAccentsStandOut()
    {
        // Compare the first 50 ms, including the guitar's attack and the click's decay.
        const int attack = LiveMixer.SampleRate / 20;
        var mixer = new LiveMixer();
        mixer.Enqueue(VoiceFactory.Guitar(45, 0, 0.4, LiveMixer.SampleRate));
        var guitar = Rms(mixer.RenderSeconds(0.05));
        foreach (var id in ClickIds)
        {
            var beat = Rms(RenderClicks([id], accent: false).AsSpan(0, attack));
            var accent = Rms(RenderClicks([id], accent: true).AsSpan(0, attack));
            Assert.True(beat >= guitar * 0.6, $"{id}: beat {beat}, guitar {guitar}");
            Assert.True(accent > beat * 1.2, $"{id}: accent {accent}, beat {beat}");
        }
    }

    [Fact]
    public void SixClickTimbresAreDistinct()
    {
        var rendered = ClickIds.Select(id => RenderClicks([id], accent: true)).ToArray();
        for (var i = 1; i < rendered.Length; i++)
            Assert.True(Distance(rendered[0], rendered[i]) > 0.5d);
    }

    [Fact]
    public void LayeredAccentsLeaveHeadroomWithGuitarAtFullVolume()
    {
        for (var mask = 1; mask < 1 << ClickIds.Length; mask++)
        {
            var ids = ClickIds.Where((_, i) => (mask & 1 << i) != 0).ToArray();
            var mixer = new LiveMixer { MusicVolume = 1, ClickVolume = 1 };
            mixer.Enqueue(VoiceFactory.Guitar(45, 0, 0.4, LiveMixer.SampleRate));
            foreach (var voice in VoiceFactory.Clicks(ids, 0, true, LiveMixer.SampleRate))
                mixer.Enqueue(voice);
            Assert.True(Peak(mixer.RenderSeconds(0.14)) < 0.95, string.Join(",", ids));
        }
    }

    [Fact]
    public void SeveralClicksPlayTogether()
    {
        var one = RenderClicks(["click"], accent: true);
        var both = RenderClicks(["click", "wood", "beep"], accent: true);
        Assert.True(Distance(one, both) > 0.5d);
        Assert.True(Peak(both) > 0.01d);
    }

    [Fact]
    public void MusicAndClickVolumesMuteTheirBuses()
    {
        var mixer = new LiveMixer { MusicVolume = 0, ClickVolume = 1 };
        mixer.Enqueue(VoiceFactory.Guitar(64, 0, 0.2, LiveMixer.SampleRate));
        foreach (var voice in VoiceFactory.Clicks(["beep"], 0, true, LiveMixer.SampleRate))
            mixer.Enqueue(voice);
        var clicksOnly = mixer.RenderSeconds(0.12);
        Assert.True(Peak(clicksOnly) > 0.01d);

        mixer.ClickVolume = 0;
        mixer.Enqueue(VoiceFactory.Guitar(64, mixer.Rendered / (double)LiveMixer.SampleRate, 0.2, LiveMixer.SampleRate));
        foreach (var voice in VoiceFactory.Clicks(["beep"], mixer.Rendered / (double)LiveMixer.SampleRate, true, LiveMixer.SampleRate))
            mixer.Enqueue(voice);
        var silent = mixer.RenderSeconds(0.12);
        Assert.Equal(0d, Peak(silent));
    }

    [Fact]
    public void LowpassAttenuatesFrequenciesAboveCutoff()
    {
        var open = Rms(Filtered(8_000, BiquadMode.None, 300));
        var closed = Rms(Filtered(8_000, BiquadMode.LowPass, 300));
        var kept = Rms(Filtered(120, BiquadMode.LowPass, 2_000));
        Assert.True(closed < open * 0.25d, $"closed {closed} open {open}");
        Assert.True(kept > closed * 4d, $"kept {kept} closed {closed}");
    }

    [Fact]
    public void SchedulerUsesEighthNotesLookaheadClicksAndAccents()
    {
        var scheduler = new TabScheduler { Bpm = 120, Loop = false, Metronome = true };
        int[] notes = [60, 62, 64, 65, 67, 69, 71, 72, 74];
        scheduler.Begin(0, resume: false);
        Assert.Equal(0.25d, scheduler.StepSeconds, 6);

        var hits = new List<ScheduledHit>();
        scheduler.Collect(0, notes, hits);
        Assert.Single(hits);
        Assert.Equal(0, hits[0].Index);
        Assert.Equal(60, hits[0].Midi);
        Assert.InRange(hits[0].TimeSeconds, 0.059d, 0.061d);
        Assert.True(hits[0].Click);
        Assert.True(hits[0].Accent);
        Assert.True(hits[0].TimeSeconds < TabScheduler.LookaheadSeconds);

        scheduler.Collect(0.2d, notes, hits);
        Assert.Equal(2, hits.Count);
        Assert.Equal(1, hits[1].Index);
        Assert.False(hits[1].Click);

        var now = 0.2d;
        while (hits.Count < 8)
        {
            now += 0.05d;
            scheduler.Collect(now, notes, hits);
        }

        Assert.Equal([true, false, true, false, true, false, true, false], hits.Take(8).Select(hit => hit.Click).ToArray());
        Assert.True(hits[0].Accent);
        Assert.False(hits[2].Accent);
        Assert.False(hits[6].Accent);
    }

    [Fact]
    public void SchedulerLoopsOrStopsAndPauseHoldsTheIndex()
    {
        var scheduler = new TabScheduler { Bpm = 200, Loop = true };
        int[] notes = [40, 41];
        scheduler.Begin(0, resume: false);
        var hits = new List<ScheduledHit>();
        var now = 0d;
        while (hits.Count < 4)
        {
            scheduler.Collect(now, notes, hits);
            now += 0.05d;
        }

        Assert.Equal([0, 1, 0, 1], hits.Take(4).Select(hit => hit.Index).ToArray());
        Assert.DoesNotContain(hits, hit => hit.IsRest || hit.Click);

        var paused = hits.Count;
        scheduler.Pause();
        scheduler.Collect(now + 2, notes, hits);
        Assert.Equal(paused, hits.Count);
        Assert.Equal(1, scheduler.Index);

        scheduler.Begin(now + 2, resume: true);
        scheduler.Collect(now + 2, notes, hits);
        Assert.Equal(0, hits[^1].Index);

        scheduler.Loop = false;
        scheduler.Metronome = true;
        scheduler.Stop();
        scheduler.Begin(0, resume: false);
        hits.Clear();
        now = 0;
        var guard = 0;
        while (!scheduler.Completed && guard++ < 40)
        {
            scheduler.Collect(now, notes, hits);
            now += 0.05d;
        }

        Assert.True(scheduler.Completed);
        Assert.Equal(-1, scheduler.Index);
        Assert.Equal([0, 1], hits.Select(hit => hit.Index).ToArray());
    }

    [Fact]
    public void PauseDiscardsLookaheadAndResumesAfterLastAudibleNote()
    {
        var scheduler = new TabScheduler { Bpm = 120, Loop = true, Metronome = true };
        int[] notes = [45, 48, 50, 52, 55, 57, 60];
        var hits = new List<ScheduledHit>();
        scheduler.Begin(0, resume: false);
        scheduler.Collect(1.45, notes, hits);
        Assert.Equal(0.25, scheduler.StepSeconds);
        Assert.Equal(1.31, hits[5].TimeSeconds, 6);
        Assert.Equal(1.56, hits[6].TimeSeconds, 6);

        scheduler.PauseAt(5);
        hits.Clear();
        scheduler.Collect(2, notes, hits);
        Assert.Empty(hits);
        scheduler.Begin(3, resume: true);
        scheduler.Collect(3, notes, hits);
        Assert.Equal(60, Assert.Single(hits).Midi);
        Assert.True(hits[0].Click);
        scheduler.Collect(3.2, notes, hits);
        Assert.False(hits[1].IsRest);
        Assert.Equal(0, hits[1].Index);
        Assert.True(hits[1].Click && hits[1].Accent);
        scheduler.Collect(3.5, notes, hits);
        Assert.Equal(1, hits[2].Index);
        Assert.False(hits[2].Click);
        Assert.False(hits[2].Accent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(36)]
    public void EveryPassStartsImmediatelyOnBeatOneOfFourFour(int length)
    {
        var clock = new TabScheduler { Loop = true, Metronome = true, Bpm = 120 };
        clock.Begin(0, false);
        var hits = new List<ScheduledHit>();
        clock.Collect(12 - TabScheduler.LookaheadSeconds, new int[length], hits);
        Assert.Equal(48, hits.Count);
        for (int i = 0; i < hits.Count; i++)
        {
            int step = i % length;
            Assert.Equal(i, hits[i].Ordinal);
            Assert.Equal(i / length, hits[i].Lap);
            Assert.False(hits[i].IsRest);
            Assert.Equal(step, hits[i].Index);
            Assert.Equal(step % 2 == 0, hits[i].Click);
            Assert.Equal(step % 8 == 0, hits[i].Accent);
            Assert.Equal(12000 * i, Math.Round((hits[i].TimeSeconds - hits[0].TimeSeconds) * 48000));
        }
    }

    [Fact]
    public void SwitchingMetronomeOnMidPassAccentsTheNextStart()
    {
        int[] phrase = [45, 48, 45];
        var clock = new TabScheduler { Loop = true, Bpm = 120 };
        var hits = new List<ScheduledHit>();
        clock.Begin(0, false);
        clock.Collect(0.75, phrase, hits);
        Assert.Equal(1, hits[3].Lap);
        Assert.Equal(0, hits[3].Index);
        Assert.DoesNotContain(hits, hit => hit.Click || hit.IsRest);

        clock.Metronome = true;
        clock.Collect(1.5, phrase, hits);
        var first = hits.Single(hit => hit.Lap == 2 && hit.Index == 0 && !hit.IsRest);
        Assert.True(first.Click && first.Accent);
        Assert.Equal(45, first.Midi);
        Assert.Equal(phrase, hits.Where(hit => hit.Lap == 1 && !hit.IsRest).Select(hit => hit.Midi));
    }

    [Fact]
    public void PlaysBothMatchingEndpointsAndAppliesTempoAtLapStart()
    {
        var scheduler = new TabScheduler { Loop = true, Bpm = 120 };
        int[] notes = [45, 48, 45];
        var hits = new List<ScheduledHit>();
        scheduler.Begin(0, false);
        scheduler.NextLapBpm = 100;
        scheduler.Collect(1, notes, hits);
        Assert.Equal([0, 1, 2, 0, 1], hits.Select(h => h.Index));
        Assert.Equal([45, 48, 45, 45, 48], hits.Select(h => h.Midi));
        Assert.Equal(0.25, hits[3].TimeSeconds - hits[2].TimeSeconds, 8);
        Assert.Equal([120d, 120d, 120d, 100d, 100d], hits.Select(h => h.Bpm));
    }

    [Fact]
    public void EighthClicksFollowEveryNoteAcrossPauseAndLoop()
    {
        var clock = new TabScheduler { Bpm = 120, Metronome = true, MetronomeEighths = true };
        int[] notes = [45, 48, 45];
        var hits = new List<ScheduledHit>();
        clock.Begin(0, false);
        clock.Collect(0.5, notes, hits);
        clock.Pause();
        clock.Begin(1, true);
        clock.Collect(2.2, notes, hits);
        Assert.Equal(9, hits.Count);
        Assert.All(hits, hit => Assert.True(hit.Click));
        Assert.Equal([0L, 3L, 6L], hits.Where(h => h.Accent).Select(h => h.Ordinal));
        Assert.DoesNotContain(hits, hit => hit.IsRest);
        Assert.Equal(0, hits[3].Index);
        Assert.Equal(0.25, hits[4].TimeSeconds - hits[3].TimeSeconds, 8);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void PauseBarsKeepTheClickAndDelayOnlyTheNextPass(int bars, bool eighths)
    {
        var clock = new TabScheduler { Bpm = 120, PauseBars = bars, Metronome = true, MetronomeEighths = eighths };
        var hits = new List<ScheduledHit>();
        clock.Begin(0, false);
        clock.NextLapBpm = 100;
        clock.Collect(0.75 + 2 * bars, [45, 48, 45], hits);
        var notes = hits.Where(h => !h.IsRest).ToArray();
        Assert.Equal([0, 1, 2, 0], notes.Select(h => h.Index));
        Assert.Equal(0.25 + 2 * bars, notes[3].TimeSeconds - notes[2].TimeSeconds, 8);
        Assert.True(notes[3].Click && notes[3].Accent);
        Assert.Equal(1, notes[3].Lap);
        Assert.Equal(100, notes[3].Bpm);
        var rest = hits.Where(h => h.IsRest).ToArray();
        Assert.Equal(8 * bars, rest.Length);
        for (int i = 0; i < rest.Length; i++)
        {
            Assert.Equal(eighths || i % 2 == 0, rest[i].Click);
            Assert.Equal(i % 8 == 0, rest[i].Accent);
        }
    }

    [Fact]
    public void ResumeRestFromAudibleStepAndStopWithoutTrailingPause()
    {
        var clock = new TabScheduler { Bpm = 120, PauseBars = 1 };
        var hits = new List<ScheduledHit>();
        clock.Begin(0, false);
        clock.Collect(1.5, [45], hits);
        var heard = hits[3];
        clock.PauseAt(heard.Index, heard.Ordinal, heard.Lap, heard.RestStep);
        hits.Clear();
        clock.Begin(2, true);
        clock.Collect(3.25, [45], hits);
        Assert.Equal([4, 5, 6, 7, 8, 0], hits.Select(h => h.RestStep));
        Assert.DoesNotContain(hits, h => h.Click);
        clock.Loop = false;
        clock.Collect(4, [45], hits);
        Assert.True(clock.Completed);
        Assert.Equal(6, hits.Count);
    }

    [Fact]
    public async Task StartAndStopTolerateAMissingDevice()
    {
        using var engine = new GuitarAudioEngine();
        engine.SetMusicVolume(0);
        engine.SetClickVolume(0);
        engine.SetMetronome(true);
        engine.SetClickSounds(["click", "tick"]);
        await engine.StartAsync(CancellationToken.None);
        engine.PreviewClick("wood");
        engine.Pluck(64, 0.2);
        await engine.StopAsync(CancellationToken.None);
    }

    private static float[] RenderClicks(IReadOnlyList<string> ids, bool accent)
    {
        var mixer = new LiveMixer();
        foreach (var voice in VoiceFactory.Clicks(ids, 0, accent, LiveMixer.SampleRate))
            mixer.Enqueue(voice);
        return mixer.RenderSeconds(0.14);
    }

    private static float[] Filtered(double frequency, BiquadMode mode, double cutoff)
    {
        var filter = new BiquadFilter();
        var buffer = new float[4_800];
        var sampleRate = LiveMixer.SampleRate;
        for (var i = 0; i < buffer.Length; i++)
        {
            var dry = Math.Sin(2d * Math.PI * frequency * i / sampleRate);
            if (mode == BiquadMode.None)
            {
                buffer[i] = (float)dry;
                continue;
            }

            filter.Configure(mode, cutoff, 0.707, sampleRate);
            buffer[i] = (float)filter.Process(dry);
        }

        return buffer;
    }

    private static double Rms(ReadOnlySpan<float> samples)
    {
        double energy = 0;
        foreach (var sample in samples)
            energy += sample * sample;
        return Math.Sqrt(energy / samples.Length);
    }

    private static double Peak(ReadOnlySpan<float> samples)
    {
        var peak = 0d;
        foreach (var sample in samples)
            peak = Math.Max(peak, Math.Abs(sample));
        return peak;
    }

    private static double Distance(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        var count = Math.Min(left.Length, right.Length);
        double distance = 0;
        for (var i = 0; i < count; i++)
            distance += Math.Abs(left[i] - right[i]);
        return distance;
    }
}
