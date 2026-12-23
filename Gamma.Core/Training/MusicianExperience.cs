namespace Gamma.Core.Training;

public readonly record struct MusicianLevel(int Number, int Earned, int Required)
{
    public const int FirstCost = 25_000;
    public const int Increase = 5_000;
    public int Remaining => Required - Earned;
    public double Percent => 100d * Earned / Required;

    public static MusicianLevel FromXp(int xp)
    {
        int number = 1, cost = FirstCost;
        while (xp >= cost)
        {
            xp -= cost;
            cost += Increase;
            number++;
        }
        return new(number, xp, cost);
    }

    public static IReadOnlyList<(int Level, string Title)> Ranks { get; } =
    [
        (1, "Первые ноты"), (5, "Уверенный старт"), (15, "Солист"),
        (30, "Виртуоз"), (50, "Мастер грифа")
    ];

    public string Rank
    {
        get
        {
            int level = Number;
            return Ranks.Last(r => level >= r.Level).Title;
        }
    }
}

public sealed record MusicianExperience(int Balance, int Earned, int CurrentLoss, int DaysAway, DateTimeOffset? NextLoss)
{
    public const int RestDays = 2;
    public int Lost => Earned - Balance;
    public MusicianLevel Level => MusicianLevel.FromXp(Balance);

    // Replay each gap before crediting the next attempt. Reading the profile never
    // changes history, and returning to practice cannot undo an earlier deduction.
    public static MusicianExperience Calculate(IEnumerable<(DateTimeOffset Date, int Xp)> activity,
        DateTimeOffset now, DateTimeOffset? trackingSince = null)
    {
        int balance = 0, earned = 0;
        DateTimeOffset? last = null;
        foreach (var (date, xp) in activity.OrderBy(a => a.Date))
        {
            var time = trackingSince is { } start && date < start ? start : date;
            if (time > now) time = now;
            if (last.HasValue) balance = AfterBreak(balance, (time - last.Value).Days);
            balance += xp;
            earned += xp;
            last = time;
        }

        int days = last.HasValue ? (now - last.Value).Days : 0;
        int current = AfterBreak(balance, days);
        var next = current == 0 ? null : last?.AddDays(Math.Max(RestDays, days) + 1);
        return new(current, earned, balance - current, days, next);
    }

    private static int AfterBreak(int xp, int days)
    {
        // Keep whole XP, rounding each day's 1% loss up to the next point.
        for (int day = RestDays; day < days && xp > 0; day++)
            xp = (int)(xp * 99L / 100);
        return xp;
    }
}
