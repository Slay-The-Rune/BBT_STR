using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>通用弹幕命中。联机结算使用提交时的快照，并按战斗、招式、弹体和玩家去重。</summary>
internal static class DanmakuBulletResolveAction
{
    private static ActionQueueSet? _boundQueue;

    internal static bool UsesActionQueue =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        CombatManager.Instance.CombatSetUp += OnCombatSetUp;
    }

    internal static void TryResolveHit(
        DanmakuBullet bullet, ulong playerNetId, Creature target, MonsterModel attacker)
    {
        if (bullet.FogmogContact is { } fogmog)
        {
            fogmog.TryAccept(bullet, playerNetId, target);
            return;
        }

        if (target.IsDead || bullet.HitPlayerNetIds.Contains(playerNetId))
            return;

        if (bullet.SharedHitPlayers is { } shared
            && (shared.Contains(playerNetId) || (bullet.Damage > 0 && DanmakuInvulnerability.IsInvulnerable(target))))
            return;

        if (UsesActionQueue)
        {
            RequestEnqueue(bullet, playerNetId, target, attacker);
            return;
        }

        bullet.SharedHitPlayers?.Add(playerNetId);
        BBT_STR.Achievements.StrAchievementTracker.NotifyBulletCollision(playerNetId);
        ApplyImmediate(bullet, playerNetId, target, attacker);
    }

    private static void RequestEnqueue(DanmakuBullet bullet, ulong playerNetId, Creature target, MonsterModel attacker)
    {
        if (RunManager.Instance is not { NetService.IsConnected: true } run
            || target.Player is not { } player || player.NetId != playerNetId || !LocalContext.IsMe(player)
            || target.CombatState is not { } combat)
            return;

        if (bullet.NetworkKey is not { } key || attacker.Creature.CombatId is not uint attackerId)
        {
            bullet.HitPlayerNetIds.Add(playerNetId);
            MainFile.Logger.Warn($"弹幕 {bullet.TypeId} 缺少联机弹体或攻击者编号。");
            return;
        }

        var bite = bullet.TypeId == Patterns.DanmakuMyteProjectiles.BiteTypeId;
        var applyDamage = bullet.Damage > 0 && (bite || !DanmakuInvulnerability.IsInvulnerable(target));
        var hit = new DanmakuBulletResolveNetAction(
            key, combat.RoundNumber, attackerId, bullet.Damage, bullet.GraspingVinesRuntime?.ConstrictOnHit ?? 0,
            DanmakuBulletResolveNetAction.EffectFor(bullet), applyDamage,
            !bullet.Indestructible && !DanmakuRubyRaiderBullets.PersistsOnSoulHit(bullet));
        if (TryEnqueue(run, combat, player, attacker, hit))
        {
            bullet.SharedHitPlayers?.Add(playerNetId);
            BBT_STR.Achievements.StrAchievementTracker.NotifyBulletCollision(playerNetId);
        }
    }

    /// <summary>结算几何碰撞伤害，可在有效命中后向弃牌堆加入一张伤口而不弹出预览。</summary>
    internal static async Task ResolveContactAsync(
        Creature target, MonsterModel attacker, int damage, string site, uint ordinal,
        bool addWoundWithoutPreview = false, bool ignoreInvulnerability = false, bool reportMiss = false)
    {
        var effect = addWoundWithoutPreview ? DanmakuHitEffect.WoundWithoutPreview : DanmakuHitEffect.None;
        if (!UsesActionQueue)
        {
            if (await DanmakuBulletHit.TryApplyHitAsync(target, attacker, damage, ignoreInvulnerability: ignoreInvulnerability))
                await ApplyWoundEffectAsync(target, effect);
            return;
        }

        if (RunManager.Instance is not { NetService.IsConnected: true } run
            || target.Player is not { } player || !LocalContext.IsMe(player)
            || target.CombatState is not { } combat)
            return;

        // An attack that branches on actual block needs confirmation from the target even
        // when local invulnerability prevented damage. Other contacts still skip the action.
        var applyDamage = !target.IsDead && damage > 0 &&
            (ignoreInvulnerability || !DanmakuInvulnerability.IsInvulnerable(target));
        if (!applyDamage && !reportMiss)
            return;

        if (DanmakuBulletNetworkState.PatternEmission is not { } emission
            || attacker.Creature.CombatId is not uint attackerId)
        {
            MainFile.Logger.Warn($"碰撞 {site} 缺少联机施放或攻击者编号。");
            return;
        }

        var hit = new DanmakuBulletResolveNetAction(
            emission.Contact(site, ordinal), combat.RoundNumber, attackerId, damage, 0,
            effect, ApplyDamage: applyDamage, Consumes: false);
        TryEnqueue(run, combat, player, attacker, hit);
    }

    internal static async Task ResolveHopperAsync(Player owner, MonsterModel attacker, int damage, bool caught)
    {
        if (owner.Creature.IsDead || !LocalContext.IsMe(owner))
            return;
        if (!UsesActionQueue)
        {
            await Patterns.DanmakuHopperTheftPattern.StealAsync(attacker, owner);
            if (caught)
                await DanmakuBulletHit.TryApplyHitAsync(owner.Creature, attacker, damage, ignoreInvulnerability: true);
            return;
        }

        if (RunManager.Instance is { NetService.IsConnected: true } run && owner.Creature.CombatState is { } combat
            && attacker.Creature.CombatId is uint id && DanmakuBulletNetworkState.PatternEmission is { } emission)
        {
            var key = emission.Contact(Patterns.DanmakuHopperTheftPattern.Site, 0);
            TryEnqueue(run, combat, owner, attacker, new(key, combat.RoundNumber, id, caught ? damage : 0, 0,
                DanmakuHitEffect.HopperTheft, ApplyDamage: caught, Consumes: false));
        }
    }

    internal static Task BankEggAsync(Creature target, MonsterModel attacker, int entityId)
    {
        if (!UsesActionQueue)
            return DanmakuCelesteSession.AwardEggAsync(target, entityId);

        if (RunManager.Instance is { NetService.IsConnected: true } run
            && target.Player is { } player && LocalContext.IsMe(player)
            && target.CombatState is { } combat && attacker.Creature.CombatId is uint attackerId
            && DanmakuBulletNetworkState.PatternEmission is { } emission)
        {
            // Same pickup on two screens is a separate reward for each player.
            var key = emission.Contact("byrdonis.egg", (uint)entityId);
            TryEnqueue(run, combat, player, attacker, new DanmakuBulletResolveNetAction(
                key, combat.RoundNumber, attackerId, 0, 0, DanmakuHitEffect.ByrdonisEgg, false, false));
        }
        return Task.CompletedTask;
    }

    internal static void BreakDashWall(Creature target, MonsterModel attacker, int entityId)
    {
        if (!UsesActionQueue)
        {
            DanmakuCelesteSession.ConfirmDashWall(entityId);
            return;
        }

        if (RunManager.Instance is { NetService.IsConnected: true } run
            && target.Player is { } player && LocalContext.IsMe(player)
            && target.CombatState is { } combat && attacker.Creature.CombatId is uint attackerId
            && DanmakuBulletNetworkState.PatternEmission is { } emission)
        {
            // Unlike an egg this is one shared change, even on simultaneous dashes.
            var key = emission.Contact("byrdonis.dashBlock", (uint)entityId);
            TryEnqueue(run, combat, player, attacker, new DanmakuBulletResolveNetAction(
                key, combat.RoundNumber, attackerId, 0, 0, DanmakuHitEffect.ByrdonisDashWall, false, true));
        }
    }

    private static bool TryEnqueue(
        RunManager run, ICombatState combat, Player player, MonsterModel attacker, DanmakuBulletResolveNetAction hit)
    {
        EnsureActionHook();
        var network = DanmakuBulletNetworkState.For(combat);
        if (!network.TryRequest(hit.Bullet, hit.Round, player.NetId, hit.ApplyDamage))
            return false;

        network.RememberSource(attacker);

        try
        {
            if (hit.ApplyDamage)
                DanmakuInvulnerability.BeginAfterHit(player.Creature);
            run.ActionQueueSynchronizer.RequestEnqueue(new DanmakuBulletResolveGameAction(player, hit));
            return true;
        }
        catch
        {
            network.ClearRequest(hit.Bullet, hit.Round, player.NetId);
            throw;
        }
    }

    internal static async Task ApplyAsync(ICombatState combat, Player owner, DanmakuBulletResolveNetAction hit)
    {
        if (hit.Round < hit.Bullet.Cast.Round || hit.Damage < 0 || hit.Constrict < 0
            || !Enum.IsDefined(hit.Effect))
            return;

        var network = DanmakuBulletNetworkState.For(combat);
        var target = owner.Creature;
        if (hit.Effect == DanmakuHitEffect.HopperTheft &&
            (hit.Bullet.Cast.Pattern != Patterns.DanmakuHopperTheftPattern.PatternId ||
             hit.Bullet.Cast.Caster != hit.Attacker || hit.Bullet.Cast.Round != hit.Round ||
             combat.RoundNumber != hit.Round || hit.Bullet.Ordinal != 0 || hit.Consumes))
            return;
        if (hit.Effect == DanmakuHitEffect.ByrdonisDashWall)
        {
            var cast = hit.Bullet.Cast;
            if (hit.Round == combat.RoundNumber && cast.Round == hit.Round && cast.Caster == hit.Attacker
                && hit.SafeConsume && hit.Damage == 0 && hit.Constrict == 0
                && Patterns.DanmakuCelesteMapPattern.IsMapPattern(cast.Pattern)
                && network.TryApply(hit.Bullet, hit.Round, owner.NetId, consumes: true))
                DanmakuCelesteSession.ConfirmDashWall((int)hit.Bullet.Ordinal);
            return;
        }

        if (!network.TryApply(hit.Bullet, hit.Round, owner.NetId, hit.Consumes))
            return;

        var replica = DanmakuArenaHost.Arena?.BulletField.TryGetReplica(hit.Bullet);
        if (replica != null && replica.DamageSource?.Creature.CombatId == hit.Attacker
            && DanmakuBulletResolveNetAction.EffectFor(replica) == hit.Effect)
        {
            if (combat.RoundNumber == hit.Round)
            {
                replica.HitPlayerNetIds.Add(owner.NetId);
                DanmakuRubyRaiderBullets.OnSoulHit(replica, owner.NetId);
                if (hit.ApplyDamage && hit.Effect == DanmakuHitEffect.Acid)
                    DanmakuAcidGoopBullet.OnHitPlayer(owner.NetId);
            }

            if (hit.Consumes)
                replica.Consumed = true;
        }

        if (target.IsDead)
            return;

        if (hit.Effect == DanmakuHitEffect.ByrdonisEgg)
        {
            if (hit.Round == combat.RoundNumber && hit.Bullet.Cast.Round == hit.Round
                && hit.Bullet.Cast.Caster == hit.Attacker && !hit.ApplyDamage && !hit.Consumes
                && Patterns.DanmakuCelesteMapPattern.IsMapPattern(hit.Bullet.Cast.Pattern))
                await DanmakuCelesteSession.AwardEggAsync(target, (int)hit.Bullet.Ordinal);
            return;
        }

        if (hit.Effect == DanmakuHitEffect.Infection)
        {
            await DanmakuMaggotBullet.ApplyInfectionAsync(target);
            return;
        }
        if (hit.Effect == DanmakuHitEffect.Slime)
        {
            await DanmakuSlimeGoopBullet.ApplySlimedAsync(target);
            return;
        }

        var attacker = network.FindSource(combat, hit.Attacker);
        // Run both outcomes through the same ordered action. Swipe must precede any lethal retaliation.
        if (hit.Effect == DanmakuHitEffect.HopperTheft && attacker != null)
            await Patterns.DanmakuHopperTheftPattern.StealAsync(attacker, owner);
        if (hit.Effect == DanmakuHitEffect.Toxic)
        {
            if (attacker != null)
                Patterns.DanmakuMyteProjectiles.Grant(attacker, target);
            return;
        }

        if (hit.Effect == DanmakuHitEffect.Weak)
        {
            await ApplyWeakAsync(target, attacker?.Creature);
            return;
        }
        if (hit.Effect is DanmakuHitEffect.Frail or DanmakuHitEffect.Vulnerable)
        {
            var kind = hit.Effect == DanmakuHitEffect.Frail
                ? DanmakuFlyconidSporeKind.Frail
                : DanmakuFlyconidSporeKind.Vulnerable;
            await DanmakuFlyconidSporeBullet.ApplySporeAsync(kind, target, attacker?.Creature);
        }
        if (hit.Effect == DanmakuHitEffect.LouseWeb && hit.ApplyDamage)
            await DanmakuLouseWebHit.ApplyAsync(target, attacker?.Creature);
        if (hit.Constrict > 0)
            await DanmakuSlitheringStrangler.ApplyContactAsync(target, attacker?.Creature, hit.Constrict);
        if (!hit.ApplyDamage || hit.Damage <= 0)
            return;

        if (attacker == null)
        {
            MainFile.Logger.Error($"联机弹幕命中缺少攻击者 {hit.Attacker}，弹体 {hit.Bullet}。");
            return;
        }

        var damaged = await DanmakuBulletHit.TryApplyHitAsync(
            target, attacker, hit.Damage, trustNetworkApplyDamage: true);
        if (damaged && hit.Effect == DanmakuHitEffect.SludgeOil && !target.IsDead)
            await ApplyWeakAsync(target, attacker.Creature);
        if (damaged)
            await ApplyWoundEffectAsync(target, hit.Effect);
    }

    private static Task ApplyWoundEffectAsync(Creature target, DanmakuHitEffect effect) => effect switch
    {
        DanmakuHitEffect.Wound => DanmakuKnightToothBullet.ApplyWoundAsync(target),
        DanmakuHitEffect.WoundWithoutPreview => DanmakuKnightToothBullet.ApplyWoundAsync(target, preview: false),
        _ => Task.CompletedTask,
    };

    private static Task ApplyWeakAsync(Creature target, Creature? source) =>
        PowerCmd.Apply<WeakPower>(new ThrowingPlayerChoiceContext(), target, 1m, source, null);

    private static async Task ApplyOilAsync(Creature target, MonsterModel attacker, int damage)
    {
        // A fully blocked attack still counts. Invulnerability rejected the
        // contact before this point, and the caller already started hit grace.
        if (await DanmakuBulletHit.TryApplyHitAsync(target, attacker, damage, ignoreInvulnerability: true)
            && !target.IsDead)
            await ApplyWeakAsync(target, attacker.Creature);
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
            TaskHelper.RunSafely(DanmakuMaggotBullet.ApplyInfectionAsync(target));
            return;
        }

        if (bullet.TypeId == DanmakuSlimeGoopBullet.TypeId)
        {
            if (DanmakuSlimeGoopBullet.IsStatus(bullet))
            {
                TaskHelper.RunSafely(DanmakuSlimeGoopBullet.ApplySlimedAsync(target));
                return;
            }
        }

        if (bullet.TypeId == DanmakuFlyconidSporeBullet.TypeId)
        {
            DanmakuFlyconidSporeBullet.OnHitPlayer(bullet, target);
            if (bullet.Damage <= 0)
                return;
        }

        if (bullet.TypeId == DanmakuBulletResolveNetAction.WeakSpitTypeId)
        {
            TaskHelper.RunSafely(ApplyWeakAsync(target, attacker.Creature));
            return;
        }

        if (Patterns.DanmakuMyteProjectiles.IsToxic(bullet.TypeId))
        {
            Patterns.DanmakuMyteProjectiles.Grant(attacker, target);
            return;
        }

        if (bullet.TypeId == Patterns.DanmakuMyteProjectiles.BiteTypeId)
        {
            DanmakuInvulnerability.BeginAfterHit(target);
            MegaCrit.Sts2.Core.Helpers.TaskHelper.RunSafely(
                DanmakuBulletHit.TryApplyHitAsync(target, attacker, bullet.Damage, ignoreInvulnerability: true));
            return;
        }

        DanmakuSlitheringStrangler.TryApplyContact(bullet, target, alreadyConsumed: false);
        if ((bullet.GraspingVinesRuntime?.ConstrictOnHit ?? 0) > 0 && bullet.Damage <= 0)
            return;

        if (DanmakuInvulnerability.IsInvulnerable(target))
            return;

        if (bullet.TypeId == DanmakuLouseWebHit.TypeId)
            TaskHelper.RunSafely(DanmakuLouseWebHit.ApplyAsync(target, attacker.Creature));

        if (bullet.TypeId == DanmakuAcidGoopBullet.TypeId)
            DanmakuAcidGoopBullet.OnHitPlayer(playerNetId);

        if (bullet.TypeId == DanmakuKnightToothBullet.TypeId)
            DanmakuKnightToothBullet.GiveWoundOnHit(target, bullet.KnightToothRuntime?.PreviewWound != false);

        // 在异步扣血前立刻上无敌，避免同帧/紧邻帧第二发在 await Damage 完成前再次判伤。
        DanmakuInvulnerability.BeginAfterHit(target);
        if (bullet.TypeId == DanmakuBulletResolveNetAction.SludgeOilTypeId)
        {
            TaskHelper.RunSafely(ApplyOilAsync(target, attacker, bullet.Damage));
            return;
        }

        // 已在上方完成无敌判定并武装；此处忽略无敌检查以免挡掉本发扣血。
        MegaCrit.Sts2.Core.Helpers.TaskHelper.RunSafely(
            DanmakuBulletHit.TryApplyHitAsync(
                target,
                attacker,
                bullet.Damage,
                ignoreInvulnerability: true));
    }

    internal static void EnsureActionHook()
    {
        var queue = RunManager.Instance?.ActionQueueSet;
        if (ReferenceEquals(queue, _boundQueue))
            return;

        ClearQueueBinding();
        if (queue != null)
        {
            queue.ActionEnqueued += OnActionEnqueued;
            _boundQueue = queue;
        }
    }

    private static void OnActionEnqueued(GameAction action)
    {
        if (action is DanmakuBulletResolveGameAction resolve)
            resolve.TrackAccepted();
    }

    private static void OnCombatSetUp(ICombatState combat)
    {
        if (!UsesActionQueue)
            return;

        EnsureActionHook();
        DanmakuBulletNetworkState.For(combat);
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        DanmakuBulletNetworkState.EndCombat(room.CombatState);
        ClearQueueBinding();
    }

    internal static void ClearQueueBinding()
    {
        if (_boundQueue != null)
            _boundQueue.ActionEnqueued -= OnActionEnqueued;
        _boundQueue = null;
    }
}
