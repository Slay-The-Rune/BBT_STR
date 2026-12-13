using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 异螨弹幕的纯数据：两侧错开框壁、吸力、塞牌上限、扑咬节拍。
/// 吸力按红魂 300 px/s 计算，逆风净速约 190（稳吸）或 145（脉冲）。
/// </summary>
internal static class DanmakuMytePlan
{
    internal const int ToxicId = 119;
    internal const int BiteId = 120;
    internal const int SuckId = 121;

    internal const float SoulSpeed = 300f;
    internal const float SteadySuction = 110f;
    internal const float PulseSuction = 155f;
    internal const float PulseCycle = 1.05f;
    internal const float PulseSpikeAfter = 0.70f;

    internal const int ToxicCap = 2;
    internal const float ToxicDebounceSeconds = 0.45f;
    internal const int BubbleCount = 5;
    internal const float BubbleFlight = 0.9f;
    internal const float BubbleSpeedCap = 140f;
    internal const float BounceSeconds = 0.25f;
    internal const float ChargeSeconds = 0.38f;
    internal const float MineRadius = 87f;
    internal const float MineFuse = 0.46f;
    internal const float PuddleRadius = 30f;
    internal const int DropCount = 5;
    internal const float DropSpeed = 73f;
    internal const float DropRadius = 6.5f;

    internal const float BiteLock = 0.50f;
    internal const float BiteReturnLock = 0.38f;
    internal const float BiteGap = 0.75f;
    internal const float DashSeconds = 0.18f;
    internal const float OutsideGap = 72f;

    internal const float SuckDuration = 4.8f;
    internal const float SuckReinforcedDuration = 5.2f;
    internal const float SuckHalf = 2.6f;
    internal const float SideSwapWarning = 0.45f;
    internal const float MouthRadius = 52f;
    internal const float RepelPx = 28f;

    internal const float GrazeToxic = 1f;
    internal const float GrazeSuck = 2f;
    internal const float GrazeBite = 3f;

    internal const string CastSfx = "event:/sfx/enemy/enemy_attacks/mite/mite_cast";
    internal const string AttackSfx = "event:/sfx/enemy/enemy_attacks/mite/mite_attack";
    internal const string SuckSfx = "event:/sfx/enemy/enemy_attacks/mite/mite_suck";

    internal readonly record struct BiteStrike(float LockSeconds, bool Rebound);

    internal static DanmakuMyteSide SuckSide(string? slot, int salt)
    {
        var firstOnLeft = salt % 2 == 0;
        var onLeft = slot == "second" ? !firstOnLeft : firstOnLeft;
        return onLeft ? DanmakuMyteSide.Left : DanmakuMyteSide.Right;
    }

    internal static DanmakuMyteSide BiteSide(string? slot, int salt)
    {
        var firstOnTop = salt % 2 == 0;
        var onTop = slot == "second" ? !firstOnTop : firstOnTop;
        return onTop ? DanmakuMyteSide.Top : DanmakuMyteSide.Bottom;
    }

    internal static bool Horizontal(DanmakuMyteSide side) =>
        side is DanmakuMyteSide.Left or DanmakuMyteSide.Right;

    internal static DanmakuMyteSide Opposite(DanmakuMyteSide side) => side switch
    {
        DanmakuMyteSide.Left => DanmakuMyteSide.Right,
        DanmakuMyteSide.Right => DanmakuMyteSide.Left,
        DanmakuMyteSide.Top => DanmakuMyteSide.Bottom,
        _ => DanmakuMyteSide.Top,
    };

    internal static float Suction(float elapsed, bool reinforced)
    {
        if (!reinforced)
            return SteadySuction;

        var warningEnd = SuckHalf + SideSwapWarning;
        if (elapsed >= SuckHalf && elapsed < warningEnd)
            return 0f;

        var local = elapsed >= warningEnd ? elapsed - warningEnd : elapsed;
        return local % PulseCycle > PulseSpikeAfter ? PulseSuction : SteadySuction;
    }

    internal static float Signed(float suction, DanmakuMyteSide mouth) =>
        mouth == DanmakuMyteSide.Right ? suction : -suction;

    internal static float NetAgainstWind(float suction) => SoulSpeed - suction;

    internal static Vector2 Step(Vector2 position, Vector2 velocity, float wind, float dt) =>
        position + (velocity + new Vector2(wind, 0f)) * dt;

    internal static Vector2 ThrowVelocity(Vector2 from, Vector2 to)
    {
        var velocity = (to - from) / Mathf.Max(0.05f, BubbleFlight);
        var speed = velocity.Length();
        return speed > BubbleSpeedCap ? velocity * (BubbleSpeedCap / speed) : velocity;
    }

    internal static bool ProximityShot(int shot) => shot is 1 or 3;

    internal static int WaveBase(string? slot) => slot == "second" ? 8 : 0;

    internal static uint FuseWave(string? slot, int shot) => (uint)(WaveBase(slot) + (shot == 1 ? 6 : 7));

    // 隔发的红泡朝魂飞。其余沿左墙上下错开，风可以吹弯路线但吹不散整排落点。
    internal static Vector2 SpitTarget(Vector2 box, Vector2 soul, int shot, bool flip, float jitter)
    {
        var margin = Vector2.One * PuddleRadius;
        if (ProximityShot(shot))
            return (soul - Vector2.Right * 12f).Clamp(margin, box - margin);

        var row = shot switch { 0 => 0.16f, 2 => 0.83f, 4 => 0.50f, _ => 0.33f };
        var height = Mathf.Lerp((flip ? 1f - row : row) * box.Y, soul.Y, 0.22f);
        var left = Mathf.Lerp(box.X * (0.15f + 0.044f * jitter), soul.X, shot == 4 ? 0.21f : 0.08f);
        return new Vector2(left, height + jitter * 10f).Clamp(margin, box - margin);
    }

    internal static float BounceHeight(float age)
    {
        var t = Mathf.Clamp((age - BubbleFlight) / BounceSeconds, 0f, 1f);
        return t * (1f - t) * 68f;
    }

    internal static bool InFuseRange(Vector2 center, Vector2 soul) =>
        center.DistanceSquaredTo(soul) <= MineRadius * MineRadius;

    internal static Vector2 DropVelocity(int index, bool reinforced) =>
        Vector2.FromAngle(Mathf.Tau * index / DropCount) * (reinforced ? DropSpeed * 1.22f : DropSpeed);

    // 毒滴刚爆开时沿预告方向飞出，之后逐渐产生侧向摆动。按位移差推进，判定和画面一起漂移。
    internal static float DropSway(float age, float phase) =>
        Mathf.SmoothStep(0.06f, 0.38f, age) * (3.5f * Mathf.Sin(5.2f * age + phase)
            + 1.5f * Mathf.Sin(3.1f * age - phase));

    // 飘到边缘后折返。保留风向分量，逆风侧的毒滴也能离开框壁。
    internal static Vector2 DriftDrop(Vector2 position, ref Vector2 velocity, float wind, float dt, Vector2 box)
    {
        var next = Step(position, velocity, wind * 0.26f, dt);
        var limit = box - Vector2.One * DropRadius;
        if (next.X < DropRadius || next.X > limit.X)
            velocity.X = (next.X < DropRadius ? 1f : -1f) * Mathf.Max(Mathf.Abs(velocity.X), DropSpeed * 0.70f);
        if (next.Y < DropRadius || next.Y > limit.Y)
            velocity.Y = -velocity.Y;
        return next.Clamp(Vector2.One * DropRadius, limit);
    }

    // 提前把框外那段路走完，最后一段仍然是慢速飘落。风只累计实际吹过的时间。
    internal static Vector2 BubblePosition(Vector2 from, Vector2 to, float elapsed, float drift, Vector2 box)
    {
        var t = Mathf.Clamp(elapsed / BubbleFlight, 0f, 1f);
        var rest = 1f - t;
        var cruise = ThrowVelocity(from, to) * BubbleFlight;
        var approach = from.Lerp(to, 1f - rest * rest * rest) - cruise * (rest - rest * rest * rest);
        approach.Y -= 4f * t * rest * Mathf.Min(86f, box.Y * 0.22f);
        approach.X += Mathf.Clamp(drift, PuddleRadius - to.X, box.X - PuddleRadius - to.X);
        return approach;
    }

    internal static Vector2[] MouthArc(bool onLeft)
    {
        var points = new Vector2[33];
        for (var i = 0; i < points.Length; i++)
        {
            var theta = Mathf.Pi * (i / (points.Length - 1f) - 0.5f);
            var x = Mathf.Cos(theta);
            points[i] = new Vector2(onLeft ? x : -x, Mathf.Sin(theta)) * MouthRadius;
        }
        return points;
    }

    internal static Vector2 Perch(Vector2 box, DanmakuMyteSide side, float along, float gap) => side switch
    {
        DanmakuMyteSide.Left => new(-gap, Mathf.Clamp(along, 0f, box.Y)),
        DanmakuMyteSide.Right => new(box.X + gap, Mathf.Clamp(along, 0f, box.Y)),
        DanmakuMyteSide.Top => new(Mathf.Clamp(along, 0f, box.X), -gap),
        _ => new(Mathf.Clamp(along, 0f, box.X), box.Y + gap),
    };

    internal static bool CrossesBox(Vector2 from, Vector2 to, Vector2 box)
    {
        for (var i = 1; i < 16; i++)
        {
            var point = from.Lerp(to, i / 16f);
            if (point.X > 0f && point.X < box.X && point.Y > 0f && point.Y < box.Y)
                return true;
        }

        return false;
    }

    internal static Vector2[] OutsideRoute(Vector2 from, Vector2 to, Vector2 box, float gap)
    {
        if (!CrossesBox(from, to, box))
            return [from, to];

        var exitX = from.X <= box.X * 0.5f ? -gap : box.X + gap;
        var entryX = to.X <= box.X * 0.5f ? -gap : box.X + gap;
        var railY = from.Y + to.Y <= box.Y ? -gap : box.Y + gap;
        return
        [
            from,
            new(exitX, from.Y),
            new(exitX, railY),
            new(entryX, railY),
            new(entryX, to.Y),
            to,
        ];
    }

    internal static Vector2 Sample(Vector2[] path, float t)
    {
        if (path.Length <= 1)
            return path.Length == 0 ? Vector2.Zero : path[0];

        // 按弧长取样。换边路线有重合端点，按段均分时间会在两头停顿、在转角暴冲。
        var length = 0f;
        for (var i = 1; i < path.Length; i++)
            length += path[i - 1].DistanceTo(path[i]);

        var remaining = length * Mathf.Clamp(t, 0f, 1f);
        for (var i = 1; i < path.Length; i++)
        {
            var segment = path[i - 1].DistanceTo(path[i]);
            if (segment > 0f && remaining <= segment)
                return path[i - 1].Lerp(path[i], remaining / segment);
            remaining -= segment;
        }
        return path[^1];
    }

    internal static BiteStrike[] BiteStrikes(bool reinforced) => reinforced
        ?
        [
            new(BiteLock, false),
            new(BiteReturnLock, true),
            new(BiteLock, false),
            new(BiteReturnLock, true),
        ]
        : [new(BiteLock, false), new(BiteLock, false)];

    // 入口处保持可读的速度，靠近吸口再卷起。预留最后一颗穿框时间。
    internal static float DebrisSpeed(float wind, float distance, float width)
    {
        var pulled = 1f - Mathf.Clamp(distance / width, 0f, 1f);
        return Mathf.Sign(wind) * (Mathf.Abs(wind) + 90f + 290f * pulled);
    }

    internal static float[] DebrisTimes(bool reinforced, int count)
    {
        count = Mathf.Clamp(count, 6, 8);
        if (!reinforced)
            return Linspace(0.30f, SuckDuration - 1.28f, count);

        var first = count / 2;
        return
        [
            ..Linspace(0.25f, SuckHalf - 0.52f, first),
            ..Linspace(SuckHalf + SideSwapWarning + 0.07f, SuckReinforcedDuration - 1.28f, count - first),
        ];
    }

    internal static bool DebrisDuringSuction(float time, bool reinforced)
    {
        if (!reinforced)
            return time >= 0f && time <= SuckDuration;
        return time < SuckHalf || time >= SuckHalf + SideSwapWarning;
    }

    private static float[] Linspace(float from, float to, int count)
    {
        if (count <= 1)
            return [from];

        var result = new float[count];
        for (var i = 0; i < count; i++)
            result[i] = Mathf.Lerp(from, to, i / (float)(count - 1));
        return result;
    }

    internal sealed class ToxicBudget
    {
        private readonly Dictionary<(uint Mite, ulong Player), (int Count, long Last)> _hits = [];

        // 各毒泡、毒潭和毒滴共用一个本地命中门闩。联机只有命中提交者计时，
        // 正在队列中的命中也占用门闩，接收端仅重放已确认的加牌次数。
        private readonly Dictionary<uint, HashSet<ulong>> _pending = [];

        internal HashSet<ulong> Pending(uint mite)
        {
            if (!_pending.TryGetValue(mite, out var players))
                _pending[mite] = players = [];
            return players;
        }

        internal void Reopen(uint mite, ulong player, long nowMs)
        {
            if (_pending.TryGetValue(mite, out var pending) && pending.Contains(player)
                && _hits.ContainsKey((mite, player)) && AllowRepeat(mite, player, nowMs))
                pending.Remove(player);
        }

        internal bool TryGrant(uint mite, ulong player, long nowMs, bool replay = false)
        {
            var key = (mite, player);
            _hits.TryGetValue(key, out var state);
            if (state.Count >= ToxicCap)
                return false;
            if (!replay && state.Count > 0 && nowMs - state.Last < (long)(ToxicDebounceSeconds * 1000f))
                return false;

            _hits[key] = (state.Count + 1, nowMs);
            return true;
        }

        internal bool AllowRepeat(uint mite, ulong player, long nowMs)
        {
            if (!_hits.TryGetValue((mite, player), out var state))
                return true;
            if (state.Count >= ToxicCap)
                return false;
            return nowMs - state.Last >= (long)(ToxicDebounceSeconds * 1000f);
        }

        internal void ClearMite(uint mite)
        {
            _pending.Remove(mite);
            var keys = new List<(uint, ulong)>();
            foreach (var key in _hits.Keys)
            {
                if (key.Mite == mite)
                    keys.Add(key);
            }

            foreach (var key in keys)
                _hits.Remove(key);
        }

        internal void Clear()
        {
            _pending.Clear();
            _hits.Clear();
        }
    }
}

internal enum DanmakuMyteSide
{
    Left,
    Right,
    Top,
    Bottom,
}
