using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=44</c> <c>d=0</c> 缠身。六根红蛇皮麻花从各边伸向灵魂。
/// 预瞄和伸出的前半段都跟着灵魂此刻的位置（不预判），伸到一半才定住，定住后那一小段才是躲开的窗口。
/// 藤能伸过框。碰到加 2 点紧缠。弹幕结束后不再另挂紧缠。
/// </summary>
internal static class DanmakuSlitheringStranglerConstrictPattern
{
    internal const int PatternId = 44;

    private const int VineCount = 6;

    /// <summary>预瞄线出现到开始伸。这段全程跟着灵魂。</summary>
    private const float TelegraphSeconds = 0.5f;

    /// <summary>从预瞄开始算。比预瞄长，所以伸出的前一小段仍跟着，之后才定住。</summary>
    private const float LockAfterSeconds = 0.64f;

    private const float GrowSeconds = 0.28f;

    private const float HoldSeconds = 0.38f;

    /// <summary>藤尖离根最远的距离。默认框内宽 336，能伸到对面墙前。</summary>
    private const float MaxReachPx = 320f;

    /// <summary>下一根在上一根还停着的时候就开始预瞄，场上经常有一根已定住、一根还在跟。</summary>
    private const float StaggerSeconds = 0.95f;

    private const float LifeSeconds =
        TelegraphSeconds
        + GrowSeconds
        + HoldSeconds
        + DanmakuVineShamblerGraspingVinesConstants.SnapSeconds
        + DanmakuVineShamblerGraspingVinesConstants.DebrisSeconds;

    private const float DrainTimeoutSeconds = LifeSeconds + 0.7f;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            DanmakuSlitheringStrangler.PlayAttack(enemy, "Constrict");
            var slots = ShuffledSlots();
            for (var i = 0; i < VineCount && i < slots.Length; i++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                var soul = DanmakuSlitheringStrangler.PickChaseSoul();
                var aim = soul != null && GodotObject.IsInstanceValid(soul.Node)
                    ? soul.GetTrailSampleCenter()
                    : bounds.GetCenter();
                var bullet = DanmakuVineShamblerGraspingVinesBullet.Create(
                    bounds,
                    slots[i].Side,
                    slots[i].Along,
                    aim,
                    0);
                DanmakuVineShamblerGraspingVinesBullet.ConfigureStrangler(
                    bullet,
                    chase: true,
                    braid: true,
                    DanmakuSlitheringStrangler.ContactConstrict,
                    soul);
                DanmakuVineShamblerGraspingVinesBullet.ConfigureTiming(
                    bullet,
                    TelegraphSeconds,
                    LockAfterSeconds,
                    GrowSeconds,
                    HoldSeconds,
                    MaxReachPx,
                    lead: false);
                DanmakuCombatSounds.PlayAlert();
                if (field.SpawnAt(bullet, enemy, "strangler.constrict.vine", (uint)i) == null)
                    break;

                if (i + 1 < VineCount)
                    await WaitSecondsAsync(field, StaggerSeconds);
            }

            await DrainAsync(field);
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static DanmakuVineSpawnSlot[] ShuffledSlots()
    {
        var source = DanmakuVineShamblerGraspingVinesConstants.Slots;
        var slots = new DanmakuVineSpawnSlot[source.Length];
        Array.Copy(source, slots, source.Length);
        var rng = DanmakuPatternRandom.Create("strangler.constrict.slots");
        for (var i = slots.Length - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (slots[i], slots[j]) = (slots[j], slots[i]);
        }

        for (var i = 1; i < slots.Length; i++)
        {
            if (slots[i].Side != slots[i - 1].Side)
                continue;

            for (var j = i + 1; j < slots.Length; j++)
            {
                if (slots[j].Side == slots[i - 1].Side)
                    continue;

                (slots[i], slots[j]) = (slots[j], slots[i]);
                break;
            }
        }

        return slots;
    }

    private static async Task DrainAsync(DanmakuBulletField field)
    {
        var elapsed = 0f;
        while (elapsed < DrainTimeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(static bullet => bullet.TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static async Task WaitSecondsAsync(DanmakuBulletField field, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
