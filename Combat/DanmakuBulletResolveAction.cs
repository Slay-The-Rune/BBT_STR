using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal static class DanmakuBulletResolveAction
{
    private static ActionQueueSet? _queue;

    internal static bool UsesActionQueue => RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    internal static void Register() =>
        CombatManager.Instance!.CombatSetUp += state =>
        {
            DanmakuCombatSession.For(state).RememberAttackers(state);
            EnsureActionHook();
        };

    internal static void EnsureActionHook()
    {
        var queue = RunManager.Instance?.ActionQueueSet;
        if (ReferenceEquals(_queue, queue))
            return;
        UnhookActionQueue();

        if (queue == null || !UsesActionQueue)
            return;

        _queue = queue;
        queue.ActionEnqueued += OnActionEnqueued;
    }

    internal static void UnhookActionQueue()
    {
        if (_queue == null)
            return;
        _queue.ActionEnqueued -= OnActionEnqueued;
        _queue = null;
    }

    internal static void TryResolveHit(DanmakuBullet bullet, ulong playerNetId, Creature target, MonsterModel attacker)
    {
        if (target.IsDead || bullet.HitPlayerNetIds.Contains(playerNetId))
            return;

        BBT_STR.Achievements.StrAchievementTracker.NotifyBulletCollision(playerNetId);
        if (UsesActionQueue)
            RequestEnqueue(bullet, target);
        else
            ApplyImmediate(bullet, playerNetId, target, attacker);
    }

    private static void RequestEnqueue(DanmakuBullet bullet, Creature target)
    {
        if (bullet.NetworkId is not { } id || target.Player is not { } player
            || RunManager.Instance?.NetService is not { IsConnected: true } net || player.NetId != net.NetId
            || GetCombat(id) is not { } state)
            return;

        EnsureActionHook();
        var applyDamage = bullet.Damage > 0 && !DanmakuInvulnerability.IsInvulnerable(target);
        var hits = DanmakuCombatSession.For(state).Hits;
        if (!hits.TryRequest(id, player.NetId, applyDamage))
            return;

        var snapshot = new DanmakuBulletHitSnapshot
        {
            Bullet = id,
            Damage = bullet.Damage,
            ApplyDamage = applyDamage,
            Indestructible = bullet.Indestructible,
            Effect = GetEffect(bullet),
        };

        try
        {
            RunManager.Instance!.ActionQueueSynchronizer.RequestEnqueue(new DanmakuBulletResolveGameAction(player, snapshot));
            if (applyDamage)
                DanmakuInvulnerability.BeginAfterHit(target);
        }
        catch
        {
            hits.Complete(id, player.NetId);
            throw;
        }
    }

    internal static async Task ApplyAsync(Player owner, DanmakuBulletHitSnapshot hit)
    {
        if (GetCombat(hit.Bullet) is not { } state)
            return;

        var session = DanmakuCombatSession.For(state);
        try
        {
            if (!ReferenceEquals(state.Players.FirstOrDefault(p => p.NetId == owner.NetId), owner)
                || !session.Hits.TryResolve(hit.Bullet, owner.NetId, hit.Indestructible))
                return;

            var bullet = DanmakuArenaHost.Arena?.BulletField.TryGetByNetworkId(hit.Bullet);
            if (bullet != null)
            {
                bullet.HitPlayerNetIds.Add(owner.NetId);
                if (!hit.Indestructible)
                    bullet.Consumed = true;
            }

            var target = owner.Creature;
            if (target.IsDead)
                return;

            var attacker = session.FindAttacker(state, hit.Bullet.Cast.Attacker);
            await ApplyContactEffectAsync(hit.Effect, target, attacker);
            if (!hit.ApplyDamage || hit.Damage <= 0 || attacker == null
                || hit.Effect is DanmakuBulletHitEffect.Infection or DanmakuBulletHitEffect.Slimed
                || !ReferenceEquals(state, CombatManager.Instance?.DebugOnlyGetState()))
                return;

            // The movement modifier belongs to the arena where the collision occurred.
            if (bullet != null && hit.Effect == DanmakuBulletHitEffect.AcidSlow)
                DanmakuAcidGoopBullet.OnHitPlayer(owner.NetId);

            var applied = await DanmakuBulletHit.TryApplyHitAsync(target, attacker, hit.Damage, trustNetworkApplyDamage: true);
            if (applied && hit.Effect == DanmakuBulletHitEffect.Wound)
                await DanmakuKnightToothBullet.GiveWoundOnHitAsync(target);
        }
        finally
        {
            session.Hits.Complete(hit.Bullet, owner.NetId);
        }
    }

    private static DanmakuBulletHitEffect GetEffect(DanmakuBullet bullet) =>
        bullet.TypeId switch
        {
            DanmakuMaggotBullet.TypeId => DanmakuBulletHitEffect.Infection,
            DanmakuSlimeGoopBullet.TypeId when DanmakuSlimeGoopBullet.IsStatus(bullet) => DanmakuBulletHitEffect.Slimed,
            DanmakuFlyconidSporeBullet.TypeId when bullet.FlyconidSporeRuntime?.Kind == DanmakuFlyconidSporeKind.Vulnerable =>
                DanmakuBulletHitEffect.Vulnerable,
            DanmakuFlyconidSporeBullet.TypeId when bullet.FlyconidSporeRuntime?.Kind == DanmakuFlyconidSporeKind.Frail =>
                DanmakuBulletHitEffect.Frail,
            DanmakuAcidGoopBullet.TypeId => DanmakuBulletHitEffect.AcidSlow,
            DanmakuKnightToothBullet.TypeId => DanmakuBulletHitEffect.Wound,
            _ => DanmakuBulletHitEffect.None,
        };

    private static Task ApplyContactEffectAsync(DanmakuBulletHitEffect effect, Creature target, MonsterModel? attacker) =>
        effect switch
        {
            DanmakuBulletHitEffect.Infection => DanmakuMaggotBullet.ApplyInfectionAsync(target),
            DanmakuBulletHitEffect.Slimed => DanmakuSlimeGoopBullet.ApplySlimedAsync(target),
            DanmakuBulletHitEffect.Vulnerable =>
                DanmakuFlyconidSporeBullet.ApplyStatusAsync(DanmakuFlyconidSporeKind.Vulnerable, target, attacker?.Creature),
            DanmakuBulletHitEffect.Frail =>
                DanmakuFlyconidSporeBullet.ApplyStatusAsync(DanmakuFlyconidSporeKind.Frail, target, attacker?.Creature),
            _ => Task.CompletedTask,
        };

    private static void ApplyImmediate(DanmakuBullet bullet, ulong playerNetId, Creature target, MonsterModel attacker)
    {
        bullet.HitPlayerNetIds.Add(playerNetId);
        if (!bullet.Indestructible)
            bullet.Consumed = true;

        var effect = GetEffect(bullet);
        TaskHelper.RunSafely(ApplyContactEffectAsync(effect, target, attacker));
        if (effect is DanmakuBulletHitEffect.Infection or DanmakuBulletHitEffect.Slimed
            || (bullet.TypeId == DanmakuFlyconidSporeBullet.TypeId && bullet.Damage <= 0)
            || DanmakuInvulnerability.IsInvulnerable(target))
            return;

        if (effect == DanmakuBulletHitEffect.AcidSlow)
            DanmakuAcidGoopBullet.OnHitPlayer(playerNetId);
        if (effect == DanmakuBulletHitEffect.Wound)
            TaskHelper.RunSafely(DanmakuKnightToothBullet.GiveWoundOnHitAsync(target));

        DanmakuInvulnerability.BeginAfterHit(target);
        TaskHelper.RunSafely(DanmakuBulletHit.TryApplyHitAsync(target, attacker, bullet.Damage, ignoreInvulnerability: true));
    }

    internal static Task WaitForPendingHitsAsync(CancellationToken cancellation) =>
        CombatManager.Instance?.DebugOnlyGetState() is { } state
            ? DanmakuCombatSession.For(state).Hits.WaitUntilDrainedAsync(cancellation)
            : Task.CompletedTask;

    private static void OnActionEnqueued(GameAction action)
    {
        if (action is DanmakuBulletResolveGameAction resolve && GetCombat(resolve.Hit.Bullet) is { } state)
            DanmakuCombatSession.For(state).Hits.MarkQueued(resolve.Hit.Bullet, resolve.OwnerId, resolve.Hit.ApplyDamage);
    }

    private static ICombatState? GetCombat(DanmakuBulletId bullet)
    {
        var state = CombatManager.Instance?.DebugOnlyGetState();
        return state != null && state.RoundNumber >= bullet.Cast.Round && DanmakuCombatId.From(state) == bullet.Cast.Combat
            ? state : null;
    }
}
