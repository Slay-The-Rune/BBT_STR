using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 紫魂练习。<c>dm 1002 0</c> 三道横轨，<c>dm 1003 0</c> 四乘四格子。
/// 每一波留一条安全轨道，其余轨道上有弹从框外扫过。
/// </summary>
internal static class DanmakuPurpleSoulTestPattern
{
    private const string WhitePixelPath = "res://BBT_STR/images/danmaku/soul/orange/spr_pxwhite_0.png";

    private const float BulletSize = 16f;

    private const float BulletSpeed = 300f;

    private const float LeadSeconds = 0.45f;

    private const float GapSeconds = 0.95f;

    private const float DrainSeconds = 1.15f;

    private static readonly int[] SafeRails = [1, 0, 2, 1, 0, 2, 1, 2, 0];

    // false 留一行，true 留一列。数字是安全的那一行或那一列。
    private static readonly (bool Column, int Index)[] GridWaves =
    [
        (false, 1),
        (false, 0),
        (false, 3),
        (false, 2),
        (true, 1),
        (true, 0),
        (true, 3),
        (true, 2),
        (false, 0),
        (false, 3),
        (true, 2),
        (true, 1),
    ];

    private static Texture2D? _white;

    internal static Task RunRailsAsync(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, DanmakuPurpleSoulMode.Rails);

    internal static Task RunGridAsync(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, DanmakuPurpleSoulMode.Grid);

    private static async Task RunAsync(MonsterModel enemy, int damagePerBullet, DanmakuPurpleSoulMode mode)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Purple);
        DanmakuPurpleSoulGameplay.SetMode(mode);
        foreach (var bound in arena.Souls)
        {
            if (GodotObject.IsInstanceValid(bound.Node))
                bound.StampActiveSoulColor();
        }

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        var soul = arena.LocalSoul;
        field.BeginSimulation(enemy, soul);
        try
        {
            await WaitAsync(LeadSeconds);
            if (mode == DanmakuPurpleSoulMode.Rails)
                await RunRailsAsync(field, enemy, soul, bounds, damagePerBullet);
            else
                await RunGridAsync(field, enemy, soul, bounds, damagePerBullet);

            await WaitAsync(DrainSeconds);
        }
        finally
        {
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunRailsAsync(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSoul? soul,
        Rect2 bounds,
        int damage)
    {
        for (var wave = 0; wave < SafeRails.Length; wave++)
        {
            if (!IsBulletFieldActive(field) || soul == null)
                return;

            var fromLeft = wave % 2 == 0;
            for (var lane = 0; lane < DanmakuPurpleSoulMotion.RailCount; lane++)
            {
                if (lane == SafeRails[wave])
                    continue;

                if (!DanmakuPurpleSoulGameplay.TryGetPoint(soul, DanmakuPurpleSoulMode.Rails, 0, lane, out var point))
                    continue;

                var x = fromLeft ? bounds.Position.X - 28f : bounds.End.X + 28f;
                Shoot(field, enemy, damage, new Vector2(x, point.Y), new Vector2(fromLeft ? BulletSpeed : -BulletSpeed, 0f));
            }

            await WaitAsync(GapSeconds);
        }
    }

    private static async Task RunGridAsync(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSoul? soul,
        Rect2 bounds,
        int damage)
    {
        for (var wave = 0; wave < GridWaves.Length; wave++)
        {
            if (!IsBulletFieldActive(field) || soul == null)
                return;

            var (column, index) = GridWaves[wave];
            var fromStart = wave % 2 == 0;
            for (var lane = 0; lane < DanmakuPurpleSoulMotion.GridCount; lane++)
            {
                if (lane == index)
                    continue;

                Vector2 center;
                Vector2 velocity;
                if (column)
                {
                    if (!DanmakuPurpleSoulGameplay.TryGetPoint(soul, DanmakuPurpleSoulMode.Grid, lane, 0, out var point))
                        continue;

                    var y = fromStart ? bounds.Position.Y - 28f : bounds.End.Y + 28f;
                    center = new Vector2(point.X, y);
                    velocity = new Vector2(0f, fromStart ? BulletSpeed : -BulletSpeed);
                }
                else
                {
                    if (!DanmakuPurpleSoulGameplay.TryGetPoint(soul, DanmakuPurpleSoulMode.Grid, 0, lane, out var point))
                        continue;

                    var x = fromStart ? bounds.Position.X - 28f : bounds.End.X + 28f;
                    center = new Vector2(x, point.Y);
                    velocity = new Vector2(fromStart ? BulletSpeed : -BulletSpeed, 0f);
                }

                Shoot(field, enemy, damage, center, velocity);
            }

            await WaitAsync(GapSeconds);
        }
    }

    private static void Shoot(DanmakuBulletField field, MonsterModel enemy, int damage, Vector2 center, Vector2 velocity)
    {
        if (!IsBulletFieldActive(field))
            return;

        var visual = new Vector2(BulletSize, BulletSize);
        field.Spawn(new DanmakuBullet
        {
            TypeId = "purple_track_shot",
            Position = center - visual * 0.5f,
            Velocity = velocity,
            VisualSize = visual,
            HitboxSize = visual,
            TexturePath = WhitePixelPath,
            TextureOverride = WhitePixel(),
            Damage = damage,
            GrazePoints = 2f,
        }, enemy, "test.purple");
    }

    private static Texture2D? WhitePixel()
    {
        if (_white != null && GodotObject.IsInstanceValid(_white))
            return _white;

        if (!ResourceLoader.Exists(WhitePixelPath))
            return null;

        return _white = GD.Load<Texture2D>(WhitePixelPath);
    }

    private static async Task WaitAsync(float seconds)
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        await DanmakuFrameWait.WaitSecondsAsync(seconds);
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
