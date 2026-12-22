namespace Gamma.Core.Theory;

public sealed record FingerHint(int? Finger, string Movement);

public static class FingeringPlanner
{
    // One location per MIDI height. Minimize movement over the phrase, not just at a single string crossing.
    public static List<TabEvent> Route(IEnumerable<TabEvent> candidates)
    {
        var groups = candidates.OrderBy(n => n.Midi).ThenByDescending(n => n.StringIndex)
            .GroupBy(n => n.Midi).Select(g => g.ToArray()).ToArray();
        if (groups.Length == 0) return [];
        int[][] costs = groups.Select(g => new int[g.Length]).ToArray();
        int[][] parents = groups.Select(g => new int[g.Length]).ToArray();
        for (int i = 1; i < groups.Length; i++)
        for (int j = 0; j < groups[i].Length; j++)
        {
            var next = groups[i][j];
            costs[i][j] = int.MaxValue;
            for (int k = 0; k < groups[i - 1].Length; k++)
            {
                var prev = groups[i - 1][k];
                int shift = prev.Fret == 0 || next.Fret == 0 ? 0 : Math.Abs(prev.Fret - next.Fret);
                int jump = prev.StringIndex - next.StringIndex;
                int cost = costs[i - 1][k] + shift + Math.Max(0, shift - 3) * 4 +
                    Math.Abs(jump) + (jump < 0 || jump > 1 ? 12 : 0);
                if (cost >= costs[i][j]) continue;
                costs[i][j] = cost;
                parents[i][j] = k;
            }
        }
        var result = new TabEvent[groups.Length];
        int choice = Array.IndexOf(costs[^1], costs[^1].Min());
        for (int i = groups.Length - 1; i >= 0; i--)
        {
            result[i] = groups[i][choice];
            choice = parents[i][choice];
        }
        return [.. result];
    }

    public static FingerHint[] Plan(IReadOnlyList<(int String, int Fret, int? Finger)> steps)
    {
        var hints = new FingerHint[steps.Count];
        int hand = 0;
        for (int i = 0; i < steps.Count; i++)
        {
            var (str, fret, manual) = steps[i];
            if (fret == 0)
            {
                hints[i] = new(null, "Открытая струна");
                continue;
            }
            int low = fret, high = fret;
            for (int j = i + 1; j < steps.Count && j <= i + 3 && steps[j].String == str; j++)
            {
                if (steps[j].Fret == 0) continue;
                if (Math.Max(high, steps[j].Fret) - Math.Min(low, steps[j].Fret) > 4) break;
                low = Math.Min(low, steps[j].Fret);
                high = Math.Max(high, steps[j].Fret);
            }
            int previous = hand;
            if (hand == 0 || low < hand || high > hand + 4 ||
                (i > 0 && steps[i - 1].String != str && high == hand + 4 && low > hand))
                hand = low;
            var finger = manual ?? Math.Clamp(fret - hand + 1, 1, 4);
            // Keep the middle fingers in the same places on the way back down a stretch.
            // A harmonic minor group such as 5–8–9 needs 1–3–4, not two consecutive pinkies.
            if (manual is null && fret - hand is 2 or 3)
            {
                bool extended = high == hand + 4;
                bool secondFretUsed = false;
                for (int j = i; j >= 0 && j >= i - 3 && steps[j].String == str; j--)
                {
                    if (steps[j].Fret == hand + 4) extended = true;
                    if (steps[j].Fret == hand + 1) secondFretUsed = true;
                }
                for (int j = i + 1; j < steps.Count && j <= i + 3 && steps[j].String == str; j++)
                    if (steps[j].Fret == hand + 1) secondFretUsed = true;
                if (extended) finger = fret - hand == 3 || secondFretUsed ? 3 : 2;
            }
            bool stretch = fret - hand >= 4 || high - low == 4;
            if (manual != null) hand = Math.Max(1, fret - finger + 1);
            string movement = previous != 0 && hand != previous ? $"Сдвиг к ладу {hand}" : "";
            if (stretch) movement = (movement + " · Растяжка мизинца").TrimStart(' ', '·');
            hints[i] = new(finger, movement);
        }
        return hints;
    }
}
