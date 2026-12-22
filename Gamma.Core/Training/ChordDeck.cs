using Gamma.Core.Theory;

namespace Gamma.Core.Training;

/// <summary>Shuffle without replacement. Prepare the next card so transitions can be rehearsed.</summary>
public sealed class ChordDeck
{
    private readonly GuitarChord[] cards;
    private readonly Random random;
    private int index;

    public ChordDeck(IEnumerable<GuitarChord> selected, Random? random = null, GuitarChord? first = null)
    {
        cards = selected.DistinctBy(c => c.Symbol).ToArray();
        this.random = random ?? Random.Shared;
        if (cards.Length == 0) return;
        this.random.Shuffle(cards);
        if (first != null)
        {
            int start = Array.FindIndex(cards, c => c.Symbol == first.Symbol);
            if (start > 0) (cards[0], cards[start]) = (cards[start], cards[0]);
        }
        Current = cards[0];
        Round = Position = 1;
        PrepareNext();
    }

    public int Count => cards.Length;
    public int Position { get; private set; }
    public int Round { get; private set; }
    public GuitarChord? Current { get; private set; }
    public GuitarChord? Next => Count > 0 ? cards[index] : null;

    public void Advance()
    {
        if (Next is not { } next) return;
        Current = next;
        if (++Position > Count)
        {
            Round++;
            Position = 1;
        }
        PrepareNext();
    }

    private void PrepareNext()
    {
        if (++index < Count) return;
        index = 0;
        random.Shuffle(cards);
        if (Count > 1 && cards[0] == Current)
        {
            int swap = random.Next(1, Count);
            (cards[0], cards[swap]) = (cards[swap], cards[0]);
        }
    }
}
