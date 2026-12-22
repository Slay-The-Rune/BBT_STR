namespace BBT_STR.Combat.Patterns;

/// <summary>One score per opened box. X is a fraction of the inner width, Y a rail index, time in 30 Hz frames.</summary>
internal sealed record DanmakuExoskeletonScore(int Scene, int CarryFrames, bool HasRig, int Duration, DanmakuExoskeletonScore.Beat[] Beats)
{
    internal const int SkitterId = 105;
    internal const int MandiblesId = 106;
    internal const int SlingFrames = 96;
    internal const int ChargeFrames = 24;
    internal const int FullCarry = 52;
    private const int QuickCarry = 20;

    // Owned by one combat, never advanced by a buff-only turn or a console preview.
    internal sealed class Sequence
    {
        private int _played;
        private int _previous;
        private int _streak;
        private bool _ready;

        internal DanmakuExoskeletonScore Next(int difficulty, int survivors, int attacks, int seed)
        {
            var scene = _played switch
            {
                0 => SkitterId,
                1 => MandiblesId,
                _ when _streak == 2 => _previous == SkitterId ? MandiblesId : SkitterId,
                _ => new Random(seed ^ 0x50c71).Next(2) == 0 ? SkitterId : MandiblesId,
            };
            var score = Create(scene, difficulty, survivors, attacks, seed, _ready);
            _ready = score.HasRig;
            _streak = scene == _previous ? _streak + 1 : 1;
            _previous = scene;
            _played++;
            return score;
        }
    }

    internal enum Move { Run, Drop, Fly, Snag, Sling }
    internal readonly record struct Point(float X, float Y);
    internal readonly record struct Beat(int Actor, int Owner, Move Action, bool Mirror, int Lane,
        int Start, int Warning, int Active)
    {
        internal int Fire => Start + Warning;
        internal int End => Fire + Active;
        internal int Destination => Action switch
        {
            Move.Drop => Lane + 1,
            Move.Fly or Move.Snag => Lane - 1,
            _ => Lane
        };

        // Rendering, hazard and preview all sample the same continuous path.
        internal Point At(float elapsed)
        {
            var u = Math.Clamp(elapsed / Active, 0f, 1f);
            var (x, y) = Action switch
            {
                Move.Run => (-0.08f + 1.16f * (u + 0.075f * MathF.Sin(2 * MathF.PI * u)), (float)Lane),
                Move.Drop => (Traverse(u, .40f, .62f), Lane + Square(Unit(u, .40f, .67f))),
                Move.Fly => (-.08f + 1.16f * u, Lane - Ease(Unit(u, .24f, .76f))),
                Move.Snag => (Traverse(u, .34f, .61f), Lane - Snag(u)),
                _ => Bounce(Math.Clamp(elapsed, 0f, SlingFrames))
            };
            return new(Mirror ? 1f - x : x, y);
        }

        private static float Traverse(float t, float a, float b) =>
            t < a ? -.08f + .53f * t / a : t <= b ? .45f : .45f + .63f * (t - b) / (1 - b);

        private static float Snag(float u)
        {
            if (u < .34f) return 0f;
            if (u < .61f) return .24f * Ease(Unit(u, .34f, .61f));
            var v = Unit(u, .61f, .81f);
            return .24f + .76f * (1f - Square(1f - v));
        }

        // Four rail contacts at frames 12, 36, 60 and 84. Fold X once at the side wall.
        private static (float X, float Y) Bounce(float f)
        {
            if (f < 12f)
            {
                var t = f / 12f;
                return (.5f + .16f * t, -1.26f + 3.26f * t);
            }
            if (f >= 84f)
            {
                var t = (f - 84f) / 12f;
                return (.2f - .32f * t, -1.08f * t);
            }

            var hops = (f - 12f) / 24f;
            var hop = (int)hops;
            var p = hops - hop;
            var x = .66f + .34f * hops;
            var curve = .55f * p * (1f - p);
            return (.94f - MathF.Abs(.94f - x), 2f * ((hop & 1) == 0 ? 1f - p - curve : p - curve));
        }

        private static float Unit(float t, float start, float end) => Math.Clamp((t - start) / (end - start), 0f, 1f);
        private static float Ease(float t) => t * t * (3 - 2 * t);
        private static float Square(float t) => t * t;
    }

    internal static DanmakuExoskeletonScore Create(int scene, int difficulty, int survivors, int attacks,
        int seed, bool rigReady)
    {
        if (survivors is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(survivors));
        if (attacks < 1 || attacks > survivors)
            throw new ArgumentOutOfRangeException(nameof(attacks));
        if (scene is not (SkitterId or MandiblesId))
            throw new ArgumentOutOfRangeException(nameof(scene));

        var random = new Random(seed);
        var sling = scene == MandiblesId && survivors >= 2;
        var carry = rigReady ? 0 : sling ? QuickCarry : survivors >= 3 ? FullCarry : 0;
        var hasRig = survivors >= 2 && (rigReady || carry != 0);
        var ordinary = survivors - (sling ? 1 : 0);
        Move[] deck = [Move.Run, Move.Drop, Move.Fly, Move.Snag];
        random.Shuffle(deck.AsSpan());
        // Show the snag when the prop first arrives.
        if (carry == FullCarry && Array.IndexOf(deck, Move.Snag) >= ordinary)
            deck[ordinary - 1] = Move.Snag;

        var beats = new List<Beat>(6);
        if (sling)
            beats.Add(new(0, 0, Move.Sling, random.Next(2) == 1, 0,
                carry + (survivors >= 3 ? 20 : 2), ChargeFrames, SlingFrames));

        var count = survivors switch { 1 => 3, 2 => 4, _ => 6 };
        var cadence = (survivors == 1 ? 27 : 29) - (difficulty > 0 ? 1 : 0);
        var warning = difficulty > 0 ? 14 : 16;
        var active = survivors == 1 ? 22 : 24;
        var mirrored = random.Next(2) == 0;
        var row = random.Next(3);
        for (var i = 0; i < count - (sling ? 1 : 0); i++)
        {
            var actor = i % ordinary + (sling ? 1 : 0);
            var action = deck[i % ordinary];
            // Save a solo snag for the payoff. The two approach runs do not add hit budgets.
            if (survivors == 1 && scene == MandiblesId)
                action = i == count - 1 ? Move.Snag : Move.Run;
            var lane = action switch
            {
                Move.Drop => row % 2,
                Move.Fly or Move.Snag => 1 + row % 2,
                _ => row
            };
            var start = sling
                ? (survivors == 2 ? 8 + i * (cadence + 11) : 5 + i * (cadence + 4))
                : 4 + i * cadence;
            // Actors determine the choreography, attacks determine the independent hit budgets.
            beats.Add(new(actor, actor % attacks, action, mirrored, lane, start, warning, active));
            row = (row + 1 + random.Next(2)) % 3;
            mirrored = !mirrored;
        }
        return new(scene, carry, hasRig, beats.Max(b => b.End) + 6, beats.ToArray());
    }
}
