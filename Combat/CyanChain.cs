using Godot;

namespace BBT_STR.Combat;

internal readonly record struct CyanTarget(DanmakuBulletKey Key, Vector2 Center);
internal readonly record struct CyanLink(CyanTarget Target, int Parent, int Level);

/// <summary>All points are in the bullet field. Order, including the two passes
/// over each frontier, is part of the multiplayer contract.</summary>
internal static class CyanChain
{
    internal const int Limit = 20;
    internal const int Spectrum = 12;
    internal const int Blades = 2;
    internal const float Reach = 60;
    internal const float Jump = 90;
    private const float CosHalfSector = 0.92387953f; // 45° total

    internal static CyanTarget? Pick(List<CyanTarget> field, Vector2 soul) =>
        Closest(field, soul, Reach, Vector2.Zero, []);

    internal static CyanLink[] Trace(List<CyanTarget> field, CyanTarget start, Vector2 direction, int limit = Limit)
    {
        if (limit is < 2 or > Limit) throw new ArgumentOutOfRangeException(nameof(limit));
        Span<CyanLink> path = stackalloc CyanLink[Limit];
        path[0] = new(start, 0, 0);
        var count = 1;
        if (direction != Vector2.Zero &&
            Closest(field, start.Center, float.PositiveInfinity, direction.Normalized(), path[..1]) is { } second)
        {
            path[count++] = new(second, 0, 1);
            for (var first = 1; first < count && count < limit;)
            {
                var end = count;
                for (var pass = 0; pass < 2; pass++)
                for (var parent = first; parent < end && count < limit; parent++)
                {
                    var from = path[parent];
                    if (Closest(field, from.Target.Center, Jump, Vector2.Zero, path[..count]) is { } next)
                        path[count++] = new(next, parent, from.Level + 1);
                }
                first = end;
            }
        }
        return path[..count].ToArray();
    }

    private static CyanTarget? Closest(List<CyanTarget> field, Vector2 center, float radius, Vector2 aim,
        ReadOnlySpan<CyanLink> used)
    {
        var best = radius * radius;
        CyanTarget? result = null;
        foreach (var candidate in field)
        {
            var offset = candidate.Center - center;
            var distance = offset.LengthSquared();
            if (distance > best || !float.IsFinite(distance) || Contains(used, candidate.Key))
                continue;
            if (aim != Vector2.Zero && (distance == 0 || offset.Dot(aim) + 1e-5f < CosHalfSector * MathF.Sqrt(distance)))
                continue;
            if (distance == best && result.HasValue && Compare(candidate.Key, result.Value.Key) >= 0)
                continue;
            result = candidate;
            best = distance;
        }
        return result;
    }

    internal static bool Contains(ReadOnlySpan<CyanLink> path, DanmakuBulletKey key)
    {
        foreach (ref readonly var hit in path)
            if (hit.Target.Key == key) return true;
        return false;
    }

    internal static bool Matches(ReadOnlySpan<CyanLink> a, ReadOnlySpan<CyanLink> b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
            if (a[i].Target.Key != b[i].Target.Key || a[i].Parent != b[i].Parent) return false;
        return true;
    }

    // A field never spans run locations. Do not rely on insertion order or GetHashCode.
    private static int Compare(DanmakuBulletKey a, DanmakuBulletKey b)
    {
        var n = a.Cast.Round.CompareTo(b.Cast.Round);
        if (n == 0) n = a.Cast.Caster.CompareTo(b.Cast.Caster);
        if (n == 0) n = a.Cast.Pattern.CompareTo(b.Cast.Pattern);
        if (n == 0) n = a.Cast.Difficulty.CompareTo(b.Cast.Difficulty);
        if (n == 0) n = a.Cast.Sequence.CompareTo(b.Cast.Sequence);
        if (n == 0) n = a.Stream.CompareTo(b.Stream);
        if (n == 0) n = a.Ordinal.CompareTo(b.Ordinal);
        if (n == 0) n = a.Child.CompareTo(b.Child);
        if (n == 0) n = a.Restoration.CompareTo(b.Restoration);
        return n;
    }
}

/// <summary>Edge-triggered input shared by keyboard, the touch pad and its isolated practice arena.</summary>
internal sealed class CyanBlade(int limit = CyanChain.Limit)
{
    private bool _stop, _slow;
    private Vector2 _lastMove;
    internal CyanTarget? Target { get; private set; }
    internal Vector2 Direction { get; private set; } = Vector2.Up;
    internal CyanLink[] Preview { get; private set; } = [];
    internal bool Aiming => Preview.Length != 0;

    internal bool Travel(bool stop, bool slow, Vector2 movement)
    {
        var pressed = stop && !_stop;
        _stop = stop;
        _slow = slow;
        if (movement != Vector2.Zero) _lastMove = movement.Normalized();
        return pressed;
    }

    internal void Disarm(bool stop, bool slow)
    {
        _stop = stop;
        _slow = slow;
        Target = null;
        Preview = [];
    }

    internal void Track(List<CyanTarget> field, Vector2 soul, bool hasKnife)
    {
        if (!Aiming) Target = hasKnife ? CyanChain.Pick(field, soul) : null;
    }

    // Return the exact path that was visible on release. When another player cuts
    // through the preview, require a fresh press even if a new route is available.
    internal CyanLink[]? Step(List<CyanTarget> field, Vector2 soul, bool hasKnife,
        bool stop, bool slow, Vector2 movement)
    {
        var pressed = stop && !_stop;
        var cancel = slow && !_slow;
        _stop = stop;
        _slow = slow;
        Track(field, soul, hasKnife);
        if (!Aiming && pressed && Target is { } start)
        {
            Direction = _lastMove != Vector2.Zero ? _lastMove : (start.Center - soul).Normalized();
            if (Direction == Vector2.Zero) Direction = Vector2.Up;
            Preview = CyanChain.Trace(field, start, Direction, limit);
            // An X press must occur *after* locking. Holding slow while selecting is fine.
            cancel = false;
        }

        if (!Aiming || Target is not { } locked)
        {
            if (movement != Vector2.Zero) _lastMove = movement.Normalized();
            return null;
        }

        if (cancel || !hasKnife || !field.Contains(locked)
            || !CyanChain.Matches(Preview, CyanChain.Trace(field, locked, Direction, limit)))
        {
            Disarm(stop, slow);
            Track(field, soul, hasKnife);
            return null;
        }
        if (stop)
        {
            if (movement != Vector2.Zero && movement.Normalized() != Direction)
            {
                Direction = movement.Normalized();
                Preview = CyanChain.Trace(field, locked, Direction, limit);
            }
            return null;
        }

        var path = Preview;
        Preview = [];
        Target = null;
        return path;
    }
}

/// <summary>A short-lived record of attempts and decisions. Both successful cuts and
/// refusals advance the request number. Only a successful cut costs a knife.</summary>
internal sealed class CyanLedger(int blades = CyanChain.Blades)
{
    private readonly Dictionary<ulong, uint> _last = [];
    private readonly Dictionary<ulong, int> _spent = [];

    internal int Remaining(ulong player) => blades - _spent.GetValueOrDefault(player);

    internal bool Begin(ulong player, uint sequence)
    {
        if (sequence <= _last.GetValueOrDefault(player)) return false;
        _last[player] = sequence;
        return true;
    }

    internal bool Spend(ulong player)
    {
        if (Remaining(player) == 0) return false;
        _spent[player] = _spent.GetValueOrDefault(player) + 1;
        return true;
    }

    internal static CyanLink[]? Verify(List<CyanTarget> field, Vector2 origin, Vector2 direction,
        CyanLink[] proposed, int limit = CyanChain.Limit)
    {
        if (!origin.IsFinite() || !direction.IsFinite() || !direction.IsNormalized()
            || proposed.Length is 0 or > CyanChain.Limit
            || CyanChain.Pick(field, origin) is not { } start || proposed[0].Target.Key != start.Key)
            return null;
        var axis = direction.Sign().Normalized();
        if (!direction.IsEqualApprox(axis) && !direction.IsEqualApprox((start.Center - origin).Normalized()))
            return null;
        var expected = CyanChain.Trace(field, start, direction, limit);
        return CyanChain.Matches(proposed, expected) ? expected : null;
    }
}
