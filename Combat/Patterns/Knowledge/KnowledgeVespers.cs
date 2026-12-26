using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Local field coordinates, with zero at the centre of the 336 px play area.
/// Telegraph, collision and rendering all sample the same angular and linear paths.</summary>
internal sealed class KnowledgeVespers
{
    internal const float Halo = 248, End = 8.53f;
    internal const float LockTime = .60f, RayLife = .14f, RayHalfWidth = 7.5f;
    internal const int WaveCount = 10, WheelCount = 3, RecallCount = 4;
    internal const int WheelBase = WaveCount, RecallBase = WheelBase + WheelCount;
    internal const int Groups = RecallBase + RecallCount;

    internal enum Gate { Left, Right, Top, Bottom, Both }
    internal readonly record struct Curtain(float At, Gate From, float Gap, float Width, float Bend, int Echo);
    internal readonly record struct Recall(float At, bool Horizontal);
    internal readonly record struct Wheel(float At, float Angle, float Aperture);
    internal readonly record struct Pearl(Vector2 Center, Vector2 Wake, float Radius, float Light,
        int Group, int Strand, int Key, bool Lip, bool Active);
    internal readonly record struct Return(Vector2 From, float Progress, int Palm);

    internal static readonly Curtain[] Choir = [
        new(0, Gate.Left, 32, 72, 17, -1), new(.66f, Gate.Left, -59, 57, 12, -1),
        new(1.33f, Gate.Left, 34, 53, -10, -1),
        new(2.09f, Gate.Top, -76, 51, -10, 0), new(2.82f, Gate.Left, -62, 51, 14, 4),
        new(3.55f, Gate.Top, 75, 51, 10, 1), new(3.55f, Gate.Right, 32, 53, 0, 1),
        new(4.49f, Gate.Bottom, 0, 48, 7, 5), new(4.49f, Gate.Right, 84, 50, 0, 5),
        new(7.03f, Gate.Both, 0, 60, 0, 3)
    ];
    internal static readonly Wheel[] Irises = [
        new(5.25f, 2.45f, .51f), new(5.88f, 3.63f, .485f), new(6.51f, 4.86f, .46f)
    ];
    internal static readonly Recall[] Verses = [
        new(.86f, false), new(2.09f, true), new(2.82f, false), new(4.49f, false)
    ];
    internal static readonly float[] Deaths = [Choir[3].At, Choir[5].At, Irises[0].At, Irises[2].At,
        Choir[4].At, Choir[7].At, 5.85f, 7.36f];

    // Stable identities are computed from the emitter, not from drawing
    // order. Fading a bead or dropping an animation frame never renumbers it.
    internal const int SlotsPerGroup = 128;
    private readonly HashSet<int> _resolved = [];
    internal int ContactKey { get; private set; } = -1;
    internal int ResolvedCount => _resolved.Count;
    internal bool ClaimContact() => ContactKey >= 0 && _resolved.Add(ContactKey);

    private readonly Pearl[] _beads = new Pearl[256];
    private readonly Return[] _tails = new Return[40];
    private readonly Vector2[] _stamps = new Vector2[RecallCount];
    private int _count, _returns;
    private Vector2 _previous;
    internal int Imprints { get; private set; }
    internal Vector2 Stamp(int i) => _stamps[i];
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

    internal static float Sweep(float age)
    {
        float t = Mathf.Max(0, age - .363f);
        return 444 * (t < .15f ? t * t / .30f : t - .075f);
    }

    private static float Root(float side) => -Mathf.Sqrt(Halo * Halo - side * side);

    private void Strand(int group, Gate side, int sign, float age)
    {
        var wave = Choir[group];
        bool close = wave.From == Gate.Both;
        float edge = wave.Gap + sign * (wave.Width * .5f + 7);
        float end = sign * 161;
        int n = Math.Max(1, Mathf.CeilToInt(Mathf.Abs(end - edge) / 23));
        int strand = (int)side * 2 + (sign > 0 ? 1 : 0);
        for (int j = 0; j <= n; j++)
        {
            float s = Mathf.Lerp(edge, end, j / (float)n);
            float v = s / 168;
            float delay = wave.Echo == 1 && side == Gate.Top ? .11f * (1 - Mathf.Abs(v)) : 0;
            float launch = (wave.Echo < 0 ? 0 : .126f) + .057f * Mathf.Abs(v);
            float open = Mathf.SmoothStep(launch, launch + .172f, age);
            if (open <= .001f) continue;
            float travel = Sweep(age - delay);
            float z = Root(s) + travel;
            float bow = wave.Bend * Mathf.Clamp(z / 250, -1, 1) * (1 - v * v);
            float lateral = Mathf.Lerp(s * .75f, s + bow, open);
            float depth = Mathf.Lerp(Root(s * .75f), z, open);
            if (close && depth > 0)
            {
                if (depth < 226)
                {
                    int palm = (side == Gate.Left ? 3 : 0) + (lateral < 0 ? 1 : lateral > 103 ? 0 : 2);
                    _tails[_returns++] = new Return(Orient(side, 0, lateral), depth / 226, palm);
                }
                continue;
            }
            if (group == 0 && depth > 178)
            {
                if (depth < 316) _tails[_returns++] = new Return(new Vector2(178, lateral), (depth - 178) / 138, -1);
                continue;
            }
            float alpha = open * (1 - Mathf.SmoothStep(181, 244, depth));
            if (alpha <= .002f) continue;
            var at = Orient(side, depth, lateral);
            var trail = Orient(side, Mathf.Min(29, travel), bow * .053f);
            _beads[_count++] = new Pearl(at, trail, 7, alpha, group, strand,
                group * SlotsPerGroup + strand * 16 + j, j == 0,
                Mathf.Abs(depth) <= 178 && alpha > .96f);
        }
    }

    internal static float Radius(float age)
    {
        float t = Mathf.Max(age - .10f, 0);
        return Halo - 252 * (t < .14f ? t * t / .28f : t - .07f);
    }

    internal static float Heading(int index, float age) => Irises[index].Angle +
        .23f * (age - .83f) + .65f * (age * age - .83f * .83f);

    private void Rotate(int index, float age)
    {
        float r = Radius(age);
        if (r <= 0) return;
        float heading = Heading(index, age);
        float opening = Irises[index].Aperture;
        float alpha = Mathf.SmoothStep(0, .15f, age);
        float turn = (.23f + 1.3f * age) * .062f;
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
                if (from != Gate.Both) Strand(i, from, sign, age);
                else
                {
                    Strand(i, Gate.Left, sign, age);
                    Strand(i, Gate.Right, sign, age);
                }
            }
        }
        for (int i = 0; i < Irises.Length; i++)
        {
            var age = now - Irises[i].At;
            if (age >= 0 && age < 1.16f) Rotate(i, age);
        }
    }

    internal static bool Touches(Vector2 offset, Vector2 halfSize, float radius)
    {
        float dx = Mathf.Max(0, Mathf.Abs(offset.X) - halfSize.X);
        float dy = Mathf.Max(0, Mathf.Abs(offset.Y) - halfSize.Y);
        return dx * dx + dy * dy <= radius * radius;
    }

    internal static bool Firing(float age) => age >= LockTime && age < LockTime + RayLife;

    private int HitMask(float t, Vector2 point, Vector2 half)
    {
        int mask = 0;
        for (int i = 0; i < Imprints; i++)
        {
            var verse = Verses[i];
            if (!Firing(t - verse.At)) continue;
            int axis = verse.Horizontal ? 1 : 0;
            if (Mathf.Abs(point[axis] - _stamps[i][axis]) < half[axis] + RayHalfWidth)
            {
                int key = (RecallBase + i) * SlotsPerGroup;
                if (ContactKey < 0 && !_resolved.Contains(key)) ContactKey = key;
                mask |= 1 << (RecallBase + i);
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

    // Subdivide both paths, including the player's. At the exact lock time,
    // take just one sample. A long render frame cannot turn this into homing.
    internal int Advance(float now, Vector2 point, Vector2 half)
    {
        ContactKey = -1;
        if (now < Time) return 0;
        float dt = now - Time;
        var moved = point - _previous;
        while (Imprints < Verses.Length && Verses[Imprints].At <= now)
        {
            float f = dt > 0 ? Mathf.Clamp((Verses[Imprints].At - Time) / dt, 0, 1) : 1;
            _stamps[Imprints++] = _previous + moved * f;
        }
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
