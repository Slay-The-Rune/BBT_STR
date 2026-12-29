using System.Numerics;

namespace BBT_STR.Combat.Patterns;

// A cut is irreversible. Union is idempotent and insensitive to packet order.
internal readonly record struct StoneCuts(ulong A, ulong B, ulong C, ulong D, ulong E)
{
    internal static StoneCuts Cell(int i) => i switch
    {
        >= 0 and < 64 => new(1UL << i, 0, 0, 0, 0),
        >= 64 and < 128 => new(0, 1UL << (i - 64), 0, 0, 0),
        >= 128 and < 192 => new(0, 0, 1UL << (i - 128), 0, 0),
        >= 192 and < 256 => new(0, 0, 0, 1UL << (i - 192), 0),
        >= 256 and < 289 => new(0, 0, 0, 0, 1UL << (i - 256)),
        _ => default
    };

    internal bool Has(int i) => (this & Cell(i)) != default;
    internal int Count => BitOperations.PopCount(A) + BitOperations.PopCount(B) + BitOperations.PopCount(C)
        + BitOperations.PopCount(D) + BitOperations.PopCount(E);
    public static StoneCuts operator |(StoneCuts x, StoneCuts y) => new(x.A | y.A, x.B | y.B, x.C | y.C, x.D | y.D, x.E | y.E);
    public static StoneCuts operator &(StoneCuts x, StoneCuts y) => new(x.A & y.A, x.B & y.B, x.C & y.C, x.D & y.D, x.E & y.E);
}

internal sealed class SculptureRules
{
    internal const int PatternId = 301;
    internal static int Tier(int previousAttacks) => Math.Clamp(previousAttacks / 2, 0, 3);
    internal static int Strikes(int tenths) => tenths switch { >= 750 => 0, >= 500 => 1, >= 150 => 2, _ => 3 };
    internal int Seconds { get; }
    internal bool ShowModelCursor { get; }
    internal int Side { get; }
    internal StoneCuts Block { get; }
    internal StoneCuts TargetCuts { get; }
    internal int[] Demo { get; }

    private static readonly int[] Start = [0, 4, 7, 9, 11], Duration = [24, 60, 81, 108];
    internal static int Count(int tier) => Start[tier + 1] - Start[tier];
    internal static int Pick(int tier, int previous, Random random)
    {
        int skip = previous - Start[tier], count = Count(tier);
        if (skip < 0 || skip >= count) return random.Next(count);
        int index = random.Next(count - 1);
        return index >= skip ? index + 1 : index;
    }

    internal int Design { get; }

    internal SculptureRules(int tier, int variant)
    {
        Seconds = Duration[tier];
        ShowModelCursor = tier == 0;
        Design = Start[tier] + variant;
        var rows = Designs[Design];
        Side = rows.Length;
        var demo = new List<int>();
        // Teach in strokes. Approach the next seam from the end of the last one.
        for (var y = 0; y < Side; y++)
        for (var x = 0; x < Side; x++)
        {
            var col = y % 2 == 0 ? x : Side - 1 - x;
            var i = y * Side + col;
            Block |= StoneCuts.Cell(i);
            if (rows[y][col] == '#') continue;
            TargetCuts |= StoneCuts.Cell(i);
            demo.Add(i);
        }
        Demo = demo.ToArray();
    }

    internal enum Fault { None, Body, Opening }
    internal readonly record struct Verdict(int Tenths, int Missed, int Excess, Fault Structure);

    internal Verdict Judge(StoneCuts cuts)
    {
        cuts &= Block;
        int wanted = TargetCuts.Count, keep = Side * Side - wanted;
        int right = (cuts & TargetCuts).Count, excess = cuts.Count - right;
        if (cuts == TargetCuts) return new(1000, 0, 0, Fault.None);
        if (right == 0 || excess == keep) return new(0, wanted - right, excess, Fault.None);

        // Compare each exposed side of each solid cell, including interior
        // edges. Matching the length of an edge in the wrong place earns no credit.
        int shared = 0, union = 0;
        for (int i = 0; i < Side * Side; i++)
        {
            uint expected = Edges(i, TargetCuts), actual = Edges(i, cuts);
            shared += BitOperations.PopCount(expected & actual);
            union += BitOperations.PopCount(expected | actual);
        }

        // Solid pieces may touch diagonally (e.g. the umbrella handle).
        // Openings use four neighbours so a diagonal gap cannot leak through.
        var fault = !PartsMatch(TargetCuts, cuts, holes: false) ? Fault.Body
            : !PartsMatch(TargetCuts, cuts, holes: true) ? Fault.Opening : Fault.None;

        // Keep the original cut/retention score, then weight it by the
        // contour overlap (25% base, 75% exact edges). Apply the structural
        // penalty at most once. Round only the final displayed percentage.
        long numerator = 1000L * right * (keep - excess) * (union + 3 * shared) * (fault == Fault.None ? 10 : 7);
        long denominator = 40L * wanted * keep * union;
        return new((int)((numerator + denominator / 2) / denominator), wanted - right, excess, fault);
    }

    private uint Edges(int i, StoneCuts holes)
    {
        if (holes.Has(i)) return 0;
        uint edges = 0;
        if (i % Side == 0 || holes.Has(i - 1)) edges |= 1;
        if (i % Side == Side - 1 || holes.Has(i + 1)) edges |= 2;
        if (i < Side || holes.Has(i - Side)) edges |= 4;
        if (i >= Side * (Side - 1) || holes.Has(i + Side)) edges |= 8;
        return edges;
    }

    // Each original piece or enclosed opening must still exist in one
    // piece, retain at least half its area and not merge with another one.
    private bool PartsMatch(StoneCuts target, StoneCuts cuts, bool holes)
    {
        var actual = Parts(cuts, holes);
        var used = new bool[actual.Count];
        foreach (var part in Parts(target, holes))
        {
            int found = -1;
            for (int j = 0; j < actual.Count; j++)
            {
                int overlap = (part & actual[j]).Count;
                if (overlap == 0) continue;
                if (found >= 0 || used[j] || overlap * 2 < part.Count) return false;
                found = j;
            }
            if (found < 0) return false;
            used[found] = true;
        }
        return true;
    }

    private List<StoneCuts> Parts(StoneCuts cuts, bool holes)
    {
        int count = Side * Side;
        var parts = new List<StoneCuts>();
        var visited = default(StoneCuts);
        Span<int> queue = stackalloc int[count];
        for (int start = 0; start < count; start++)
        {
            if (visited.Has(start) || cuts.Has(start) != holes) continue;
            var part = StoneCuts.Cell(start);
            visited |= part;
            queue[0] = start;
            bool outside = false;
            int tail = 1;
            for (int head = 0; head < tail; head++)
            {
                int x = queue[head] % Side, y = queue[head] / Side;
                if (x == 0 || y == 0 || x == Side - 1 || y == Side - 1) outside = true;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (holes && dx != 0 && dy != 0) continue;
                    if ((uint)(x + dx) >= Side || (uint)(y + dy) >= Side) continue;
                    int next = queue[head] + dx + dy * Side;
                    if (visited.Has(next) || cuts.Has(next) != holes) continue;
                    var cell = StoneCuts.Cell(next);
                    visited |= cell;
                    part |= cell;
                    queue[tail++] = next;
                }
            }
            if (!holes || !outside) parts.Add(part);
        }
        return parts;
    }

    private static readonly string[][] Designs =
    [
        // Equilateral triangle, square, circle, smile
        [
            "....#....",
            "....#....",
            "...###...",
            "...###...",
            "..#####..",
            "..#####..",
            ".#######.",
            "#########",
            "........."
        ],
        [
            ".........",
            ".#######.",
            ".#######.",
            ".#######.",
            ".#######.",
            ".#######.",
            ".#######.",
            ".#######.",
            "........."
        ],
        [
            "...###...",
            ".#######.",
            ".#######.",
            "#########",
            "#########",
            "#########",
            ".#######.",
            ".#######.",
            "...###..."
        ],
        [
            "...###...",
            ".#######.",
            ".##.#.##.",
            "###.#.###",
            "#########",
            "##.###.##",
            ".##...##.",
            ".#######.",
            "...###..."
        ],
        // Winged rune, umbrella, vase
        [
            "#....#....#",
            "###.###.###",
            ".###.#.###.",
            "..#######..",
            "....###....",
            ".###...###.",
            "..#..#..#..",
            "....###....",
            "...#####...",
            "...........",
            "..........."
        ],
        [
            ".....#.....",
            "...#####...",
            "..#######..",
            ".#########.",
            "###########",
            "#..#.#.#..#",
            ".....#.....",
            ".....#.....",
            ".....#..#..",
            ".....#..#..",
            "......##..."
        ],
        [
            "...#####...",
            "....###....",
            "....###....",
            "....###....",
            "...#####...",
            "..#######..",
            ".#########.",
            ".#########.",
            ".#########.",
            "..#######..",
            "...#####..."
        ],
        // Skull and crossbones, DIE
        [
            "....#####....",
            "...#######...",
            "..#########..",
            "..#..###..#..",
            "..#..###..#..",
            "..####.####..",
            "...#######...",
            "##..#.#.#..##",
            "###.......###",
            "..####.####..",
            ".....###.....",
            ".####...####.",
            "###.......###"
        ],
        [
            ".............",
            ".............",
            "###..###.####",
            "####..#..####",
            "#..#..#..#...",
            "#..#..#..#...",
            "#..#..#..###.",
            "#..#..#..#...",
            "#..#..#..#...",
            "####..#..####",
            "###..###.####",
            ".............",
            "............."
        ],
        // The sculptor's long, split bill in profile, ouroboros
        [
            ".............#...",
            "...........##..#.",
            ".........#####.#.",
            "........#########",
            "......#########..",
            ".....###########.",
            ".....##..######..",
            "....###..#####...",
            "...##########....",
            "..####...####....",
            "..###....###.....",
            ".###....###......",
            ".##....###.......",
            "##....###........",
            "#...####.........",
            "..####...........",
            ".###............."
        ],
        [
            "......#####......",
            "....#########....",
            "...###.....###...",
            "..###.......###..",
            ".###.........###.",
            ".##...........##.",
            "###...........###",
            "###...........###",
            "###...........###",
            "###...........###",
            ".###..........##.",
            ".#####.......###.",
            "..##.###...####..",
            "..######..####...",
            "...####.#####....",
            ".....#######.....",
            ".......##........"
        ]
    ];
}
