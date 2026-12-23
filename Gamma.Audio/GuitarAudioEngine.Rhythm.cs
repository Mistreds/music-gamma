using System.Diagnostics;
using Gamma.Audio.Scheduling;
using Gamma.Audio.Synthesis;
using Gamma.Core.Training;

namespace Gamma.Audio;

public sealed partial class GuitarAudioEngine
{
    private double rhythmOrigin;

    public RhythmClock RhythmClock => new(Now - Volatile.Read(ref rhythmOrigin),
        Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

    public void BeginRhythm(RhythmPlan plan, bool example, bool metronome, double? resumeSeconds)
    {
        lock (transportGate)
        {
            ObjectDisposedException.ThrowIf(disposed != 0, this);
            CancelRunLocked();
            scheduler.Stop();
            mixer.Clear();
            var rhythm = new RhythmScheduler(plan, example, metronome, Now, resumeSeconds);
            Volatile.Write(ref rhythmOrigin, rhythm.Origin);
            runCts = new CancellationTokenSource();
            int generation = runGeneration;
            var token = runCts.Token;
            _ = Task.Run(() => RunRhythmAsync(plan, rhythm, generation, token), token);
        }
    }

    private async Task RunRhythmAsync(RhythmPlan plan, RhythmScheduler rhythm, int generation, CancellationToken token)
    {
        var events = new List<RhythmEvent>(8);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));
        try
        {
            do
            {
                lock (transportGate)
                {
                    if (generation != runGeneration || !OutputAvailable) return;
                    events.Clear();
                    rhythm.Collect(Now, events);
                    foreach (var e in events)
                    {
                        if (e.Click) EnqueueClicks(e.Time, e.Accent);
                        if (e.Hit.Length > 0) PlayRhythmHit(plan, e);
                    }
                }
            } while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void PlayRhythmHit(RhythmPlan plan, RhythmEvent e)
    {
        int rate = SampleRate;
        double length = Math.Min(.85, e.Hit.Length * plan.TickSeconds * .94);
        if (plan.Sound == RhythmSound.Em)
        {
            ReadOnlySpan<int> chord = [40, 47, 52, 55, 59, 64];
            for (int i = 0; i < chord.Length; i++)
                mixer.Enqueue(VoiceFactory.Guitar(chord[e.Hit.Up ? 5 - i : i], e.Time + .003 * i, length, rate, ClockOrigin));
        }
        else if (plan.Sound == RhythmSound.Muted)
            mixer.Enqueue(new SynthVoice
            {
                StartSample = (long)Math.Round((e.Time - ClockOrigin) * rate), LengthSamples = (int)Math.Round(.075 * rate),
                SampleRate = rate, DurationSeconds = .06, Noise = true,
                Filter = BiquadMode.BandPass, FilterHz0 = 1100, FilterQ = .7
            });
        else mixer.Enqueue(VoiceFactory.Guitar(40 + e.Hit.Fret, e.Time, length, rate, ClockOrigin));
    }
}
