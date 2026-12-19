namespace BBT_STR.Events;

internal enum ProphecyPage { Sealed, Hand, Encounters, Ancients, Freezing, Cracked, Shattered, Departed }

// Forecasting works on lists of values, never a live card pile, room queue or combat hook.
internal static class ProphecyRules
{
    internal const int Cost = 10;
    internal const int MinimumMaxHp = Cost + 1;

    internal static bool MeetsHealthThreshold(int hp, int maxHp) =>
        maxHp >= MinimumMaxHp && 3L * hp >= maxHp;

    internal static bool CanShatter(int hp, bool hasTarget) => hp > Cost && hasTarget;

    internal static T[] Peek<T>(IReadOnlyList<T> rooms, int visited)
    {
        if (rooms.Count == 0 || visited < 0)
            return [];
        var result = new T[3];
        for (var i = 0; i < result.Length; i++)
            result[i] = rooms[(int)(((long)visited + i) % rooms.Count)];
        return result;
    }

    internal readonly record struct Card<T>(T Value, bool Innate, bool Bottom, int ExtraDraws);
    internal readonly record struct Draw<T>(T Value, bool Extra);

    // Each innate is moved to the front individually. A bottom enchantment wins over innate.
    internal static List<Draw<T>> Opening<T>(IReadOnlyList<Card<T>> shuffled, int count, int capacity,
        int alreadyInHand = 0, bool preventExtraDraws = false)
    {
        var top = shuffled.Where(c => c.Innate && !c.Bottom).Reverse().ToList();
        count = Math.Min(capacity, Math.Max(count, top.Count));
        var queue = new Queue<Card<T>>(top.Concat(shuffled.Where(c => !c.Innate && !c.Bottom))
            .Concat(shuffled.Where(c => c.Bottom)));
        var drawn = new List<Draw<T>>();
        var occupied = alreadyInHand;
        DrawCards(count, false);
        return drawn;

        void DrawCards(int amount, bool extra)
        {
            // Egg occupies a slot until all of its nested draws have resolved.
            while (amount-- > 0 && occupied < capacity && queue.TryDequeue(out var card))
            {
                occupied++;
                drawn.Add(new(card.Value, extra));
                if (card.ExtraDraws <= 0)
                    continue;
                if (!preventExtraDraws)
                    DrawCards(card.ExtraDraws, true);
                occupied--;
            }
        }
    }
}
