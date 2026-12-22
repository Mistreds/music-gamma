using Gamma.Core.Primitives;
using Gamma.Core.Theory;

namespace Gamma.Desktop.ViewModels;

public sealed record NoteAtlasItem(string Name, string Places);

public sealed class NoteAtlasViewModel : ViewModelBase
{
    public NoteAtlasViewModel(TuningEntity tuning)
    {
        var items = new List<NoteAtlasItem>(12);
        for (var pitchClass = 0; pitchClass < 12; pitchClass++)
        {
            var sharp = NoteSpelling.SharpNames[pitchClass];
            var flat = NoteSpelling.FlatNames[pitchClass];
            var name = sharp == flat ? sharp : $"{sharp} / {flat}";
            var places = new List<string>();
            foreach (var guitarString in tuning.Strings.OrderBy(item => item.StringIndex))
            {
                for (var fret = 0; fret <= tuning.FretCount; fret++)
                {
                    if (NoteSpelling.Wrap(guitarString.Midi + fret) == pitchClass)
                        places.Add($"{guitarString.StringId}{fret}");
                }
            }

            items.Add(new NoteAtlasItem(name, string.Join(" · ", places)));
        }

        Items = items;
    }

    public IReadOnlyList<NoteAtlasItem> Items { get; }
}
