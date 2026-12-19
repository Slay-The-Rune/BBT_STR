namespace BBT_STR.Combat.Patterns;

/// <summary>One deterministic score for all attack intents in the encounter.</summary>
internal sealed record DanmakuExoskeletonScore(float Duration, DanmakuExoskeletonScore.Beat[] Beats)
{
    internal const int SkitterId = 105;
    internal const int MandiblesId = 106;

    internal readonly record struct Cell(int X, int Y);
    internal sealed record Beat(int Attacker, bool Bite, bool Wing, float Start, float Warning, float Active,
        int Danger, Cell[][] Paths);

    internal static DanmakuExoskeletonScore Create(int difficulty, int survivors, int seed, IReadOnlyList<int> attacks)
    {
        var random = new Random(seed);
        var grid = difficulty > 0;
        var finale = grid && survivors == 1;
        var cadence = finale ? 0.84f : 0.97f;
        var beatCount = attacks.Count switch
        {
            >= 3 => 6,
            2 => 4,
            _ when finale || attacks[0] == SkitterId => 3,
            _ => 1,
        };
        var lastCharge = Enumerable.Range(0, beatCount).LastOrDefault(i => attacks[i % attacks.Count] == SkitterId, -1);
        var charge = random.Next(12);
        var biteLane = random.Next(3);
        var beats = new Beat[beatCount];
        for (var i = 0; i < beatCount; i++)
        {
            var attacker = i % attacks.Count;
            var bite = attacks[attacker] == MandiblesId;
            var wing = !grid && !bite && i == lastCharge;
            Cell[][] paths = bite ? [] : grid ? GridCharge(random, charge++, i == lastCharge) : RailCharge(charge++, wing);
            var danger = bite
                ? grid ? GridBite(random) : 1 << (biteLane++ % 3)
                : PathMask(paths, grid);
            beats[i] = new(attacker, bite, wing, 0.18f + i * cadence,
                bite && grid ? 0.50f : 0.45f, bite ? (grid ? 0.22f : 0.25f) : (finale ? 0.35f : 0.47f),
                danger, paths);
        }

        var last = beats[^1];
        return new(last.Start + last.Warning + last.Active + 0.22f, beats);
    }

    private static Cell[][] RailCharge(int index, bool wing)
    {
        var start = index % 2 == 0 ? -1 : 4;
        var end = 3 - start;
        var row = index % 3;
        if (wing)
        {
            var turn = start < 0 ? 2 : 1;
            var next = row == 0 || row == 1 && start < 0 ? row + 1 : row - 1;
            return [[new(start, row), new(turn, row), new(turn, next), new(start, next)]];
        }

        return index % 4 == 1
            ? [[new(start, 0), new(end, 0)], [new(end, 2), new(start, 2)]]
            : [[new(start, row), new(end, row)]];
    }

    private static Cell[][] GridCharge(Random random, int index, bool lastCharge)
    {
        var vertical = index % 2 == 0;
        var start = random.Next(2) == 0 ? -1 : 4;
        var end = 3 - start;
        var row = random.Next(4);
        Cell Orient(int x, int y) => vertical ? new(y, x) : new(x, y);

        if (lastCharge || index % 4 >= 2)
        {
            var first = random.Next(32);
            // Try each of the 16 turn points and both exits in seed order.
            for (var offset = 0; offset < 32; offset++)
            {
                var candidate = (first + offset) % 32;
                var x = candidate % 4;
                var y = candidate / 4 % 4;
                Cell[][] path = [[Orient(start, y), Orient(x, y), Orient(x, candidate < 16 ? -1 : 4)]];
                if (HasOneHopEscape(PathMask(path, true)))
                    return path;
            }
        }

        return [[Orient(start, row), Orient(end, row)]];
    }

    private static int GridBite(Random random)
    {
        if (random.Next(2) == 0)
        {
            var first = random.Next(9);
            for (var offset = 0; offset < 9; offset++)
            {
                var square = (first + offset) % 9;
                var mask = 0b0011_0011 << (square % 3 + 4 * (square / 3));
                if (HasOneHopEscape(mask))
                    return mask;
            }
        }

        // An inward-facing L always leaves a cardinal escape from each marked cell.
        var x = random.Next(1, 3);
        var y = random.Next(1, 3);
        var dx = random.Next(2) * 2 - 1;
        var dy = random.Next(2) * 2 - 1;
        return GridCell(x, y) | GridCell(x + dx, y) | GridCell(x, y + dy);
    }

    private static int PathMask(Cell[][] paths, bool grid)
    {
        var mask = 0;
        foreach (var path in paths)
        {
            for (var i = 1; i < path.Length; i++)
            {
                var from = path[i - 1];
                var to = path[i];
                for (var y = Math.Max(0, Math.Min(from.Y, to.Y)); y <= Math.Min(grid ? 3 : 2, Math.Max(from.Y, to.Y)); y++)
                {
                    if (!grid)
                        mask |= 1 << y;
                    else
                        for (var x = Math.Max(0, Math.Min(from.X, to.X)); x <= Math.Min(3, Math.Max(from.X, to.X)); x++)
                            mask |= GridCell(x, y);
                }
            }
        }
        return mask;
    }

    internal static int GridCell(int x, int y) => 1 << (y * 4 + x);

    internal static bool HasOneHopEscape(int danger)
    {
        var safe = ~danger & 0xffff;
        var reachable = safe | (safe << 4) | (safe >> 4) | ((safe & 0x7777) << 1) | ((safe & 0xeeee) >> 1);
        return (reachable & 0xffff) == 0xffff;
    }
}
