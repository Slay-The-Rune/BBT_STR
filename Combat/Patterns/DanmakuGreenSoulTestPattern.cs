using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 绿魂短测试。矛从框外飞向中心，练习转盾；自动切绿魂。
/// <c>id=1000 d=0</c> 八边形参考线；<c>id=1001 d=0</c> 正方形参考线。
/// </summary>
internal static class DanmakuGreenSoulTestPattern
{
    internal const int PatternId = 1000;

    internal const int SquarePatternId = 1001;

    private const float CardinalSpeedPxPerSec = 168f;

    private const float FastSpeedPxPerSec = 198f;

    private const float DiagonalSpeedPxPerSec = 180f;

    private const float SpawnMarginPx = 28f;

    private const float DrainSeconds = 1.05f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        var soul = DanmakuGreenSoulTurn.FindActiveSoul() ?? arena.LocalSoul;
        field.BeginSimulation(enemy, soul);

        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

            var center = bounds.GetCenter();
            var radius = ComputeSpawnRadius(bounds);

            await SpawnFromAsync(field, enemy, center, radius, Vector2.Right, CardinalSpeedPxPerSec, damagePerBullet);
            await WaitGapAsync(0.72f);
            await SpawnFromAsync(field, enemy, center, radius, Vector2.Up, CardinalSpeedPxPerSec, damagePerBullet);
            await WaitGapAsync(0.72f);
            await SpawnFromAsync(field, enemy, center, radius, Vector2.Left, CardinalSpeedPxPerSec, damagePerBullet);
            await WaitGapAsync(0.72f);
            await SpawnFromAsync(field, enemy, center, radius, Vector2.Down, CardinalSpeedPxPerSec, damagePerBullet);
            await WaitGapAsync(0.42f);

            await SpawnFromAsync(field, enemy, center, radius, Vector2.Right, FastSpeedPxPerSec, damagePerBullet);
            await SpawnFromAsync(field, enemy, center, radius, Vector2.Left, FastSpeedPxPerSec, damagePerBullet);
            await WaitGapAsync(0.55f);

            if (DanmakuGreenSoulGameplay.GuideShape == DanmakuGreenSoulGuideShape.Square)
            {
                await SpawnFromAsync(field, enemy, center, radius, Vector2.Up, FastSpeedPxPerSec, damagePerBullet);
                await WaitGapAsync(0.55f);
                await SpawnFromAsync(field, enemy, center, radius, Vector2.Down, FastSpeedPxPerSec, damagePerBullet);
            }
            else
            {
                await SpawnFromAsync(field, enemy, center, radius, new Vector2(1f, -1f), DiagonalSpeedPxPerSec, damagePerBullet);
                await WaitGapAsync(0.55f);
                await SpawnFromAsync(field, enemy, center, radius, new Vector2(-1f, 1f), DiagonalSpeedPxPerSec, damagePerBullet);
            }

            await DanmakuFrameWait.WaitSecondsAsync(DrainSeconds);
        }
        finally
        {
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static Task SpawnFromAsync(
        DanmakuBulletField field,
        MonsterModel enemy,
        Vector2 center,
        float radius,
        Vector2 fromDir,
        float speed,
        int damage)
    {
        if (!IsBulletFieldActive(field))
            return Task.CompletedTask;

        var incoming = fromDir.LengthSquared() > 0.0001f ? fromDir.Normalized() : Vector2.Right;
        var travel = -incoming;
        var spawnCenter = center + incoming * radius;
        field.Spawn(DanmakuGreenSpearBullet.Create(spawnCenter, travel, speed, damage), enemy, "test.green.spear");
        return Task.CompletedTask;
    }

    private static async Task WaitGapAsync(float seconds)
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        await DanmakuFrameWait.WaitSecondsAsync(seconds);
    }

    private static float ComputeSpawnRadius(Rect2 bounds)
    {
        var half = bounds.Size * 0.5f;
        return Mathf.Max(half.X, half.Y) + SpawnMarginPx;
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
