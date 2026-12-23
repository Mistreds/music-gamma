using Gamma.Audio;
using Gamma.Audio.Output;
using Gamma.Audio.Synthesis;

namespace Gamma.Tests.Audio;

public sealed class AsioOutputTests
{
    [Fact]
    public void PhysicalPairsIncludeAnUnpairedLastChannel()
    {
        var channels = new AsioChannels([], ["A", "B", "C", "D", "E"]);
        Assert.Equal(["A / B", "C / D", "E"], channels.Pairs);
        Assert.Equal([0, 1], channels.OutputIndices(0));
        Assert.Equal([2, 3], channels.OutputIndices(1));
        Assert.Equal([4], channels.OutputIndices(2));
        Assert.Throws<InvalidOperationException>(() => channels.OutputIndices(-1));
        Assert.Throws<InvalidOperationException>(() => channels.OutputIndices(3));
        Assert.Throws<InvalidOperationException>(() => new AsioChannels([], []).OutputIndices(0));
    }

    [Theory]
    [InlineData(44100, 64)]
    [InlineData(48000, 128)]
    [InlineData(96000, 256)]
    public void PlanarRenderMatchesInterleavedMixAtNativeRate(int rate, int frames)
    {
        var planar = new LiveMixer();
        var reference = new LiveMixer();
        foreach (var mixer in new[] { planar, reference })
        {
            mixer.Enqueue(VoiceFactory.Guitar(69, 0, .15, rate));
            mixer.Enqueue(VoiceFactory.Clicks(["beep"], .25, true, rate).Single());
        }
        float[] left = new float[rate / 2], right = new float[left.Length];
        for (int i = 0; i < left.Length; i += frames)
        {
            int count = Math.Min(frames, left.Length - i);
            planar.RenderPair(left.AsSpan(i, count), right.AsSpan(i, count));
        }
        var stereo = new float[left.Length * 2];
        reference.Render(stereo, 2);
        Assert.Equal(left.Length, planar.Rendered);
        Assert.Equal(left, right);
        Assert.Equal(left, stereo.Where((_, i) => i % 2 == 0));
        Assert.Contains(left[..(rate / 8)], s => Math.Abs(s) > .05);
        Assert.All(left[(rate / 5)..(rate / 4)], s => Assert.Equal(0f, s));
        Assert.Contains(left[(rate / 4)..], s => Math.Abs(s) > .05);
        planar.RenderPair(left);
        Assert.Equal(rate, planar.Rendered);
        Assert.All(left, s => Assert.Equal(0f, s));
    }

    [Fact]
    public async Task MissingDriverDoesNotSilentlyPlayOnSystemOutput()
    {
        using var audio = new GuitarAudioEngine();
        var failures = new List<string>();
        audio.OutputFault += failures.Add;
        const string missing = "Gamma missing ASIO driver";
        await audio.SelectOutputAsync(new(missing));
        Assert.Empty(failures);
        await audio.StartAsync();
        Assert.False(audio.OutputAvailable);
        Assert.Contains(missing, Assert.Single(failures));
        await audio.SelectOutputAsync(null);
        Assert.False(audio.OutputAvailable);
    }
}
