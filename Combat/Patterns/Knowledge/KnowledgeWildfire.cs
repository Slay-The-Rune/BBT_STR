using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Six showers of loose type. The glass moves in the room. A SOUL
/// moves in the glass. Only the letters have momentum in room coordinates.</summary>
internal sealed class KnowledgeWildfire
{
    internal const int Width = 164, Height = 494, Waves = 6, Rate = 120;
    // Ease off the last two hands, when the glass is already crowded.
    internal static int BatchSize(int wave) => wave < 4 ? 10 : 9;
    internal static readonly int Count = Enumerable.Range(0, Waves).Sum(BatchSize);
    internal const float Stop = 14.32f, End = 16.2f;
    private const double Gravity = 805, Step = 1d / Rate;
    internal const int Warm = 43;
    internal static float Beat(int i) => 2.24f + i * (20f / 11);
    internal static Vector2 Socket(int i) => i switch
    {
        0 => new(-82, 206), 1 => new(82, -206), 2 => new(82, 0),
        3 => new(82, 206), 4 => new(-82, -206), 5 => new(-82, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(i))
    };

    private readonly record struct Pose(double X, double Y, double Angle, double C, double S);
    private static readonly double[] Tilts = [.334, -.323, .382, -.318, .416, -.39];
    private static readonly Pose[] Poses = BuildPoses();
    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Sample one motion for the hands, the visible frame and the moving walls.
    // A short ballistic fall gives nearly zero apparent gravity. Catching the
    // weight and throwing it up again produces the second, much heavier impact.
    private static Pose[] BuildPoses()
    {
        var poses = new Pose[(int)(End * Rate) + 2];
        for (int tick = 0; tick < poses.Length; tick++)
        {
            double time = tick * Step, x = 0, y = 0, angle = -.218;
            for (int i = 0; i < Waves; i++)
            {
                double u = time - Beat(i);
                if (u < -.49) break;
                int sign = Math.Sign(Tilts[i]);
                double strength = i == Waves - 1 ? 1.12 : 1;
                angle -= sign * .061 * Ease((u + .45) / .39);
                angle += (Tilts[i] - (i == 0 ? -.218 : Tilts[i - 1]) + .061 * sign) * Ease((u + .045) / .46);
                if (u > .415) angle += sign * .068 * Math.Sin((u - .415) * 21) * Math.Exp(-5.4 * (u - .415));
                x += sign * strength * (23 * Ease((u + .17) / .235) - 42 * Ease((u - .065) / .31) + 19 * Ease((u - .375) / .47));
                double high = -31 * strength, fall = .38 * strength, dt = u + .10;
                const double brake = .13;
                double low = high + Gravity * fall * (fall + brake) / 2;
                double remaining = fall + brake - dt;
                if (dt < 0) y += high * Ease((u + .49) / .39);
                else if (dt < fall) y += high + Gravity * dt * dt / 2;
                else if (remaining > 0) y += low - Gravity * fall / brake * remaining * remaining / 2;
                else y += low * (1 - Ease(-remaining / .54));
                if (u is > .63 and < 1.38)
                {
                    double phase = Math.PI * (u - .63) / .75, s = Math.Sin(phase);
                    y -= 115 * s * s * s * s;
                    x += sign * 19 * Math.Sin(2 * phase) * s * s;
                    angle += sign * .108 * s * s * s;
                }
            }
            double settle = Ease((time - 13.07) / .59);
            angle *= 1 - settle;
            y -= 29 * Math.Sin(settle * Math.PI);
            poses[tick] = new Pose(Math.Round(x, 6), Math.Round(y, 6), Math.Round(angle, 8),
                Math.Round(Math.Cos(angle), 9), Math.Round(Math.Sin(angle), 9));
        }
        return poses;
    }

    private static Pose At(float time) => Poses[Math.Clamp((int)(time * Rate + .0001f), 0, Poses.Length - 1)];
    internal static float Angle(float t) => (float)At(t).Angle;
    internal static Vector2 Offset(float t)
    {
        var f = At(t);
        return new((float)f.X, (float)f.Y);
    }

    internal sealed class Letter(int id, int wave, int index)
    {
        internal readonly int Id = id;
        // Reserve five bits for the slot within one hand. Removing a glyph
        // must not re-seed the trajectories from all subsequent wrists.
        internal readonly int Emission = (wave << 5) | index;
        internal readonly int Wave = wave;
        internal readonly bool Wick = index == BatchSize(wave) - 1;
        // Keep the last letter on the same beat as the original twelve-letter spray.
        internal readonly int Start = (int)Math.Ceiling((Beat(wave) + .06 + .308 * index / (BatchSize(wave) - 1)) * Rate);
        internal readonly double Size = index switch
        {
            1 => 15.4,
            7 when BatchSize(wave) == 10 => 15.4,
            3 => 12.4,
            _ => index == BatchSize(wave) - 1 ? 12.4 : 10.9
        };
        internal int Lit = int.MaxValue, Source = -1, Impact = -1000;
        internal Vector2 Origin, Rebound;
        internal float Spin;
        internal bool Dangerous;
        internal Vector2 Position => new((float)X, (float)Y);
        internal float Core => (float)Size * .65f;
        internal double X, Y, VX, VY, U, V, Radius, Turn;
    }

    internal readonly Letter[] Letters = new Letter[Count];

    internal KnowledgeWildfire()
    {
        int id = 0;
        for (int wave = 0; wave < Waves; wave++)
        for (int index = 0; index < BatchSize(wave); index++, id++)
            Letters[id] = new Letter(id, wave, index);
    }

    internal int Born { get; private set; }
    internal int Ignited { get; private set; }
    internal int Active { get; private set; }
    internal int Tick { get; private set; }
    private float _renderTime;
    private Vector2 _previous;

    // The setup is a fixed score. Field order, room RNG, player count and input
    // must not change the sequence in which neighbouring glyphs catch fire.
    private static double Seed(int id, int lane)
    {
        uint x = (uint)(id * 17 + lane + 1);
        x = unchecked((x ^ (x >> 16)) * 0x7feb352d);
        x = unchecked((x ^ (x >> 15)) * 0x846ca68b);
        return (x & 65535) / 65536d;
    }

    private static void Erupt(Letter l, Pose frame, double dx, double dy)
    {
        var socket = Socket(l.Wave);
        double off = Seed(l.Emission, 0), speed = Seed(l.Emission, 1);
        l.X = Math.Sign(socket.X) * (Width / 2 - l.Size - 1);
        l.Y = socket.Y + 54 * (off - .5);
        double vx = -Math.Sign(socket.X) * (115 + 215 * speed);
        double vy = socket.Y switch
        {
            > 0 => -415 - 340 * off,
            < 0 => 72 + 195 * off,
            _ => -568 + 814 * off
        };
        l.VX = frame.C * vx - frame.S * vy + dx * .41;
        l.VY = frame.S * vx + frame.C * vy + dy * .34;
        l.Turn = (speed - .5) * 16;
        l.Spin = (float)((off - .5) * 2.5);
        if (l.Wick) l.Lit = (int)Math.Ceiling((Beat(l.Wave) + .565) * Rate);
    }

    private static void Kindle(Letter a, Letter b, int tick)
    {
        if (a.Lit > b.Lit) (a, b) = (b, a);
        if (b.Wick || b.Lit != int.MaxValue || a.Lit > tick - 19) return;
        // Briefly shield a new spray from the burning pile so that its last
        // character visibly lights first even on a crowded sixth beat.
        if (a.Wave != b.Wave && tick < (Beat(b.Wave) + 1.04 + .39 * Seed(b.Emission, 2)) * Rate) return;
        b.Lit = tick + 13;
        b.Source = a.Id;
        b.Origin = a.Position;
    }

    private static void Touch(Letter a, Letter b, int tick, bool ignite)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, r = a.Radius + b.Radius;
        if (Math.Abs(dx) > r + 6 || Math.Abs(dy) > r + 6) return;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (ignite && d < r + 5) Kindle(a, b, tick);
        if (d >= r) return;
        if (d < .00001) { dx = .00001; dy = 0; d = dx; }
        double nx = dx / d, ny = dy / d;
        double share = b.Size * b.Size / (a.Size * a.Size + b.Size * b.Size);
        double push = (r - d) * .91;
        a.X -= nx * push * share; a.Y -= ny * push * share;
        b.X += nx * push * (1 - share); b.Y += ny * push * (1 - share);
        double relative = (b.U - a.U) * nx + (b.V - a.V) * ny;
        if (relative >= 0) return;
        double impulse = -relative * (relative < -64 ? 1.50 : 1.04);
        a.U -= impulse * nx * share; a.V -= impulse * ny * share;
        b.U += impulse * nx * (1 - share); b.V += impulse * ny * (1 - share);
        double shear = Math.Clamp(((b.V - a.V) * nx - (b.U - a.U) * ny) * .003, -1.9, 1.9);
        a.Turn += shear; b.Turn += shear;
    }

    private static void Wall(Letter l, int tick, bool vertical)
    {
        ref double p = ref (vertical ? ref l.Y : ref l.X);
        ref double speed = ref (vertical ? ref l.V : ref l.U);
        ref double slide = ref (vertical ? ref l.U : ref l.V);
        double limit = (vertical ? Height : Width) * .5 - l.Radius;
        if (Math.Abs(p) <= limit) return;
        int side = Math.Sign(p);
        p = side * limit;
        double force = side * speed;
        if (force <= 0) return;
        if (force > 168 && l.Lit <= tick)
        {
            l.Impact = tick;
            l.Rebound = l.Position;
        }
        speed *= force > 39 ? -.57 : 0;
        slide *= force > 92 ? .92 : .961;
        l.Turn += .15 * (side * slide * (vertical ? 1 : -1) / l.Size - l.Turn);
    }

    private void Simulate(int tick)
    {
        var prev = Poses[tick - 1];
        var f = Poses[tick];
        double dx = (f.X - prev.X) * Rate, dy = (f.Y - prev.Y) * Rate, omega = (f.Angle - prev.Angle) * Rate;
        while (Born < Letters.Length && Letters[Born].Start <= tick) Erupt(Letters[Born++], f, dx, dy);
        for (int i = 0; i < Born; i++)
        {
            var l = Letters[i];
            // Integrate in the room. Resolve impacts in the instantaneous
            // rest frame of the rotating wall, including its angular velocity.
            l.VY += Gravity * Step;
            double x = prev.X + prev.C * l.X - prev.S * l.Y + l.VX * Step - f.X;
            double y = prev.Y + prev.S * l.X + prev.C * l.Y + l.VY * Step - f.Y;
            l.X = x * f.C + y * f.S; l.Y = y * f.C - x * f.S;
            l.U = (l.VX - dx) * f.C + (l.VY - dy) * f.S + omega * l.Y;
            l.V = (l.VY - dy) * f.C - (l.VX - dx) * f.S - omega * l.X;
            l.Radius = l.Size * (.36 + .64 * Ease((tick - l.Start) / 17d));
        }
        for (int pass = 0; pass < 3; pass++)
        for (int i = 0; i < Born; i++)
        {
            var l = Letters[i];
            for (int j = i + 1; j < Born; j++) Touch(l, Letters[j], tick, pass == 0);
            Wall(l, tick, false);
            Wall(l, tick, true);
        }
        Active = 0;
        for (int i = 0; i < Born; i++)
        {
            var l = Letters[i];
            double u = l.U - omega * l.Y, v = l.V + omega * l.X;
            l.VX = (dx + u * f.C - v * f.S) * .9994;
            l.VY = (dy + u * f.S + v * f.C) * .9994;
            var speed2 = l.VX * l.VX + l.VY * l.VY;
            if (speed2 > 840 * 840)
            {
                double scale = 840 / Math.Sqrt(speed2);
                l.VX *= scale; l.VY *= scale;
            }
            l.X = Math.Round(l.X, 4); l.Y = Math.Round(l.Y, 4);
            l.VX = Math.Round(l.VX, 4); l.VY = Math.Round(l.VY, 4);
            l.Turn = Math.Clamp(l.Turn * .987, -13, 13);
            l.Spin += (float)((l.Turn - omega) * Step);
            if (tick == l.Lit) Ignited++;
            l.Dangerous = l.Lit <= tick - Warm && tick < (int)(Stop * Rate);
            if (l.Dangerous) Active++;
        }
    }

    internal bool Advance(float time, Vector2 heart, Vector2 half)
    {
        if (time <= _renderTime) return false;
        int goal = Math.Min(Poses.Length - 1, (int)(time * Rate + .0001f));
        bool hit = false;
        while (Tick < goal)
        {
            Simulate(++Tick);
            if (Active == 0 || hit) continue;
            float t = Math.Clamp((Tick / (float)Rate - _renderTime) / (time - _renderTime), 0, 1);
            var p = _previous.Lerp(heart, t);
            for (int i = 0; i < Born; i++)
            {
                var l = Letters[i];
                if (!l.Dangerous) continue;
                var offset = (l.Position - p).Abs() - half;
                float x = Math.Max(0, offset.X), y = Math.Max(0, offset.Y);
                if (x * x + y * y <= l.Core * l.Core) { hit = true; break; }
            }
        }
        _renderTime = time;
        _previous = heart;
        return hit;
    }
}
