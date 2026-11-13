using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕碰撞 Resolve：单机即时执行；多人本地检测后入 action 队列，全员幂等消弹 / 判伤。
/// 协作清弹：无敌者吃弹入队后，全员在 Resolve 时同步 <see cref="DanmakuBullet.Consumed"/>。
/// </summary>
internal static class DanmakuBulletResolveAction
{
    private static bool _actionHooked;

    internal static bool UsesActionQueue =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void TryResolveHit(
        DanmakuBullet bullet,
        ulong playerNetId,
        Creature target,
        MonsterModel attacker)
    {
        if (bullet.FogmogContact is { } fogmog)
        {
            fogmog.TryAccept(bullet, playerNetId, target);
            return;
        }

        if (target.IsDead)
            return;

        if (bullet.HitPlayerNetIds.Contains(playerNetId))
            return;

        BBT_STR.Achievements.StrAchievementTracker.NotifyBulletCollision(playerNetId);

        if (UsesActionQueue)
        {
            RequestEnqueue(bullet, playerNetId, target);
            return;
        }

        ApplyImmediate(bullet, playerNetId, target, attacker);
    }

    internal static void RequestEnqueue(DanmakuBullet bullet, ulong playerNetId, Creature target)
    {
        EnsureActionHook();

        var field = DanmakuArenaHost.Arena?.BulletField;
        if (field == null)
            return;

        if (!field.TryMarkPendingResolve(bullet.SpawnIndex, playerNetId))
        {
            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuBulletResolveAction.cs:RequestEnqueue",
                "pending resolve duplicate",
                new
                {
                    spawnIndex = bullet.SpawnIndex,
                    playerNetId,
                    netRole = RunManager.Instance?.NetService.Type.ToString(),
                    enemyBlock = TryGetDanmakuEnemyBlock(),
                },
                "C");
            #endregion
            return;
        }

        var player = target.Player;
        if (player == null)
        {
            field.CompletePendingResolve(bullet.SpawnIndex, playerNetId);
            return;
        }

        var applyDamage = bullet.Damage > 0
            && !DanmakuInvulnerability.IsInvulnerable(target);

        // 队友已无敌吃弹入队：本地不再排队扣血，等待全员同步消弹。
        if (applyDamage && field.HasPendingInvulnConsume(bullet.SpawnIndex))
        {
            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuBulletResolveAction.cs:RequestEnqueue",
                "skipped enqueue due to pending invuln consume",
                new
                {
                    spawnIndex = bullet.SpawnIndex,
                    playerNetId,
                    applyDamage,
                    netRole = RunManager.Instance?.NetService.Type.ToString(),
                    enemyBlock = TryGetDanmakuEnemyBlock(),
                },
                "A");
            #endregion
            field.CompletePendingResolve(bullet.SpawnIndex, playerNetId);
            return;
        }

        // 多人：入队即上无敌，避免同帧多弹各自 snapshot applyDamage=true。
        if (applyDamage)
            DanmakuInvulnerability.BeginAfterHit(target);

        #region agent log
        DanmakuSyncDebugLog.Write(
            "DanmakuBulletResolveAction.cs:RequestEnqueue",
            "enqueue resolve",
            new
            {
                spawnIndex = bullet.SpawnIndex,
                playerNetId,
                applyDamage,
                invuln = DanmakuInvulnerability.IsInvulnerable(target),
                bulletConsumed = bullet.Consumed,
                netRole = RunManager.Instance?.NetService.Type.ToString(),
                enemyBlock = TryGetDanmakuEnemyBlock(),
            },
            "A");
        #endregion

        RunManager.Instance!.ActionQueueSynchronizer.RequestEnqueue(
            new DanmakuBulletResolveGameAction(player, bullet.SpawnIndex, playerNetId, applyDamage));
    }

    internal static async Task ApplyAsync(uint spawnIndex, ulong hitterNetId, bool applyDamage)
    {
        var enemyBlockBefore = TryGetDanmakuEnemyBlock();
        var field = DanmakuArenaHost.Arena?.BulletField;
        field?.CompletePendingResolve(spawnIndex, hitterNetId);

        var bullet = field?.TryGetBySpawnIndex(spawnIndex);
        if (field?.HasResolvedHit(spawnIndex, hitterNetId) == true
            || bullet?.HitPlayerNetIds.Contains(hitterNetId) == true)
        {
            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuBulletResolveAction.cs:ApplyAsync",
                "early return duplicate hit",
                new
                {
                    spawnIndex,
                    hitterNetId,
                    applyDamage,
                    hasResolvedHit = field?.HasResolvedHit(spawnIndex, hitterNetId),
                    hitPlayerIds = bullet?.HitPlayerNetIds.Count,
                    netRole = RunManager.Instance?.NetService.Type.ToString(),
                    enemyBlockBefore,
                    enemyBlockAfter = TryGetDanmakuEnemyBlock(),
                },
                "C");
            #endregion
            field?.NotifyResolveCompleted(spawnIndex, applyDamage);
            return;
        }

        var creature = TryGetCreature(hitterNetId);
        if (creature == null)
        {
            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuBulletResolveAction.cs:ApplyAsync",
                "early return creature missing",
                new { spawnIndex, hitterNetId, applyDamage, netRole = RunManager.Instance?.NetService.Type.ToString() },
                "D");
            #endregion
            field?.NotifyResolveCompleted(spawnIndex, applyDamage);
            return;
        }

        var damage = bullet?.Damage ?? 0;
        if (damage <= 0 && field != null && field.TryGetDamageBySpawnIndex(spawnIndex, out var storedDamage))
            damage = storedDamage;

        var alreadyConsumed = bullet?.Consumed ?? false;
        var indestructible = bullet?.Indestructible ?? false;
        var persistOnHit = bullet != null && DanmakuRubyRaiderBullets.PersistsOnSoulHit(bullet);

        if (bullet != null && bullet.HitPlayerNetIds.Add(hitterNetId) && !alreadyConsumed)
            DanmakuRubyRaiderBullets.OnSoulHit(bullet, hitterNetId);

        field?.MarkResolvedHit(spawnIndex, hitterNetId);

        if (bullet != null && !indestructible && !persistOnHit && !alreadyConsumed)
            bullet.Consumed = true;

        try
        {
            if (bullet?.TypeId == DanmakuMaggotBullet.TypeId)
            {
                if (!alreadyConsumed && !creature.IsDead)
                    DanmakuMaggotBullet.OnHitPlayer(creature);

                return;
            }

            if (bullet?.TypeId == DanmakuSlimeGoopBullet.TypeId)
            {
                if (DanmakuSlimeGoopBullet.IsStatus(bullet))
                {
                    if (!alreadyConsumed && !creature.IsDead)
                        DanmakuSlimeGoopBullet.OnHitPlayer(bullet, creature);

                    return;
                }
            }

            if (bullet?.TypeId == DanmakuFlyconidSporeBullet.TypeId)
            {
                if (!alreadyConsumed && !creature.IsDead)
                    DanmakuFlyconidSporeBullet.OnHitPlayer(bullet, creature);

                if (damage <= 0)
                    return;
            }

            if (applyDamage)
                DanmakuSlitheringStrangler.TryApplyContact(bullet, creature, alreadyConsumed);

            if (!applyDamage || alreadyConsumed || creature.IsDead || damage <= 0)
            {
                #region agent log
                DanmakuSyncDebugLog.Write(
                    "DanmakuBulletResolveAction.cs:ApplyAsync",
                    "skip damage",
                    new
                    {
                        spawnIndex,
                        hitterNetId,
                        applyDamage,
                        alreadyConsumed,
                        creatureDead = creature.IsDead,
                        damage,
                        netRole = RunManager.Instance?.NetService.Type.ToString(),
                        enemyBlockBefore,
                        enemyBlockAfter = TryGetDanmakuEnemyBlock(),
                    },
                    "B");
                #endregion
                return;
            }

            var attacker = bullet?.DamageSource ?? TryResolveAttacker();
            if (attacker == null)
                return;

            if (bullet?.TypeId == DanmakuAcidGoopBullet.TypeId)
                DanmakuAcidGoopBullet.OnHitPlayer(hitterNetId);

            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuBulletResolveAction.cs:ApplyAsync",
                "before damage",
                new
                {
                    spawnIndex,
                    hitterNetId,
                    applyDamage,
                    damage,
                    targetHp = creature.CurrentHp,
                    netRole = RunManager.Instance?.NetService.Type.ToString(),
                    enemyBlockBefore,
                },
                "D");
            #endregion

            var hit = await DanmakuBulletHit.TryApplyHitAsync(
                creature,
                attacker,
                damage,
                trustNetworkApplyDamage: UsesActionQueue);
            if (hit && bullet?.TypeId == DanmakuKnightToothBullet.TypeId)
                DanmakuKnightToothBullet.GiveWoundOnHit(creature);

            #region agent log
            DanmakuSyncDebugLog.Write(
                "DanmakuBulletResolveAction.cs:ApplyAsync",
                "after damage",
                new
                {
                    spawnIndex,
                    hitterNetId,
                    applyDamage,
                    targetHp = creature.CurrentHp,
                    targetDead = creature.IsDead,
                    netRole = RunManager.Instance?.NetService.Type.ToString(),
                    enemyBlockBefore,
                    enemyBlockAfter = TryGetDanmakuEnemyBlock(),
                },
                "D");
            #endregion
        }
        finally
        {
            field?.NotifyResolveCompleted(spawnIndex, applyDamage);
        }
    }

    private static void ApplyImmediate(
        DanmakuBullet bullet,
        ulong playerNetId,
        Creature target,
        MonsterModel attacker)
    {
        var firstRubyHit = bullet.HitPlayerNetIds.Add(playerNetId);
        if (firstRubyHit)
            DanmakuRubyRaiderBullets.OnSoulHit(bullet, playerNetId);

        if (!bullet.Indestructible && !DanmakuRubyRaiderBullets.PersistsOnSoulHit(bullet))
            bullet.Consumed = true;

        if (bullet.TypeId == DanmakuMaggotBullet.TypeId)
        {
            DanmakuMaggotBullet.OnHitPlayer(target);
            return;
        }

        if (bullet.TypeId == DanmakuSlimeGoopBullet.TypeId)
        {
            if (DanmakuSlimeGoopBullet.IsStatus(bullet))
            {
                DanmakuSlimeGoopBullet.OnHitPlayer(bullet, target);
                return;
            }
        }

        if (bullet.TypeId == DanmakuFlyconidSporeBullet.TypeId)
        {
            DanmakuFlyconidSporeBullet.OnHitPlayer(bullet, target);
            if (bullet.Damage <= 0)
                return;
        }

        DanmakuSlitheringStrangler.TryApplyContact(bullet, target, alreadyConsumed: false);
        if ((bullet.GraspingVinesRuntime?.ConstrictOnHit ?? 0) > 0 && bullet.Damage <= 0)
            return;

        if (DanmakuInvulnerability.IsInvulnerable(target))
            return;

        if (bullet.TypeId == DanmakuAcidGoopBullet.TypeId)
            DanmakuAcidGoopBullet.OnHitPlayer(playerNetId);

        if (bullet.TypeId == DanmakuKnightToothBullet.TypeId)
            DanmakuKnightToothBullet.GiveWoundOnHit(target);

        // 在异步扣血前立刻上无敌，避免同帧/紧邻帧第二发在 await Damage 完成前再次判伤。
        DanmakuInvulnerability.BeginAfterHit(target);

        // 已在上方完成无敌判定并武装；此处忽略无敌检查以免挡掉本发扣血。
        MegaCrit.Sts2.Core.Helpers.TaskHelper.RunSafely(
            DanmakuBulletHit.TryApplyHitAsync(
                target,
                attacker,
                bullet.Damage,
                ignoreInvulnerability: true));
    }

    private static void EnsureActionHook()
    {
        if (_actionHooked)
            return;

        var run = RunManager.Instance;
        var actionQueueSet = run?.ActionQueueSet;

        if (actionQueueSet == null)
            return;

        actionQueueSet.ActionEnqueued += OnActionEnqueued;
        _actionHooked = true;
    }

    private static void OnActionEnqueued(GameAction action)
    {
        if (action is not DanmakuBulletResolveGameAction resolve)
            return;

        DanmakuArenaHost.Arena?.BulletField.NotifyResolveEnqueued(resolve.SpawnIndex, resolve.ApplyDamage);
    }

    private static void OnCombatEnded(CombatRoom _) => UnhookActionQueue();

    private static void UnhookActionQueue()
    {
        if (!_actionHooked)
            return;

        var actionQueueSet = RunManager.Instance?.ActionQueueSet;
        if (actionQueueSet != null)
            actionQueueSet.ActionEnqueued -= OnActionEnqueued;

        _actionHooked = false;
    }

    private static Creature? TryGetCreature(ulong playerNetId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        return combatState?.Players.FirstOrDefault(p => p.NetId == playerNetId)?.Creature;
    }

    private static MonsterModel? TryResolveAttacker()
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return null;

        foreach (var enemy in combatState.HittableEnemies)
        {
            if (DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster))
                return enemy.Monster;
        }

        return null;
    }

    private static decimal TryGetDanmakuEnemyBlock()
    {
        var attacker = TryResolveAttacker();
        return attacker?.Creature.Block ?? -1m;
    }
}
