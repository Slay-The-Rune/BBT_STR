using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Local field coordinates, with zero at the centre of the 336 px play area.
/// A fixed opening determines the warning, bead trajectories and subsequent beam.</summary>
internal sealed class KnowledgeVespers
{
    internal const float Halo = 248, RayLife = .14f, RayHalfWidth = 7.5f;
    internal const float LastCrossing = 13.76f, Clear = LastCrossing + .14f, End = LastCrossing + .90f;
    internal const int WaveCount = 10, WheelCount = 3, BeamCount = 7;
    internal const int WheelBase = WaveCount, BeamBase = WheelBase + WheelCount;
    internal const int Groups = BeamBase + BeamCount;
    internal const float GuideRadius = 29, FillTime = .04f, FadeIn = .095f;
    internal const float Bloom = .21f, Speed = 384, WheelFlight = .84f, Stagger = .13f;

    internal enum Gate { Left, Right, Top, Bottom, Both, Iris }
    internal readonly record struct Guide(float Crossing, Vector2 Center, Gate From, float Width, int Echo, bool Paired = false)
    {
        internal bool Horizontal => From is Gate.Top or Gate.Bottom;
        internal bool Beam => From is not (Gate.Iris or Gate.Both);
        internal float Show => Crossing - (From == Gate.Iris ? .95f : From == Gate.Both ? 1.01f : 1.16f);
        internal float Release => Crossing + (Paired ? Stagger : 0) + .09f;
        internal float Fire => Crossing + (Paired ? .96f : .80f);
        internal bool Firing(float now) => Beam && now >= Fire && now < Fire + RayLife;
    }

    internal static readonly Guide[] Guides = [
        new(1.16f, Vector2.Zero, Gate.Left, 94, -1),
        new(2.52f, new(-64, -52), Gate.Left, 88, -1),
        new(3.88f, new(4, 38), Gate.Left, 82, -1),
        new(5.24f, new(-60, -31), Gate.Top, 82, 0),
        new(6.60f, new(8, 40), Gate.Left, 82, 4),
        new(7.96f, new(82, -18), Gate.Top, 86, 1, true),
        new(9.32f, new(0, 62), Gate.Bottom, 86, 5, true),
        new(10.62f, new(-88, 0), Gate.Iris, 90, 2),
        new(11.62f, new(-50, -72), Gate.Iris, 90, 2),
        new(12.62f, new(36, -80), Gate.Iris, 90, 3),
        new(LastCrossing, new(80, 0), Gate.Both, 88, 3)
    ];

    // A hollow preview may appear before the previous wave clears this
    // position. Close it only once the entire disc fits a moving SOUL.
    internal static float OpenAt(int index)
    {
        var next = Guides[index];
        if (index == 0) return next.Show;
        var last = Guides[index - 1];
        const float space = GuideRadius + 12 + 8;
        if (last.From == Gate.Iris)
        {
            float speed = WheelSpeed(index - BeamCount - 1);
            float travel = last.Center.Length() - next.Center.Length() + space;
            return Mathf.Max(next.Show, last.Crossing + travel / speed);
        }
        var delta = next.Center - last.Center;
        float cleared = (delta.Dot(Orient(last.From, 1, 0)) + space) / Speed;
        if (last.Paired) cleared = Mathf.Max(cleared, Stagger + (space - delta.X) / Speed);
        return Mathf.Max(next.Show, last.Crossing + cleared);
    }

    internal readonly record struct Curtain(int GuideIndex, bool Second = false)
    {
        internal Guide Guide => Guides[GuideIndex];
        internal Gate From => Second ? Gate.Right : Guide.From;
        internal int Echo => Guide.Echo;
        internal float Width => Second ? 92 : Guide.Width;
        internal float Gap => From is Gate.Top or Gate.Bottom ? Guide.Center.X : Guide.Center.Y;
        internal float Crossing => Guide.Crossing + (Second ? Stagger : 0);
        internal float Depth(Gate from) => Guide.Center.Dot(Orient(from, 1, 0));
        internal float Flight => From == Gate.Both ? .72f : (Halo + Depth(From)) / Speed;
        internal float At => Crossing - Flight - Bloom;
    }

    internal readonly record struct Wheel(int GuideIndex)
    {
        internal Guide Guide => Guides[GuideIndex];
        internal float At => Guide.Crossing - WheelFlight;
        internal float Angle => Guide.Center.Angle();
        internal float Aperture => Mathf.Asin((Guide.Width * .5f + 7.5f) / Guide.Center.Length());
    }

    internal static readonly Curtain[] Choir = [
        new(0), new(1), new(2), new(3), new(4), new(5), new(5, true), new(6), new(6, true), new(10)
    ];
    internal static readonly Wheel[] Irises = [ new(7), new(8), new(9) ];
    internal static readonly float[] Deaths = [Choir[3].At, Choir[5].At, Irises[0].At, Irises[2].At,
        Choir[4].At, Choir[7].At, 3.13f, 12.54f];

    internal readonly record struct Pearl(Vector2 Center, Vector2 Wake, float Radius, float Light,
        int Group, int Strand, int Key, bool Lip, bool Active);
    internal readonly record struct Return(Vector2 From, float Progress, int Palm);

    internal const int SlotsPerGroup = 128;
    private readonly HashSet<int> _resolved = [];
    internal int ContactKey { get; private set; } = -1;
    internal int ResolvedCount => _resolved.Count;
    internal bool ClaimContact() => ContactKey >= 0 && _resolved.Add(ContactKey);

    private readonly Pearl[] _beads = new Pearl[256];
    private readonly Return[] _tails = new Return[56];
    private int _count, _returns;
    private Vector2 _previous;
    internal float Time { get; private set; }
    internal ReadOnlySpan<Pearl> Beads => _beads.AsSpan(0, _count);
    internal ReadOnlySpan<Return> Tails => _tails.AsSpan(0, _returns);

    internal static Vector2 Orient(Gate gate, float depth, float side) => gate switch
    {
        Gate.Left => new(depth, side),
        Gate.Right => new(-depth, side),
        Gate.Top => new(side, depth),
        _ => new(side, -depth)
    };

    private static float Root(float side) => -Mathf.Sqrt(Halo * Halo - side * side);

    private void Strand(int group, Gate side, int sign, float now)
    {
        var wave = Choir[group];
        float age = now - wave.At;
        bool close = wave.From == Gate.Both;
        float edge = wave.Gap + sign * (wave.Width * .5f + 7);
        float end = sign * 161;
        int n = Math.Max(1, Mathf.CeilToInt(Mathf.Abs(end - edge) / 23));
        int strand = (int)side * 2 + (sign > 0 ? 1 : 0);
        float plane = wave.Depth(side);
        float travel = Mathf.Max(0, age - Bloom) * ((Halo + plane) / wave.Flight);
        float depth = travel - Halo;
        // Straighten the halo before the crossing. Both lips then meet the
        // marked circle at exactly the same instant, even for off-centre gaps.
        float arc = 1 - Mathf.SmoothStep(0, Halo + plane - 52, travel);
        for (int j = 0; j <= n; j++)
        {
            float s = Mathf.Lerp(edge, end, j / (float)n);
            float launch = .035f * Mathf.Abs(s / 168);
            float open = Mathf.SmoothStep(launch, launch + .16f, age);
            if (open <= .001f) continue;
            float lateral = Mathf.Lerp(s * .75f, s, open);
            float z = depth + arc * (Root(lateral) + Halo);
            if (close && now > wave.Crossing)
            {
                float elapsed = now - wave.Crossing;
                if (elapsed < .55f)
                {
                    int palm = (side == Gate.Left ? 3 : 0) + (lateral < 0 ? 1 : lateral > 103 ? 0 : 2);
                    _tails[_returns++] = new Return(Orient(side, plane, lateral), elapsed / .55f, palm);
                }
                continue;
            }
            if (group == 0 && z > 178)
            {
                if (z < 316) _tails[_returns++] = new Return(new Vector2(178, lateral), (z - 178) / 138, -1);
                continue;
            }
            float alpha = open * (1 - Mathf.SmoothStep(181, 244, z));
            if (alpha <= .002f) continue;
            var at = Orient(side, z, lateral);
            var trail = Orient(side, Mathf.Min(23, travel), 0);
            _beads[_count++] = new Pearl(at, trail, 7, alpha, group, strand,
                group * SlotsPerGroup + strand * 16 + j, j == 0,
                Mathf.Abs(z) <= 175 && alpha > .96f);
        }
    }

    private static float WheelSpeed(int index) =>
        (Halo - Irises[index].Guide.Center.Length()) / (WheelFlight - .17f);

    internal static float Radius(int index, float age)
    {
        float t = Mathf.Max(age - .10f, 0);
        return Halo - WheelSpeed(index) * (t < .14f ? t * t / .28f : t - .07f);
    }

    internal static float Heading(int index, float age)
    {
        float delta = age - WheelFlight;
        float drift = Mathf.Max(0, Mathf.Abs(delta) - .13f);
        return Irises[index].Angle + .16f * delta + Mathf.Sign(delta) * drift * drift * 1.68f;
    }

    private void Rotate(int index, float age)
    {
        float r = Radius(index, age);
        if (r <= 0) return;
        float heading = Heading(index, age);
        float opening = Irises[index].Aperture;
        float alpha = Mathf.SmoothStep(0, .15f, age);
        float turn = Heading(index, age) - Heading(index, age - .06f);
        for (int j = 0; j <= 24; j++)
        {
            bool lip = j == 0 || j == 24;
            float weight = lip ? 1 :
                (j & 1) != 0 ? Mathf.SmoothStep(94, 116, r) :
                (j & 3) != 0 ? Mathf.SmoothStep(47, 59, r) :
                (j & 7) != 0 ? Mathf.SmoothStep(20, 27, r) : Mathf.SmoothStep(9, 15, r);
            if (weight <= .004f) continue;
            float angle = heading + opening + (Mathf.Pi - 2 * opening) * j / 24;
            var at = Vector2.FromAngle(angle) * r;
            var tail = !lip && j % 4 != 0 ? Vector2.Zero : at - Vector2.FromAngle(angle - turn) * (r + 18);
            bool active = weight > .5f && alpha > .95f && Mathf.Abs(at.X) <= 178 && Mathf.Abs(at.Y) <= 178;
            float radius = lip ? 7.5f : 6.5f;
            for (int side = 0; side < 2; side++)
                _beads[_count++] = new Pearl(side == 0 ? at : -at, side == 0 ? tail : -tail,
                    radius, alpha * weight, WheelBase + index, side,
                    (WheelBase + index) * SlotsPerGroup + side * 25 + j, lip, active);
        }
    }

    private void Sample(float now)
    {
        _count = _returns = 0;
        for (int i = 0; i < Choir.Length; i++)
        {
            float age = now - Choir[i].At;
            if (age < 0 || age > 1.74f) continue;
            var from = Choir[i].From;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                if (from != Gate.Both) Strand(i, from, sign, now);
                else
                {
                    Strand(i, Gate.Left, sign, now);
                    Strand(i, Gate.Right, sign, now);
                }
            }
        }
        for (int i = 0; i < Irises.Length; i++)
        {
            var age = now - Irises[i].At;
            if (age >= 0 && age < 1.25f) Rotate(i, age);
        }
    }

    internal static bool Touches(Vector2 offset, Vector2 halfSize, float radius)
    {
        float dx = Mathf.Max(0, Mathf.Abs(offset.X) - halfSize.X);
        float dy = Mathf.Max(0, Mathf.Abs(offset.Y) - halfSize.Y);
        return dx * dx + dy * dy <= radius * radius;
    }

    private int HitMask(float t, Vector2 point, Vector2 half)
    {
        int mask = 0;
        for (int i = 0; i < BeamCount; i++)
        {
            var verse = Guides[i];
            if (!verse.Firing(t)) continue;
            int axis = verse.Horizontal ? 1 : 0;
            if (Mathf.Abs(point[axis] - verse.Center[axis]) < half[axis] + RayHalfWidth)
            {
                int key = (BeamBase + i) * SlotsPerGroup;
                if (ContactKey < 0 && !_resolved.Contains(key)) ContactKey = key;
                mask |= 1 << (BeamBase + i);
            }
        }
        foreach (var b in Beads)
        {
            if (!b.Active || !Touches(point - b.Center, half, b.Radius)) continue;
            if (ContactKey < 0 && !_resolved.Contains(b.Key)) ContactKey = b.Key;
            mask |= 1 << b.Group;
        }
        return mask;
    }

    // Sweep the moving hitbox and all hazards together through slow render frames.
    internal int Advance(float now, Vector2 point, Vector2 half)
    {
        ContactKey = -1;
        if (now < Time) return 0;
        float dt = now - Time;
        var moved = point - _previous;
        int count = Math.Max(1, Mathf.CeilToInt(dt * 120 - .0001f));
        int hits = 0;
        for (int step = 1; step <= count; step++)
        {
            float f = step / (float)count;
            float t = step == count ? now : Time + dt * f;
            Sample(t);
            hits |= HitMask(t, _previous + moved * f, half);
        }
        Time = now;
        _previous = point;
        return hits;
    }
}
