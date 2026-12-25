using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕碰撞伤害入口；无敌期间不扣血（步骤 10 调用）。
/// </summary>
internal static class DanmakuBulletHit
{
    // The following squeeze can arrive before CreatureCmd.Damage finishes.
    // The collision owner plays its cue at contact, never on a late echo.
    internal static void NotifyNetworkContact(MonsterModel attacker)
    {
        if (attacker is KnowledgeDemon) DanmakuCombatSounds.PlayPressureHurt();
    }

    internal static async Task<bool> TryApplyHitAsync(
        Creature target,
        MonsterModel attacker,
        int damagePerBullet,
        bool trustNetworkApplyDamage = false,
        bool ignoreInvulnerability = false)
    {
        if (target.IsDead)
            return false;

        if (!trustNetworkApplyDamage && !ignoreInvulnerability && DanmakuInvulnerability.IsInvulnerable(target))
            return false;

        // 在 await 前同步上无敌（防御：即便调用方未先 BeginAfterHit，同帧第二发也会被挡）。
        if (!ignoreInvulnerability && !DanmakuInvulnerability.IsInvulnerable(target))
            DanmakuInvulnerability.BeginAfterHit(target);

        // FromMonster() 会锁定全体对手；弹幕为单玩家命中，走 CreatureCmd.Damage。
        if (attacker is KnowledgeDemon && !trustNetworkApplyDamage) DanmakuCombatSounds.PlayPressureHurt();
        var damageGeneration = DanmakuDeathSource.BeginDanmakuDamage();
        try
        {
            await CreatureCmd.Damage(
                new ThrowingPlayerChoiceContext(),
                target,
                damagePerBullet,
                ValueProp.Move,
                attacker.Creature,
                null,
                null);
        }
        finally
        {
            DanmakuDeathSource.EndDanmakuDamage(damageGeneration);
        }

        // 致死演出由 CreatureCmd.KillWithoutCheckingWinCondition 统一触发。

        if (attacker is not KnowledgeDemon) DanmakuCombatSounds.PlaySoulHurt();
        return true;
    }
}
