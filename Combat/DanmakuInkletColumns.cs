using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

internal enum DanmakuInkletStance
{
    Solo,
    Left,
    Center,
    Right,
}

/// <summary>一只墨宝这一招占用的竖列。坐标原点在可玩区中心，x 向右，y 向下。</summary>
internal readonly struct DanmakuInkletColumnLayout
{
    internal float PlayableWidth { get; init; }

    internal float PlayableHeight { get; init; }

    internal float SoulDiameter { get; init; }

    /// <summary>本回合出了 30/31/32 的墨宝数，不是存活数。</summary>
    internal int ParallelCount { get; init; }

    internal float Scale { get; init; }

    internal float ColumnWidth { get; init; }

    /// <summary>列中心 x（中心原点）。</summary>
    internal float CenterX { get; init; }

    internal DanmakuInkletStance Stance { get; init; }

    internal Rect2 Playable { get; init; }

    internal Vector2 ToArena(float centerOriginX, float centerOriginY) =>
        Playable.GetCenter() + new Vector2(centerOriginX, centerOriginY);
}

/// <summary>
/// 竖列分区。并行 pattern 在进 <see cref="DanmakuPhase"/> 之前同步 <see cref="Claim"/>，
/// 这样 <c>k</c> 在任一招的时间轴开始前就齐了。<c>id=31/32</c> 以后同样调用这里。
/// </summary>
internal static class DanmakuInkletColumns
{
    internal static readonly int[] CountingPatternIds = [30, 31, 32];

    private static readonly List<ColumnClaim> Claims = [];

    internal static void Claim(MonsterModel monster, int patternId)
    {
        ArgumentNullException.ThrowIfNull(monster);
        Release(monster);
        Claims.Add(new ColumnClaim(monster, patternId));
    }

    internal static void Release(MonsterModel monster)
    {
        if (monster == null)
            return;

        for (var i = Claims.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(Claims[i].Monster, monster))
                Claims.RemoveAt(i);
        }
    }

    internal static void Clear() => Claims.Clear();

    internal static DanmakuInkletColumnLayout Resolve(MonsterModel monster, Rect2 playable, DanmakuSoul? soul)
    {
        var width = Mathf.Max(1f, playable.Size.X);
        var height = Mathf.Max(1f, playable.Size.Y);
        var diameter = ReadSoulDiameter(soul);
        var parallel = CountParallel();
        if (parallel < 1)
            parallel = 1;

        var stance = ResolveStance(monster);
        float scale;
        float columnWidth;
        float centerX;
        if (parallel <= 1)
        {
            scale = 1f;
            columnWidth = width;
            centerX = 0f;
        }
        else
        {
            scale = 1f / 3f;
            columnWidth = width / 3f;
            centerX = stance switch
            {
                DanmakuInkletStance.Left => -width / 3f,
                DanmakuInkletStance.Right => width / 3f,
                _ => 0f,
            };
        }

        return new DanmakuInkletColumnLayout
        {
            PlayableWidth = width,
            PlayableHeight = height,
            SoulDiameter = diameter,
            ParallelCount = parallel,
            Scale = scale,
            ColumnWidth = columnWidth,
            CenterX = centerX,
            Stance = stance,
            Playable = playable,
        };
    }

    internal static float ReadSoulDiameter(DanmakuSoul? soul)
    {
        if (soul != null && GodotObject.IsInstanceValid(soul.Node))
        {
            var size = soul.GetHitbox().Size;
            var diameter = Mathf.Max(size.X, size.Y);
            if (diameter > 1f)
                return diameter;
        }

        return Mathf.Max(DanmakuSoul.HitboxSize.X, DanmakuSoul.HitboxSize.Y);
    }

    private static int CountParallel()
    {
        var count = 0;
        foreach (var claim in Claims)
        {
            if (Counts(claim.PatternId))
                count++;
        }

        return count;
    }

    private static bool Counts(int patternId)
    {
        foreach (var id in CountingPatternIds)
        {
            if (id == patternId)
                return true;
        }

        return false;
    }

    private static DanmakuInkletStance ResolveStance(MonsterModel monster)
    {
        if (monster is not Inklet self)
            return DanmakuInkletStance.Center;

        // 原版用 MiddleInklet 标中间那只，不靠名字猜。
        if (self.MiddleInklet)
            return DanmakuInkletStance.Center;

        var state = self.CombatState;
        if (state == null)
            return DanmakuInkletStance.Solo;

        Inklet? middle = null;
        var sides = new List<(Inklet Inklet, float X, int Index)>();
        var index = 0;
        foreach (var enemy in state.Enemies)
        {
            if (enemy.IsAlive && enemy.Monster is Inklet inklet)
            {
                if (inklet.MiddleInklet)
                    middle = inklet;
                else
                    sides.Add((inklet, ReadGlobalX(enemy), index));
            }

            index++;
        }

        if (sides.Count == 0)
            return DanmakuInkletStance.Solo;

        sides.Sort(static (a, b) =>
        {
            var byX = a.X.CompareTo(b.X);
            return byX != 0 ? byX : a.Index.CompareTo(b.Index);
        });

        var slot = -1;
        for (var i = 0; i < sides.Count; i++)
        {
            if (ReferenceEquals(sides[i].Inklet, self))
            {
                slot = i;
                break;
            }
        }

        if (slot < 0)
            return DanmakuInkletStance.Solo;

        if (middle != null)
        {
            var mine = sides[slot].X;
            var midX = ReadGlobalX(middle.Creature);
            if (Math.Abs(mine - midX) > 0.5f)
                return mine < midX ? DanmakuInkletStance.Left : DanmakuInkletStance.Right;
        }

        // 没有中间那只、又只剩一只侧翼：整框单列，站位不再分左右。
        // 中间还在但读不到坐标时，不走这条，改按遭遇顺序占左/右列，避免挤进中间列。
        if (sides.Count == 1 && middle == null)
            return DanmakuInkletStance.Solo;

        if (slot == 0)
            return DanmakuInkletStance.Left;

        return DanmakuInkletStance.Right;
    }

    private static float ReadGlobalX(MegaCrit.Sts2.Core.Entities.Creatures.Creature creature)
    {
        var node = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (node != null && GodotObject.IsInstanceValid(node))
            return node.GlobalPosition.X;

        return 0f;
    }

    private readonly struct ColumnClaim(MonsterModel monster, int patternId)
    {
        internal MonsterModel Monster { get; } = monster;

        internal int PatternId { get; } = patternId;
    }
}
