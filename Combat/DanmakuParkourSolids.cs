using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// Celeste 尖刺方向（贴图尖端朝向）。
/// </summary>
internal enum DanmakuCelesteSpikeDir
{
    Up,
    Down,
    Left,
    Right,
}

internal readonly record struct CelesteSpike(Rect2 Box, DanmakuCelesteSpikeDir Direction)
{
    internal bool FacesMotion(Vector2 speed, float bottom) => Direction switch
    {
        DanmakuCelesteSpikeDir.Up => speed.Y >= 0f && bottom <= Box.End.Y + 0.001f,
        DanmakuCelesteSpikeDir.Down => speed.Y <= 0f,
        DanmakuCelesteSpikeDir.Left => speed.X >= 0f,
        _ => speed.X <= 0f,
    };
}

/// <summary>
/// 蓝魂跑酷静态实心块（平台 / 墙）。与框壁一样参与 <see cref="DanmakuBlueSoulGameplay"/> 碰撞与抓墙标记。
/// </summary>
internal static class DanmakuParkourSolids
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal readonly List<Rect2> Solids = [];
        internal readonly List<Rect2> JumpThrus = [];
        internal readonly List<CelesteSpike> SideSpikes = [];
        internal readonly Dictionary<int, Rect2> Dynamics = [];
        internal readonly HashSet<int> DashWalls = [];
        internal readonly Queue<int> DashImpacts = [];
        internal readonly Dictionary<int, Rect2> Seals = [];
    }

    internal static IReadOnlyList<Rect2> All => Data.Solids;

    internal static bool HasBlocking => Data.Solids.Count > 0 || Data.Dynamics.Count > 0;

    internal static void Clear()
    {
        Data.Solids.Clear();
        Data.JumpThrus.Clear();
        Data.SideSpikes.Clear();
        Data.Dynamics.Clear();
        Data.DashWalls.Clear();
        Data.DashImpacts.Clear();
        Data.Seals.Clear();
    }

    internal static void Seal(int id, Rect2 rect) => Data.Seals[id] = rect;

    internal static void Unseal(int id) => Data.Seals.Remove(id);

    internal static bool Covers(Rect2 body)
    {
        foreach (var rect in Data.Seals.Values)
        {
            if (rect.Intersects(body))
                return true;
        }

        return false;
    }

    internal static void Add(Rect2 solid)
    {
        if (solid.Size.X <= 0f || solid.Size.Y <= 0f)
            return;

        Data.Solids.Add(solid);
    }

    internal static void Add(float x, float y, float w, float h) =>
        Add(new Rect2(x, y, w, h));

    internal static void AddJumpThru(Rect2 platform)
    {
        if (platform.Size.X <= 0f || platform.Size.Y <= 0f)
            return;

        Data.JumpThrus.Add(platform);
    }

    internal static void RegisterSpike(CelesteSpike spike)
    {
        if (spike.Direction is DanmakuCelesteSpikeDir.Left or DanmakuCelesteSpikeDir.Right)
            Data.SideSpikes.Add(spike);
    }

    internal static bool SpikesBeside(Rect2 body, int dir, float range)
    {
        var face = dir > 0 ? DanmakuCelesteSpikeDir.Left : DanmakuCelesteSpikeDir.Right;
        body.Position += Vector2.Right * (dir * range);
        foreach (var spike in Data.SideSpikes)
            if (spike.Direction == face && spike.Box.Intersects(body)) return true;
        return false;
    }

    internal static float JumpThruNudge(Rect2 body, float limit)
    {
        float lift = 0f;
        foreach (var platform in Data.JumpThrus)
        {
            float depth = body.End.Y - platform.Position.Y;
            if (depth > lift && depth <= limit && platform.Intersects(body))
                lift = depth;
        }
        return lift;
    }

    internal static bool ClearLineTo(int targetId, Vector2 from, Vector2 to)
    {
        foreach (var solid in Data.Solids)
            if (DanmakuCelesteSeeker.SegmentHits(from, to, solid)) return false;
        foreach (var pair in Data.Dynamics)
            if (pair.Key != targetId && DanmakuCelesteSeeker.SegmentHits(from, to, pair.Value)) return false;
        return true;
    }

    internal static float DropDistance(int id, Rect2 box, float distance)
    {
        void Limit(Rect2 solid)
        {
            if (box.End.X <= solid.Position.X + 0.001f || box.Position.X >= solid.End.X - 0.001f) return;
            float gap = solid.Position.Y - box.End.Y;
            if (gap >= -0.001f && gap < distance) distance = Math.Max(0f, gap);
        }
        foreach (var solid in Data.Solids) Limit(solid);
        foreach (var pair in Data.Dynamics)
            if (pair.Key != id) Limit(pair.Value);
        return distance;
    }

    internal static void SetDynamic(int id, Rect2 solid)
    {
        if (solid.Size.X <= 0f || solid.Size.Y <= 0f)
        {
            Data.Dynamics.Remove(id);
            return;
        }

        Data.Dynamics[id] = solid;
    }

    internal static void SetDashWall(int id, Rect2 rect)
    {
        SetDynamic(id, rect);
        Data.DashWalls.Add(id);
    }

    internal static void RemoveDynamic(int id)
    {
        Data.Dynamics.Remove(id);
        Data.DashWalls.Remove(id);
    }

    // Called after the axis solver stops motion, before corner correction. The
    // player is flush with the nearest blocking face and no longer overlaps it.
    internal static bool TryDashImpact(Rect2 body, Vector2 direction)
    {
        var state = Data;
        if (state.DashWalls.Count == 0) return false;
        var probe = new Rect2(body.Position + direction * 0.05f, body.Size);
        int? hit = null;
        foreach (var id in state.DashWalls)
            if (state.Dynamics.TryGetValue(id, out var wall) && probe.Intersects(wall)
                && !body.Intersects(wall) && (hit == null || id < hit))
                hit = id;
        if (hit is not { } found) return false;

        RemoveDynamic(found);
        // The room tick owns the cast context for network actions. Movement
        // cannot rely on its AsyncLocal being available in the input callback.
        state.DashImpacts.Enqueue(found);
        return true;
    }

    internal static bool TakeDashImpact(out int id) => Data.DashImpacts.TryDequeue(out id);

    internal static bool TryGetDynamic(int id, out Rect2 solid) => Data.Dynamics.TryGetValue(id, out solid);

    internal static bool TryGetDynamicBelow(Rect2 movementWorld, float probePx, out int id)
    {
        var probe = new Rect2(
            movementWorld.Position + new Vector2(0f, probePx),
            movementWorld.Size);
        foreach (var pair in Data.Dynamics)
        {
            if (!probe.Intersects(pair.Value))
                continue;

            if (movementWorld.End.Y <= pair.Value.Position.Y + 3f)
            {
                id = pair.Key;
                return true;
            }
        }

        id = 0;
        return false;
    }

    /// <summary>身侧 <paramref name="probePx"/> 内贴着的动态实心。dir &gt; 0 为右侧。</summary>
    internal static bool TryGetDynamicBeside(Rect2 movementWorld, int dir, float probePx, out int id)
    {
        if (dir == 0 || probePx <= 0f)
        {
            id = 0;
            return false;
        }

        var probe = dir > 0
            ? new Rect2(movementWorld.End.X, movementWorld.Position.Y, probePx, movementWorld.Size.Y)
            : new Rect2(movementWorld.Position.X - probePx, movementWorld.Position.Y, probePx, movementWorld.Size.Y);
        foreach (var pair in Data.Dynamics)
        {
            if (!probe.Intersects(pair.Value))
                continue;

            id = pair.Key;
            return true;
        }

        id = 0;
        return false;
    }

    /// <summary>节点 Position 处的移动包围是否与任意实心相交。</summary>
    internal static bool IntersectsMovement(Vector2 nodePos, Rect2 movementInNode)
    {
        var rect = new Rect2(nodePos + movementInNode.Position, movementInNode.Size);
        return IntersectsBlocking(rect);
    }

    internal static void CopyBlocking(List<Rect2> into)
    {
        into.Clear();
        into.AddRange(Data.Solids);
        foreach (var solid in Data.Dynamics.Values)
            into.Add(solid);
    }

    internal static bool IntersectsHorizontal(float left, float right, float y)
    {
        bool Touches(Rect2 block) => left < block.End.X && right > block.Position.X
            && y >= block.Position.Y && y < block.End.Y;

        foreach (var solid in Data.Solids)
        {
            if (Touches(solid))
                return true;
        }

        foreach (var solid in Data.Dynamics.Values)
        {
            if (Touches(solid))
                return true;
        }

        return false;
    }

    internal static bool IntersectsBlocking(Rect2 world)
    {
        foreach (var solid in Data.Solids)
        {
            if (world.Intersects(solid))
                return true;
        }

        foreach (var solid in Data.Dynamics.Values)
        {
            if (world.Intersects(solid))
                return true;
        }

        return false;
    }

    /// <summary>脚下 <paramref name="probePx"/> 内是否踩到实心（不含框底，由调用方另判）。</summary>
    internal static bool IsSolidBelow(Vector2 nodePos, Rect2 movementInNode, float probePx)
    {
        var origin = probePx <= 0f ? nodePos : nodePos + new Vector2(0f, probePx);
        if (IntersectsMovement(origin, movementInNode))
            return true;

        var world = new Rect2(nodePos + movementInNode.Position, movementInNode.Size);
        var feet = world.End.Y;
        foreach (var platform in Data.JumpThrus)
        {
            if (world.Position.X >= platform.End.X || world.End.X <= platform.Position.X)
                continue;

            if (platform.Position.Y - feet <= probePx + 0.001f && platform.Position.Y >= feet - 0.001f)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 水平轴：从 <paramref name="fromX"/> 移到 <paramref name="toX"/>，撞实心则贴边并标记左右墙。
    /// 无水平位移时若已叠进墙体，从较近的一侧推出，避免后续竖直解算把角色弹到墙顶。
    /// </summary>
    internal static float ResolveX(
        float fromX,
        float toX,
        float y,
        Rect2 movementInNode,
        ref float speedX,
        ref bool againstLeft,
        ref bool againstRight)
    {
        if (!HasBlocking)
            return toX;

        var x = toX;
        var movingRight = toX > fromX + 0.001f;
        var movingLeft = toX < fromX - 0.001f;
        var prev = new Rect2(new Vector2(fromX, y) + movementInNode.Position, movementInNode.Size);
        var rect = new Rect2(new Vector2(x, y) + movementInNode.Position, movementInNode.Size);

        foreach (var solid in EnumerateBlocking())
        {
            var verticalOverlap = rect.Position.Y < solid.End.Y && rect.End.Y > solid.Position.Y;
            if (!verticalOverlap)
                continue;

            if (movingRight)
            {
                if (prev.End.X <= solid.Position.X + 2f
                    && rect.End.X > solid.Position.X
                    && rect.Position.X < solid.Position.X)
                {
                    x = solid.Position.X - movementInNode.Size.X - movementInNode.Position.X;
                    if (speedX > 0f)
                        speedX = 0f;
                    againstRight = true;
                }
            }
            else if (movingLeft)
            {
                if (prev.Position.X >= solid.End.X - 2f
                    && rect.Position.X < solid.End.X
                    && rect.End.X > solid.End.X)
                {
                    x = solid.End.X - movementInNode.Position.X;
                    if (speedX < 0f)
                        speedX = 0f;
                    againstLeft = true;
                }
            }
            else if (rect.Intersects(solid))
            {
                var pushLeft = rect.End.X - solid.Position.X;
                var pushRight = solid.End.X - rect.Position.X;
                if (pushLeft < pushRight)
                {
                    x = solid.Position.X - movementInNode.Size.X - movementInNode.Position.X;
                    againstRight = true;
                }
                else
                {
                    x = solid.End.X - movementInNode.Position.X;
                    againstLeft = true;
                }
            }

            rect = new Rect2(new Vector2(x, y) + movementInNode.Position, movementInNode.Size);
        }

        return x;
    }

    /// <summary>
    /// 垂直轴：仅当扫过顶面 / 底面时贴边。侧向叠进高墙下落时不得弹到墙顶。
    /// 下落时可落在 JumpThru 顶面。
    /// </summary>
    internal static float ResolveY(
        float fromY,
        float toY,
        float x,
        Rect2 movementInNode,
        ref float speedY,
        ref bool onGround,
        ref bool againstCeiling)
    {
        var y = toY;
        var movingDown = toY > fromY + 0.001f;
        var movingUp = toY < fromY - 0.001f;
        var prev = new Rect2(new Vector2(x, fromY) + movementInNode.Position, movementInNode.Size);
        var rect = new Rect2(new Vector2(x, y) + movementInNode.Position, movementInNode.Size);

        if (HasBlocking)
        {
            foreach (var solid in EnumerateBlocking())
            {
                var horizontalOverlap = rect.Position.X < solid.End.X && rect.End.X > solid.Position.X;
                if (!horizontalOverlap)
                    continue;

                if (movingDown)
                {
                    if (prev.End.Y <= solid.Position.Y + 3f && rect.End.Y > solid.Position.Y)
                    {
                        y = solid.Position.Y - movementInNode.Size.Y - movementInNode.Position.Y;
                        if (speedY > 0f)
                            speedY = 0f;
                        onGround = true;
                    }
                }
                else if (movingUp)
                {
                    if (prev.Position.Y >= solid.End.Y - 3f && rect.Position.Y < solid.End.Y)
                    {
                        y = solid.End.Y - movementInNode.Position.Y;
                        if (speedY < 0f)
                            speedY = 0f;
                        againstCeiling = true;
                    }
                }

                rect = new Rect2(new Vector2(x, y) + movementInNode.Position, movementInNode.Size);
            }
        }

        if (movingDown && Data.JumpThrus.Count > 0)
        {
            var feetFrom = fromY + movementInNode.End.Y;
            var feetTo = y + movementInNode.End.Y;
            var left = x + movementInNode.Position.X;
            var right = left + movementInNode.Size.X;
            foreach (var platform in Data.JumpThrus)
            {
                if (right <= platform.Position.X || left >= platform.End.X)
                    continue;

                if (feetFrom > platform.Position.Y + 3f)
                    continue;

                if (feetTo < platform.Position.Y)
                    continue;

                y = platform.Position.Y - movementInNode.Size.Y - movementInNode.Position.Y;
                if (speedY > 0f)
                    speedY = 0f;
                onGround = true;
                break;
            }
        }

        return y;
    }

    /// <summary>贴近实心侧面（用于攀爬 / 墙跳探测距离）。</summary>
    internal static void ProbeWallContacts(Rect2 movementWorld, float wallDist, ref bool againstLeft, ref bool againstRight)
    {
        if (!HasBlocking || wallDist <= 0f)
            return;

        foreach (var solid in EnumerateBlocking())
            ProbeWallAgainst(solid, movementWorld, wallDist, ref againstLeft, ref againstRight);
    }

    /// <summary>贴近实心顶/底。</summary>
    internal static void ProbeVerticalContacts(Rect2 movementWorld, float wallDist, ref bool onGround, ref bool againstCeiling)
    {
        if (wallDist <= 0f)
            return;

        foreach (var solid in EnumerateBlocking())
            ProbeVerticalAgainst(solid, movementWorld, wallDist, ref onGround, ref againstCeiling);

        if (Data.JumpThrus.Count == 0)
            return;

        foreach (var platform in Data.JumpThrus)
        {
            var horizontalOverlap = movementWorld.Position.X < platform.End.X
                                   && movementWorld.End.X > platform.Position.X;
            if (!horizontalOverlap)
                continue;

            if (platform.Position.Y - movementWorld.End.Y <= wallDist
                && platform.Position.Y - movementWorld.End.Y >= -0.5f
                && movementWorld.End.Y <= platform.Position.Y + 0.5f)
                onGround = true;
        }
    }

    private static IEnumerable<Rect2> EnumerateBlocking()
    {
        foreach (var solid in Data.Solids)
            yield return solid;

        foreach (var solid in Data.Dynamics.Values)
            yield return solid;
    }

    private static void ProbeWallAgainst(
        Rect2 solid,
        Rect2 movementWorld,
        float wallDist,
        ref bool againstLeft,
        ref bool againstRight)
    {
        var verticalOverlap = movementWorld.Position.Y < solid.End.Y
                             && movementWorld.End.Y > solid.Position.Y;
        if (!verticalOverlap)
            return;

        if (movementWorld.Position.X - solid.End.X <= wallDist
            && movementWorld.Position.X - solid.End.X >= -0.5f
            && movementWorld.Position.X >= solid.End.X - 0.5f)
            againstLeft = true;

        if (solid.Position.X - movementWorld.End.X <= wallDist
            && solid.Position.X - movementWorld.End.X >= -0.5f
            && movementWorld.End.X <= solid.Position.X + 0.5f)
            againstRight = true;
    }

    private static void ProbeVerticalAgainst(
        Rect2 solid,
        Rect2 movementWorld,
        float wallDist,
        ref bool onGround,
        ref bool againstCeiling)
    {
        var horizontalOverlap = movementWorld.Position.X < solid.End.X
                               && movementWorld.End.X > solid.Position.X;
        if (!horizontalOverlap)
            return;

        if (solid.Position.Y - movementWorld.End.Y <= wallDist
            && solid.Position.Y - movementWorld.End.Y >= -0.5f
            && movementWorld.End.Y <= solid.Position.Y + 0.5f)
            onGround = true;

        if (movementWorld.Position.Y - solid.End.Y <= wallDist
            && movementWorld.Position.Y - solid.End.Y >= -0.5f
            && movementWorld.Position.Y >= solid.End.Y - 0.5f)
            againstCeiling = true;
    }
}
