using Gamma.Audio.Input;

namespace Gamma.Audio.Output;

/// <summary>Pair is zero-based. An unpaired last output is mono.</summary>
public sealed record AsioOutput(string Driver, int Pair = 0);

public sealed record AsioChannels(string[] Inputs, string[] Outputs)
{
    public string[] Pairs => Outputs.Chunk(2).Select(pair => string.Join(" / ", pair)).ToArray();

    public int[] OutputIndices(int pair)
    {
        if ((uint)pair >= (uint)((Outputs.Length + 1) / 2))
            throw new InvalidOperationException("Выбранные выходы ASIO недоступны. Обновите список выходов.");
        int first = pair * 2;
        return first + 1 < Outputs.Length ? [first, first + 1] : [first];
    }
}

public interface IAudioDevices
{
    string[] AsioDrivers();
    AsioChannels GetChannels(string driver);
    IGuitarCapture CreateCapture(bool asio);
    Task SelectOutputAsync(AsioOutput? selection);
    string OutputInfo { get; }
    event Action<string>? OutputFault;
}
