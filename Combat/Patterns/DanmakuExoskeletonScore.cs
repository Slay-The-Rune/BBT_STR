namespace BBT_STR.Combat.Patterns;

/// <summary>X is a fraction of the inner width, Y a rail index. Play the 30 Hz choreography at half speed.</summary>
internal sealed record DanmakuExoskeletonScore(int Scene, int CarryFrames, bool HasRig, int Duration, DanmakuExoskeletonScore.Beat[] Beats)
{
    internal const int SkitterId = 105;
    internal const int MandiblesId = 106;
    internal const float PlaybackRate = .5f;
    internal const float FramesPerSecond = 30f * PlaybackRate;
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
        int Start, int Warning, int Active, float Pivot = .5f, Gait RunStyle = Gait.Dash, int Shift = 0)
    {
        internal int Fire => Start + Warning;
        internal int End => Fire + Active;
        internal bool OnStage(float frame) => frame >= Start && frame < End + ExitFrames;
        internal int Facing => Mirror ? -1 : 1;
        internal float GripX => Mirror ? 1f - Pivot : Pivot;
        internal const float BrakeAt = 11, Restart = 16;
        internal const float Hang = 10, LetGo = 15, Land = 21;
        internal const float Hook = 9, Escape = 16, Settle = 23;
        internal const float Catch = Hang - 2;
        internal float Landing => (Action == Move.Snag ? Settle : Land) + Shift;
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
            var local = t - Shift;
            var (x, y) = Action switch
            {
                Move.Run when RunStyle == Gait.Dash =>
                    (-.08f + 1.16f * (u + .055f * MathF.Sin(2 * MathF.PI * u)), (float)Lane),
                Move.Run => (Traverse(t, BrakeAt, Restart, Pivot, RunStyle == Gait.Reverse), (float)Lane),
                Move.Drop => Drop(t, local),
                Move.Fly => (-.08f + 1.16f * u + (Pivot - .5f) * MathF.Sin(MathF.PI * u), Lane + Fly(local)),
                Move.Snag => (Traverse(t, Hook + Shift, Escape + Shift, Pivot), Lane + BreakFree(local)),
                _ => Bounce(t)
            };
            return new(Mirror ? 1f - x : x, y);
        }

        // Integral of a trapezoidal speed profile. Match the stopped foot at both
        // ends of a hold, without a one-frame change from full speed to zero.
        private static float Travel(float t, float duration, float rampIn, float rampOut)
        {
            if (t <= 0) return 0;
            if (t >= duration) return 1;
            var distance = duration - .5f * (rampIn + rampOut);
            if (t < rampIn) return t * t / (2 * rampIn * distance);
            if (t > duration - rampOut) return 1 - Square(duration - t) / (2 * rampOut * distance);
            return (t - .5f * rampIn) / distance;
        }

        private float Traverse(float t, float stop, float release, float pivot, bool reverse = false)
        {
            if (t < stop) return -.08f + (pivot + .08f) * Travel(t, stop, 0, 4);
            var exit = reverse ? -.08f : 1.08f;
            return pivot + (exit - pivot) * Travel(t - release, Active - release, 3, 0);
        }

        // Damped pendulum, released at the first turning point (zero angular speed).
        // Spine and the centre of mass use the same angle about the foot on the rail.
        internal static float Swing(float local)
        {
            const float decay = .2f;
            const float omega = MathF.PI / (LetGo - Catch);
            var age = Math.Clamp(local - Catch, 0, LetGo - Catch);
            return MathF.PI / 2 * (1 - MathF.Exp(-decay * age) *
                (MathF.Cos(omega * age) + decay / omega * MathF.Sin(omega * age)));
        }

        private (float X, float Y) Drop(float t, float local)
        {
            const float radius = .28f;
            const float horizontalRadius = radius * 56 / 142;
            if (local < Catch)
                return (-.08f + (Pivot - horizontalRadius + .08f) * Travel(t, Catch + Shift, 0, 3), Lane);
            var angle = Swing(local);
            var x = Pivot - horizontalRadius * MathF.Cos(angle);
            var y = radius * MathF.Sin(angle);
            if (local <= LetGo) return (x, Lane + y);
            x += (1.08f - x) * Travel(local - LetGo, Active - Shift - LetGo, 5, 0);
            const float fall = Land - LetGo;
            var gravity = 2 * (1 - y) / Square(fall);
            var down = local < Land ? y + gravity * Square(local - LetGo) / 2
                : 1 + Spring(t, gravity * fall);
            return (x, Lane + down);
        }

        // A powered climb followed by a ballistic coast. Solve the take-off speed
        // for a one-lane rise and a small downward speed when the feet touch.
        private const float TouchSpeed = .06f;
        private float Fly(float local)
        {
            if (local >= Land) return -1 + Spring(local + Shift, TouchSpeed);
            return Climb(local - 6, 1, 5, Land - 6);
        }

        private static float Climb(float t, float height, float lift, float duration)
        {
            var coast = duration - lift;
            var speed = (2 * height + TouchSpeed * coast) / duration;
            var rise = -.5f * speed / lift * Square(Math.Clamp(t, 0, lift));
            if (t <= lift) return rise;
            var age = t - lift;
            return rise - speed * age + .5f * (speed + TouchSpeed) / coast * Square(age);
        }

        private float BreakFree(float local)
        {
            if (local <= Escape)
            {
                var pull = Unit(local, Hook, Escape);
                return -.4f * Ease(pull) - .026f * Square(MathF.Sin(MathF.PI * pull)) * MathF.Sin(pull * MathF.Tau * 2);
            }
            if (local >= Settle) return -1 + Spring(local + Shift, TouchSpeed);
            // Apply the launch impulse over a short power stroke, not a velocity jump.
            return -.4f + Climb(local - Escape, .6f, 1.5f, Settle - Escape);
        }

        // Start with the incoming vertical velocity, then damp the shared rail/body
        // bounce to rest before this actor leaves the arena.
        private float Spring(float t, float speed)
        {
            var age = t - Landing;
            var fade = 1 - Ease(Unit(t, Landing, Active));
            return speed / 1.18f * MathF.Exp(-.64f * age) * MathF.Sin(1.18f * age) * fade;
        }

        // The seeded direction determines the return leg. Reach the wall
        // exactly once, then leave diagonally through the last upper contact.
        private (float X, float Y) Bounce(float f)
        {
            const float step = .34f;
            const float wall = .94f;
            const float vx = step / BounceInterval;
            if (f < FirstBounce)
            {
                var t = f / FirstBounce;
                var dx = Pivot - .5f;
                var approach = .5f + dx * t + (dx - vx * FirstBounce) * t * t * (1 - t);
                return (approach, LaunchY + (2f - LaunchY) * Travel(f, FirstBounce, 0, 2));
            }
            if (f >= LastBounce)
            {
                var last = 2 * wall - Pivot - 3 * step;
                var t = (f - LastBounce) / (SlingFrames - LastBounce);
                var drift = vx * (SlingFrames - LastBounce);
                return (last - drift * t - (last + .12f - drift) * t * t, -1.08f * t * t);
            }

            var hops = (f - FirstBounce) / BounceInterval;
            var hop = (int)hops;
            var p = Travel((hops - hop) * BounceInterval, BounceInterval, 2, 2);
            var d = MathF.Abs(wall - Pivot - step * hops);
            if (d < .04f) d *= EaseSlope(d / .04f);
            var height = (hop & 1) == 0 ? 1f - p : p;
            // A little hang time near the upper strand, faster at the bottom.
            return (wall - d, 2f * (.48f * height + .52f * height * height));
        }

        private static float EaseSlope(float t) => t * (2 - t);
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
                carry == 0 ? 20 : carry + 2, ChargeFrames, SlingFrames, random.Next(58, 75) * .01f));

        var count = survivors switch { 1 => 3, 2 => 4, _ => 6 };
        var cadence = 29 - (difficulty > 0 ? 1 : 0);
        var warning = difficulty > 0 ? 14 : 16;
        var active = survivors == 1 ? 26 : 28;
        var mirrored = random.Next(2) == 0;
        var previousLane = -1;
        var repeats = 0;
        var start = sling ? (survivors == 2 ? 8 : 5) : 4;
        for (var i = 0; i < count - (sling ? 1 : 0); i++)
        {
            var actor = i % ordinary + (sling ? 1 : 0);
            if (i > 0 && i % ordinary == 0) random.Shuffle(deck.AsSpan(0, ordinary));
            var action = deck[i % ordinary];
            // Save a solo snag for the payoff. The two approach runs do not add hit budgets.
            if (survivors == 1 && scene == MandiblesId)
                action = i == count - 1 ? Move.Snag : Move.Run;
            var minLane = action is Move.Fly or Move.Snag ? 1 : 0;
            var laneCount = action == Move.Run ? 3 : 2;
            var lane = minLane + random.Next(laneCount);
            // Both moving actions have only two legal origin rows. A hard ban
            // on repeats used to force an alternating route after the first roll.
            if (lane == previousLane && (repeats == 2 || random.Next(2) == 0))
                lane = minLane + (lane - minLane + random.Next(1, laneCount)) % laneCount;
            repeats = lane == previousLane ? repeats + 1 : 1;
            previousLane = lane;

            var shift = action == Move.Run ? 0 : random.Next(-2, 3);
            // Allow more travel before a late switch. This keeps the exit leg
            // from having to make up the whole width after a long hang.
            var pivot = (random.Next(35, 66) + 3 * shift) * .01f;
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
            beats.Add(new(actor, actor % attacks, action, mirrored, lane, start, warning, active, pivot, gait, shift));
            start += cadence + (sling ? 4 : 0);
            if (gait != Gait.Reverse) mirrored = !mirrored;
        }
        return new(scene, carry, hasRig, beats.Max(b => b.End) + ExitFrames, beats.ToArray());
    }
}
