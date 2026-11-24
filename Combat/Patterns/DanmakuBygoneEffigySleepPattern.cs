using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=51</c>：旧日雕像「沉睡 / 苏醒」—
/// 沉睡 = <c>Effigy_0</c> + Undertale 式 Z；苏醒 = <c>Effigy_1</c>、无 Z。
/// </summary>
internal static class DanmakuBygoneEffigySleepPattern
{
    private const float PatternSeconds = 5.5f;

    private const float GroupGapSeconds = 0.4f;

    internal static Task RunAsync(MonsterModel enemy, int damagePerBullet) =>
        RunSleepAsync(enemy, damagePerBullet);

    internal static Task RunSleepAsync(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, wakeVariant: false);

    internal static Task RunWakeAsync(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, wakeVariant: true);

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, bool wakeVariant)
    {
        _ = damagePerBullet;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var rng = enemy.Rng;

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            var miniBullet = wakeVariant
                ? DanmakuEffigyMiniBullet.CreateWake(bounds)
                : DanmakuEffigyMiniBullet.CreateSleep(bounds);
            var mini = field.SpawnAt(miniBullet, enemy, "effigy.sleep.body", 0);
            if (mini == null)
                return;

            if (wakeVariant)
            {
                await RunIdleHoldAsync(field);
                return;
            }

            var elapsed = 0f;

            while (elapsed < PatternSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsBulletFieldActive(field))
                    break;

                var origin = DanmakuEffigyZSleepBullet.GetAnchorAboveMini(mini);
                for (var i = 0; i < DanmakuEffigyZSleepBullet.GroupSize; i++)
                    field.Spawn(DanmakuEffigyZSleepBullet.Create(origin, i, rng), enemy, "effigy.sleep.z");

                var groupEnd = elapsed + DanmakuEffigyZSleepBullet.GroupDurationSeconds;
                while (elapsed < groupEnd)
                {
                    await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                    if (!IsBulletFieldActive(field))
                        return;

                    elapsed += await DanmakuFrameWait.NextDeltaAsync();
                }

                if (elapsed >= PatternSeconds)
                    break;

                var gapEnd = elapsed + GroupGapSeconds;
                while (elapsed < gapEnd)
                {
                    await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                    if (!IsBulletFieldActive(field))
                        return;

                    elapsed += await DanmakuFrameWait.NextDeltaAsync();
                }
            }
        }
        finally
        {
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>苏醒：仅框底醒态小像，时长与沉睡档一致。</summary>
    private static async Task RunIdleHoldAsync(DanmakuBulletField field)
    {
        var elapsed = 0f;
        while (elapsed < PatternSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

            if (!IsBulletFieldActive(field))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
