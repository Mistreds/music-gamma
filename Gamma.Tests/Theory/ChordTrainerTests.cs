using Gamma.Core.Primitives;
using Gamma.Core.Theory;
using Gamma.Core.Training;

namespace Gamma.Tests.Theory;

public sealed class ChordTrainerTests
{
    [Fact]
    public void Catalog_CoversEveryPitchClassAndContainsNoDuplicateCards()
    {
        var chords = ChordCatalog.All;
        Assert.Equal(63 * 12, chords.Count);
        Assert.Equal(chords.Count, chords.DistinctBy(c => c.Symbol).Count());
        Assert.Equal(8, chords.Count(c => c.Group == ChordGroup.Basic));
        Assert.All(chords.GroupBy(c => c.Name), group =>
            Assert.Equal(Enumerable.Range(0, 12), group.Select(c => c.Root.PitchClass.Value).Order()));
        Assert.All(Enum.GetValues<ChordGroup>(), group => Assert.Contains(chords, c => c.Group == group));
        Assert.All(Enum.GetValues<ChordLevel>(), level => Assert.Contains(chords, c => c.Level == level));
    }

    [Fact]
    public void EveryGrip_PlaysExactlyItsDeclaredTonesWithTheCorrectBass()
    {
        foreach (var chord in ChordCatalog.All)
        {
            Assert.Equal(Fretboard.LowStringToTabIndex, chord.Strings.Select(s => s.StringIndex));
            Assert.All(chord.Formula, t => Assert.Equal(t.PitchClass, NoteSpelling.Wrap(chord.Root.PitchClass.Value + t.Semitones)));
            Assert.All(chord.Formula.Except(chord.Tones), t =>
                Assert.True(t.Degree == "5" || (t.Degree == "11" && chord.Symbol.Contains("13")), chord.Symbol));
            Assert.Equal(chord.Tones.Select(t => t.PitchClass).Order(), chord.Played.Select(s => s.Midi % 12).Distinct().Order());
            Assert.Equal(chord.Tones.Select(t => t.Name).Order(), chord.Played.Select(s => s.Note).Distinct().Order());
            var bass = chord.Group == ChordGroup.Inversion ? chord.Symbol.Split('/')[1] : chord.Root.Id;
            Assert.Equal(bass, chord.Played.MinBy(s => s.Midi)!.Note);
            Assert.True(chord.Played.Min(s => s.Fret) < 12, chord.Symbol);
            Assert.All(chord.Strings, s =>
            {
                Assert.InRange(s.Fret, -1, Fretboard.FretCount);
                if (s.Fret <= 0) Assert.Equal(0, s.Finger);
                else Assert.InRange(s.Finger, 1, 4);
                if (s.Fret >= 0) Assert.Equal(s.String.Midi + s.Fret, s.Midi);
            });

            var frets = chord.Played.Where(s => s.Fret > 0).Select(s => s.Fret).DefaultIfEmpty().ToArray();
            Assert.InRange(frets.Max() - frets.Min(), 0, 3);
            foreach (var bar in chord.Barres)
            {
                Assert.All(chord.Played.Where(s => s.Finger == bar.Finger), s => Assert.Equal(bar.Fret, s.Fret));
                Assert.All(chord.Played.Where(s => s.StringIndex <= bar.FromString && s.StringIndex >= bar.ThroughString),
                    s => Assert.True(s.Fret >= bar.Fret, chord.Symbol));
            }
        }
    }

    [Theory]
    [InlineData("C", "1 3 5", "C E G", "0 4 7")]
    [InlineData("Cmaj7", "1 3 5 7", "C E G B", "0 4 7 11")]
    [InlineData("C7", "1 3 5 b7", "C E G Bb", "0 4 7 10")]
    [InlineData("Cm7", "1 b3 5 b7", "C Eb G Bb", "0 3 7 10")]
    [InlineData("F#m7", "1 b3 5 b7", "F# A C# E", "0 3 7 10")]
    [InlineData("Cdim7", "1 b3 b5 bb7", "C Eb Gb Bbb", "0 3 6 9")]
    [InlineData("C13", "1 3 5 b7 9 11 13", "C E G Bb D F A", "0 4 7 10 14 17 21")]
    [InlineData("Abmaj9#11", "1 3 5 7 9 #11", "Ab C Eb G Bb D", "0 4 7 11 14 18")]
    public void FullFormula_IsIndependentOfGuitarVoicing(string symbol, string degrees, string notes, string semitones)
    {
        var chord = ChordCatalog.All.Single(c => c.Symbol == symbol);
        Assert.Equal(degrees, string.Join(" ", chord.Formula.Select(t => t.Degree)));
        Assert.Equal(notes, string.Join(" ", chord.Formula.Select(t => t.Name)));
        Assert.Equal(semitones, string.Join(" ", chord.Formula.Select(t => t.Semitones)));
    }

    [Theory]
    [InlineData("Am", "x02210", "x02310", "A C E")]
    [InlineData("G", "320003", "210003", "G B D")]
    [InlineData("F", "133211", "134211", "F A C")]
    [InlineData("C5", "x355xx", "x134xx", "C G")]
    [InlineData("E5", "022xxx", "012xxx", "E B")]
    [InlineData("C7", "x32310", "x32410", "C E Bb")]
    [InlineData("Cdim7", "x3424x", "x2314x", "C Eb Gb Bbb")]
    [InlineData("C7#9", "x3234x", "x2134x", "C E Bb D#")]
    [InlineData("Cmaj9#11", "x32432", "x21431", "C E B D F#")]
    [InlineData("D/F#", "2x0232", "1x0234", "D F# A")]
    [InlineData("Em7/D", "xx0000", "xx0000", "E G B D")]
    [InlineData("E13", "0x0122", "0x0123", "E G# D F# C#")]
    public void ReferenceFingerings(string symbol, string frets, string fingers, string notes)
    {
        var chord = ChordCatalog.All.Single(c => c.Symbol == symbol);
        Assert.Equal(frets, string.Concat(chord.Strings.Select(s => s.Fret < 0 ? "x" : s.Fret.ToString())));
        Assert.Equal(fingers, string.Concat(chord.Strings.Select(s => s.Fret < 0 ? "x" : s.Finger.ToString())));
        Assert.Equal(notes, string.Join(" ", chord.Tones.Select(t => t.Name)));
    }

    [Fact]
    public void Search_UnderstandsEnharmonicRootsAndRussianNames()
    {
        Assert.True(ChordCatalog.All.Single(c => c.Symbol == "Bbm7").Matches("A♯m7"));
        Assert.True(ChordCatalog.All.Single(c => c.Symbol == "F#").Matches("G♭"));
        Assert.True(ChordCatalog.All.Single(c => c.Symbol == "Em").Matches("минор"));
        Assert.True(ChordCatalog.All.Single(c => c.Symbol == "Am7/G").Matches("Am/G"));
        Assert.True(ChordCatalog.All.Single(c => c.Symbol == "Cmaj7/B").Matches("C/B"));
    }

    [Fact]
    public void Shuffle_MixesCategoriesOncePerRoundAndKeepsThePreview()
    {
        var hand = ChordCatalog.All.Where(c => c.Group is ChordGroup.Basic or ChordGroup.Power).ToArray();
        var deck = new ChordDeck(hand.Concat(hand.Take(2)), new Random(41));
        Assert.Equal(hand.Length, deck.Count);
        var orders = new HashSet<string>();
        for (int round = 1; round <= 10; round++)
        {
            var played = new List<string>();
            for (int i = 1; i <= hand.Length; i++)
            {
                Assert.Equal(round, deck.Round);
                Assert.Equal(i, deck.Position);
                played.Add(deck.Current!.Symbol);
                var preview = deck.Next;
                Assert.NotEqual(deck.Current, preview);
                deck.Advance();
                Assert.Same(preview, deck.Current);
            }
            Assert.Equal(hand.Select(c => c.Symbol).Order(), played.Order());
            orders.Add(string.Join(",", played));
        }
        Assert.True(orders.Count > 1);
    }

    [Fact]
    public void ManualChoice_StartsWithThatChordThenPlaysTheRestOnce()
    {
        var hand = ChordCatalog.All.Where(c => c.Group == ChordGroup.Basic).ToArray();
        foreach (var first in hand)
        {
            var deck = new ChordDeck(hand, new Random(41), first);
            Assert.Same(first, deck.Current);
            var remaining = hand.ToHashSet();
            for (int i = 1; i <= hand.Length; i++)
            {
                Assert.Equal(i, deck.Position);
                Assert.True(remaining.Remove(deck.Current!));
                var next = deck.Next;
                Assert.NotEqual(deck.Current, next);
                deck.Advance();
                Assert.Same(next, deck.Current);
            }
            Assert.Empty(remaining);
            Assert.Equal(2, deck.Round);
        }
        var reduced = new ChordDeck(hand.Skip(1), first: hand[0]);
        Assert.NotEqual(hand[0], reduced.Current);
    }

    [Fact]
    public void EmptyAndSingleChord_AreSafe()
    {
        var empty = new ChordDeck([]);
        empty.Advance();
        Assert.Null(empty.Current);
        Assert.Null(empty.Next);
        var one = new ChordDeck([ChordCatalog.All[0]]);
        one.Advance();
        Assert.Same(ChordCatalog.All[0], one.Current);
        Assert.Equal(2, one.Round);
    }
}
