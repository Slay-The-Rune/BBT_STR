namespace BBT_STR.Combat.Patterns;

/// <summary>One score per opened box. X is a fraction of the inner width, Y a rail index, time in 30 Hz frames.</summary>
internal sealed record DanmakuExoskeletonScore(int Scene, int CarryFrames, bool HasRig, int Duration, DanmakuExoskeletonScore.Beat[] Beats)
{
    internal const int SkitterId = 105;
    internal const int MandiblesId = 106;
    internal const int SlingFrames = 96;
    internal const int ChargeFrames = 24;
    internal const int Fetch = 22, SetDown = Fetch + 40, Pluck = SetDown + 9;
    internal const int FullCarry = Pluck + 9;
    internal const int QuickCarry = 34;
    internal const int ExitFrames = 7;
    internal const int FirstBounce = 12;
    internal const int BounceInterval = 24;
    internal const int LastBounce = 84;
    internal const float RigY = -1.12f;
    internal const float LaunchY = -1.45f;
    internal const int Arrival = 16, Retreat = 16;
    internal int ActorCount { get; } = Beats.Max(b => b.Actor) + 1;
    internal int Carrier => CarryFrames == FullCarry ? ActorCount - 1 : 0;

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
    internal enum Gait { Dash, Brake, Reverse }
    internal readonly record struct Point(float X, float Y);
    internal readonly record struct Beat(int Actor, int Owner, Move Action, bool Mirror, int Lane,
        int Start, int Warning, int Active, float Pivot = .5f, Gait RunStyle = Gait.Dash)
    {
        internal int Fire => Start + Warning;
        internal int End => Fire + Active;
        internal bool OnStage(float frame) => frame >= Start && frame < End + ExitFrames;
        internal int Facing => Mirror ? -1 : 1;
        internal float GripX => Mirror ? 1f - Pivot : Pivot;
        internal const float BrakeAt = 11, Restart = 16;
        internal const float Hang = 10, LetGo = 15, Land = 21;
        internal const float Hook = 9, Escape = 16, Settle = 23;
        internal int Destination => Action switch
        {
            Move.Drop => Lane + 1,
            Move.Fly or Move.Snag => Lane - 1,
            _ => Lane
        };

        // Rendering, hazard and preview all sample the same continuous path.
        internal Point At(float elapsed)
        {
            var t = Math.Clamp(elapsed, 0f, Active);
            var u = t / Active;
            var (x, y) = Action switch
            {
                Move.Run when RunStyle == Gait.Dash =>
                    (-.08f + 1.16f * (u + .055f * MathF.Sin(2 * MathF.PI * u)), (float)Lane),
                Move.Run => (Traverse(t, BrakeAt, Restart, RunStyle == Gait.Reverse), (float)Lane),
                Move.Drop => (Traverse(t, Hang, LetGo + 2), Lane + Fall(t)),
                Move.Fly => (-.08f + 1.16f * u, Lane - Ease(Unit(t, 6, Land))),
                Move.Snag => (Traverse(t, Hook, Escape), Lane - BreakFree(t)),
                _ => Bounce(t)
            };
            return new(Mirror ? 1f - x : x, y);
        }

        private float Traverse(float t, float stop, float release, bool reverse = false)
        {
            if (t < stop) return -.08f + (Pivot + .08f) * t / stop;
            var exit = reverse ? -.08f : 1.08f;
            return Pivot + (exit - Pivot) * Unit(t, release, Active);
        }

        private static float Fall(float t)
        {
            // Swing below the thread, hang by the two hind legs, then accelerate down.
            if (t <= LetGo) return .28f * Ease(Unit(t, Hang - 2, Hang + 2));
            if (t <= Land) return .28f + .72f * Square(Unit(t, LetGo, Land));
            return 1f + .06f * MathF.Sin(MathF.PI * Unit(t, Land, Land + 3));
        }

        private static float BreakFree(float t)
        {
            if (t <= Escape)
            {
                var pull = Unit(t, Hook, Escape);
                return .4f * Ease(pull) + .028f * MathF.Sin(pull * MathF.Tau * 2);
            }
            return 1f - .6f * Square(1f - Unit(t, Escape, Settle));
        }

        // The seeded direction determines the return leg. Reach the wall
        // exactly once, then leave diagonally through the last upper contact.
        private static (float X, float Y) Bounce(float f)
        {
            if (f < FirstBounce)
            {
                var t = f / FirstBounce;
                return (.5f + .16f * t, LaunchY + (2f - LaunchY) * t);
            }
            if (f >= LastBounce)
            {
                var t = (f - LastBounce) / (SlingFrames - LastBounce);
                return (.2f - .32f * t, -1.08f * (.55f * t + .45f * t * t));
            }

            var hops = (f - FirstBounce) / BounceInterval;
            var hop = (int)hops;
            var p = hops - hop;
            var x = .66f + .34f * hops;
            var height = (hop & 1) == 0 ? 1f - p : p;
            // A little hang time near the upper strand, faster at the bottom.
            return (.94f - MathF.Abs(.94f - x), 2f * (.48f * height + .52f * height * height));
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
        if (carry == FullCarry)
        {
            var snag = Array.IndexOf(deck, Move.Snag);
            (deck[1], deck[snag]) = (deck[snag], deck[1]);
        }

        var beats = new List<Beat>(6);
        if (sling)
            beats.Add(new(0, 0, Move.Sling, random.Next(2) == 1, 0,
                carry == 0 ? 20 : carry + 2, ChargeFrames, SlingFrames));

        var count = survivors switch { 1 => 3, 2 => 4, _ => 6 };
        var cadence = 29 - (difficulty > 0 ? 1 : 0);
        var warning = difficulty > 0 ? 14 : 16;
        var active = survivors == 1 ? 26 : 28;
        var mirrored = random.Next(2) == 0;
        var previousLane = -1;
        var start = sling ? (survivors == 2 ? 8 : 5) : 4;
        for (var i = 0; i < count - (sling ? 1 : 0); i++)
        {
            var actor = i % ordinary + (sling ? 1 : 0);
            var action = deck[i % ordinary];
            // Save a solo snag for the payoff. The two approach runs do not add hit budgets.
            if (survivors == 1 && scene == MandiblesId)
                action = i == count - 1 ? Move.Snag : Move.Run;
            var minLane = action is Move.Fly or Move.Snag ? 1 : 0;
            var laneCount = action == Move.Run ? 3 : 2;
            var lane = minLane + random.Next(laneCount);
            if (lane == previousLane)
                lane = minLane + (lane - minLane + 1) % laneCount;
            previousLane = lane;

            var pivot = random.Next(42, 59) * .01f;
            var gait = action == Move.Run ? (Gait)random.Next(3) : Gait.Dash;
            if (survivors == 1 && scene == MandiblesId && action == Move.Run)
                gait = i == 0 ? Gait.Dash : Gait.Brake;
            // Reserve the whole carry, exit and next wind-up for the same body.
            // This also keeps the solo and two-survivor variants from skipping a tell.
            if (carry == FullCarry && actor == survivors - 1)
                start = Math.Max(start, FullCarry);
            if (i >= ordinary)
            {
                var last = beats[^ordinary];
                start = Math.Max(start, last.End + ExitFrames);
                mirrored = last.RunStyle == Gait.Reverse ? last.Mirror : !last.Mirror;
            }
            // Actors determine the choreography, attacks determine the independent hit budgets.
            beats.Add(new(actor, actor % attacks, action, mirrored, lane, start, warning, active, pivot, gait));
            start += cadence + (sling ? 4 : 0);
            if (gait != Gait.Reverse) mirrored = !mirrored;
        }
        return new(scene, carry, hasRig, beats.Max(b => b.End) + ExitFrames, beats.ToArray());
    }
}
