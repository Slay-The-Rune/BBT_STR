using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=46</c> <c>d=0</c> 甩动。场上还有别的怪物时，从自己和伙伴两侧把麻花尾勾到灵魂上；
/// 只有自己时，从离自己最近的框角朝框内扫大约 90°。
/// 规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 勾尾的伸出节奏沿用紧绕藤蔓。扫击的起势、扫过和收尾摘要没写秒数。
/// 伙伴那一侧的藤不造成第二次伤害，甩动仍是一下。
/// </summary>
internal static class DanmakuSlitheringStranglerLashPattern
{
    internal const int PatternId = 46;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            DanmakuSlitheringStrangler.PlayAttack(enemy, "Attack");
            var self = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            if (DanmakuSlitheringStrangler.HasLivingPartner(enemy))
                await RunHookAsync(field, bounds, enemy, self, Math.Max(0, damagePerBullet));
            else
                await RunSweepAsync(field, bounds, enemy, self, Math.Max(0, damagePerBullet));
        }
        finally
        {
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunHookAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        Vector2? selfField,
        int damage)
    {
        var selfSide = selfField is { } selfPoint
            ? DanmakuSlitheringStrangler.SideFromPoint(selfPoint, bounds)
            : DanmakuVineSide.Top;
        var partnerSide = selfSide;
        var partner = DanmakuSlitheringStrangler.NearestLivingPartner(enemy, selfField);
        if (partner?.Monster != null)
        {
            var partnerPoint = DanmakuRubyRaiderAnchors.TryCenterField(partner.Monster);
            if (partnerPoint is { } at)
                partnerSide = DanmakuSlitheringStrangler.SideFromPoint(at, bounds);
        }

        if (partnerSide == selfSide)
            partnerSide = DanmakuSlitheringStrangler.Opposite(selfSide);

        var aim = DanmakuSlitheringStrangler.AimAtSoul(bounds);
        SpawnHook(field, bounds, enemy, selfSide, 0.42f, aim, damage, graze: true);
        SpawnHook(field, bounds, enemy, partnerSide, 0.68f, aim, damage: 0, graze: false);

        var hot = DanmakuVineShamblerGraspingVinesConstants.TelegraphSeconds
            + DanmakuVineShamblerGraspingVinesConstants.GrowSeconds
            + DanmakuVineShamblerGraspingVinesConstants.HoldSeconds
            + 0.2f;
        await DanmakuVineShamblerGraspingVinesPattern.WaitWhileHotAsync(field, hot);
    }

    private static void SpawnHook(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        DanmakuVineSide side,
        float along,
        Vector2 aim,
        int damage,
        bool graze)
    {
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        var bullet = DanmakuVineShamblerGraspingVinesBullet.Create(bounds, side, along, aim, damage);
        DanmakuVineShamblerGraspingVinesBullet.ConfigureStrangler(bullet, chase: true, braid: true, constrictOnHit: 0);
        if (!graze)
            bullet.GrazePoints = 0f;

        DanmakuCombatSounds.PlayAlert();
        field.Spawn(bullet, enemy);
    }

    private static async Task RunSweepAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        Vector2? selfField,
        int damage)
    {
        DanmakuSlitheringStranglerBullets.PlanCornerSweep(
            bounds,
            selfField,
            out var pivot,
            out var start,
            out var sweep,
            out var length);
        var tail = DanmakuSlitheringStranglerBullets.CreateTail(pivot, start, sweep, length, damage);
        if (field.Spawn(tail, enemy) == null)
            return;

        var timeout = DanmakuSlitheringStranglerBullets.TailWindupSeconds
            + DanmakuSlitheringStranglerBullets.TailSweepSeconds
            + DanmakuSlitheringStranglerBullets.TailRecoverSeconds
            + 0.35f;
        var elapsed = 0f;
        while (elapsed < timeout)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            if (!field.AnyUnconsumed(bullet => ReferenceEquals(bullet, tail)))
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
