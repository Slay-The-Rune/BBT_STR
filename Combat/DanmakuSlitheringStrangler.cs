using System.Threading;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat;

/// <summary>
/// 蛇行扼杀者 44／45／46 共用的结算。
/// 规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 本环境读不到私有文档仓库，这里只放摘要里写死的数字。
/// </summary>
internal static class DanmakuSlitheringStrangler
{
    /// <summary>缠身。接触加的紧缠。</summary>
    internal const int ContactConstrict = 2;

    /// <summary>原版招式结束时挂的紧缠。弹幕版不再送这 3 层，只留碰到藤的那 2 层。</summary>
    internal const decimal MoveConstrict = 3m;

    /// <summary>重击原版格挡。反射读不到招式自己的数时用这个。</summary>
    internal const int ThwackBlockFallback = 5;

    private static int _attacks;

    /// <summary>缠身、重击、甩动的弹幕还在播。中史莱姆据此把射击一轮接一轮打到这次攻击结束。</summary>
    internal static bool IsAttacking => Volatile.Read(ref _attacks) > 0;

    internal static AttackScope BeginAttack() => new(true);

    internal readonly struct AttackScope : IDisposable
    {
        private readonly bool _active;

        internal AttackScope(bool active)
        {
            _active = active;
            if (active)
                Interlocked.Increment(ref _attacks);
        }

        public void Dispose()
        {
            if (_active)
                Interlocked.Decrement(ref _attacks);
        }
    }

    /// <summary>
    /// 这一轮里有一只扼杀者正要（或正在）甩动，而且要吊的就是 <paramref name="partner"/>。
    /// 伙伴自己的招式比扼杀者拽它早一点开始，要在开头就知道，不能等真被拽起来。
    /// </summary>
    internal static bool WillHangThisTurn(Creature partner)
    {
        var state = partner.CombatState ?? CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return false;

        foreach (var enemy in state.Enemies)
        {
            if (!IsLashing(enemy, out var strangler))
                continue;

            var target = NearestLivingPartner(strangler, DanmakuRubyRaiderAnchors.TryCenterField(strangler));
            if (ReferenceEquals(target, partner))
                return true;
        }

        return false;
    }

    private static bool IsLashing(Creature enemy, out MegaCrit.Sts2.Core.Models.Monsters.SlitheringStrangler strangler)
    {
        strangler = null!;
        if (!enemy.IsAlive || enemy.Monster is not MegaCrit.Sts2.Core.Models.Monsters.SlitheringStrangler s)
            return false;

        if (!DanmakuEnemyTurns.InProgress(enemy) && !s.IsPerformingMove)
            return false;

        if (s.NextMove?.Id is not ("LASH" or "LASH_RAND"))
            return false;

        strangler = s;
        return true;
    }

    internal static bool HasLivingPartner(MonsterModel self)
    {
        var state = self.CombatState ?? CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return false;

        foreach (var enemy in state.Enemies)
        {
            if (!enemy.IsAlive)
                continue;

            if (ReferenceEquals(enemy.Monster, self))
                continue;

            return true;
        }

        return false;
    }

    internal static Creature? NearestLivingPartner(MonsterModel self, Vector2? selfField)
    {
        var state = self.CombatState ?? CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return null;

        Creature? nearest = null;
        var nearestScore = float.MaxValue;
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.IsAlive || ReferenceEquals(enemy.Monster, self) || enemy.Monster == null)
                continue;

            var score = float.MaxValue;
            if (selfField is { } from)
            {
                var there = DanmakuRubyRaiderAnchors.TryCenterField(enemy.Monster);
                if (there is { } point)
                    score = from.DistanceSquaredTo(point);
            }

            if (nearest != null && score >= nearestScore)
                continue;

            nearest = enemy;
            nearestScore = score;
        }

        return nearest;
    }

    /// <summary>弹幕结束后照旧结算紧缠 3。人不在了就不挂。</summary>
    internal static async Task ApplyMoveConstrictAsync(MonsterModel enemy)
    {
        if (enemy.Creature.IsDead)
            return;

        var players = enemy.CombatState?.Players
            ?? CombatManager.Instance?.DebugOnlyGetState()?.Players;
        if (players == null)
            return;

        var choice = new ThrowingPlayerChoiceContext();
        foreach (var player in players)
        {
            if (player.Creature is not { IsDead: false } target)
                continue;

            await PowerCmd.Apply<ConstrictPower>(
                choice,
                target,
                MoveConstrict,
                enemy.Creature,
                null);
        }
    }

    internal static void TryApplyContact(DanmakuBullet? bullet, Creature creature, bool alreadyConsumed)
    {
        if (alreadyConsumed || bullet == null || creature.IsDead)
            return;

        if (bullet.GraspingVinesRuntime is not { ConstrictOnHit: > 0 } runtime)
            return;

        TaskHelper.RunSafely(ApplyContactAsync(creature, bullet.DamageSource?.Creature, runtime.ConstrictOnHit));
    }

    internal static Task ApplyContactAsync(Creature target, Creature? source, int amount) =>
        source == null || target.IsDead ? Task.CompletedTask : PowerCmd.Apply<ConstrictPower>(
            new ThrowingPlayerChoiceContext(),
            target,
            amount,
            source,
            null);

    internal static DanmakuVineSide SideFromPoint(Vector2 point, Rect2 bounds)
    {
        var left = bounds.Position.X - point.X;
        var right = point.X - bounds.End.X;
        var top = bounds.Position.Y - point.Y;
        var bottom = point.Y - bounds.End.Y;
        if (left > 0f || right > 0f || top > 0f || bottom > 0f)
        {
            if (left >= right && left >= top && left >= bottom)
                return DanmakuVineSide.Left;

            if (right >= top && right >= bottom)
                return DanmakuVineSide.Right;

            return top >= bottom ? DanmakuVineSide.Top : DanmakuVineSide.Bottom;
        }

        var delta = point - bounds.GetCenter();
        if (Mathf.Abs(delta.X) >= Mathf.Abs(delta.Y))
            return delta.X < 0f ? DanmakuVineSide.Left : DanmakuVineSide.Right;

        return delta.Y < 0f ? DanmakuVineSide.Top : DanmakuVineSide.Bottom;
    }

    internal static DanmakuVineSide Opposite(DanmakuVineSide side) =>
        side switch
        {
            DanmakuVineSide.Left => DanmakuVineSide.Right,
            DanmakuVineSide.Right => DanmakuVineSide.Left,
            DanmakuVineSide.Top => DanmakuVineSide.Bottom,
            _ => DanmakuVineSide.Top,
        };

    /// <summary>每根藤追一个还在场上的灵魂。只有一个时就是那一个。</summary>
    internal static DanmakuSoul? PickChaseSoul()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return null;

        DanmakuSoul? picked = null;
        var count = 0;
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            count++;
            if (Random.Shared.Next(count) == 0)
                picked = soul;
        }

        if (picked != null)
            return picked;

        var local = arena.LocalSoul;
        return local != null && GodotObject.IsInstanceValid(local.Node) ? local : null;
    }

    internal static void PlayAttack(MonsterModel enemy, string anim)
    {
        if (enemy.Creature.IsDead)
            return;

        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
        _ = CreatureCmd.TriggerAnim(enemy.Creature, anim, 0.2f);
    }
}
