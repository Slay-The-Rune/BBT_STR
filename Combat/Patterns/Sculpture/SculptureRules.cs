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
    internal int Side { get; }
    internal StoneCuts Block { get; }
    internal StoneCuts TargetCuts { get; }
    internal int[] Demo { get; }

    private static readonly int[] Start = [0, 4, 7, 9, 11], Duration = [21, 36, 51, 75];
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

    // Cutting all the stone and leaving it untouched both score zero.
    // Round exactly once so the displayed tenth and the verdict always agree.
    internal int Score(StoneCuts cuts)
    {
        int wanted = TargetCuts.Count, keep = Side * Side - wanted;
        int carved = (cuts & TargetCuts).Count, lost = (cuts & Block).Count - carved;
        return (1000 * carved * (keep - lost) + wanted * keep / 2) / (wanted * keep);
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
