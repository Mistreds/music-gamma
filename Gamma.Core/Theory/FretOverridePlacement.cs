using Gamma.Core.Primitives;

namespace Gamma.Core.Theory;

public static class FretOverridePlacement
{
    public static bool TryResolve(FretOverrideEntity item, TuningEntity tuning, PitchClass root, out int fret)
    {
        var fretCount = item.LegacyLimit ?? tuning.FretCount;
        if (item.Fret is int absolute && (uint)absolute <= (uint)fretCount)
        {
            fret = absolute;
            return true;
        }

        if (item.FretOffset is not int offset)
        {
            fret = 0;
            return false;
        }

        var open = tuning.Strings.FirstOrDefault(guitarString => guitarString.StringIndex == item.StringIndex)?.Midi;
        if (open is not int openMidi)
        {
            fret = 0;
            return false;
        }

        var rootFret = NoteSpelling.Wrap(root.Value - NoteSpelling.Wrap(openMidi));
        var resolved = rootFret + offset;
        if (resolved < 0)
            resolved += 12;
        if (resolved > fretCount)
            resolved -= 12;
        if ((uint)resolved > (uint)fretCount)
        {
            fret = 0;
            return false;
        }

        fret = resolved;
        return true;
    }
}
