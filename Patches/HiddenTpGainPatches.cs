using System.Threading.Tasks;
using BBT_STR.Combat;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

/// <summary>
/// 隐藏 TP。只在 TP 条已挂上的战斗里生效，不改卡面、关键词或 TP 条。
/// </summary>
internal static class HiddenTpGain
{
    /// <summary>玩家对敌人打出一次攻击伤害时获得的 TP 百分比。多段按段计。</summary>
    internal const float AttackHitTpPercent = 2f;

    /// <summary>玩家获得一次格挡（数量 &gt; 0，任意来源）时获得的 TP 百分比。</summary>
    internal const float BlockGainTpPercent = 2f;

    internal static async Task GrantAfterAsync(Task prior, Player player, float percent)
    {
        await prior;

        if (!DanmakuTpCardSupport.IsTpBarActive)
            return;

        DanmakuTpCardSupport.GainTpPercent(percent, player);
    }
}

/// <summary>
/// 每次攻击伤害结算给 +2% TP。
/// <para>
/// 攻击与掉血用伤害管线的带力攻击判定分开：<see cref="ValueProp.Move"/> 且不含
/// <see cref="ValueProp.Unpowered"/>，与 <c>ValuePropExtensions.IsPoweredAttack</c> 相同。
/// <c>DamageCmd.Attack</c> 的每一击都走这条属性，所以多段、群体、遗物和能力打出的攻击各算一次。
/// 毒、生命流失、荆棘等 Unpowered 伤害不计。直接 <c>CreatureCmd.Damage(ValueProp.Move)</c>
/// 也算带力攻击，和攻击命令是同一条修正管线（力量 / 虚弱 / 易伤）。
/// </para>
/// <para>
/// <see cref="DamageResult.TotalDamage"/> 是修正后的攻击量，含被格挡吸掉的部分；
/// 完全被格挡仍算一次。两者都是 0 则这次没有打出攻击伤害。
/// </para>
/// </summary>
[HarmonyPatch(
    typeof(Hook),
    nameof(Hook.AfterDamageGiven),
    typeof(PlayerChoiceContext),
    typeof(ICombatState),
    typeof(Creature),
    typeof(DamageResult),
    typeof(ValueProp),
    typeof(Creature),
    typeof(CardModel))]
internal static class HiddenTpAttackHitPatch
{
    [HarmonyPriority(Priority.Last)]
    [HarmonyPostfix]
    private static void Postfix(
        ref Task __result,
        Creature? dealer,
        DamageResult results,
        ValueProp props,
        Creature target)
    {
        if (!TryResolvePlayer(dealer, results, props, target, out var player))
            return;

        var prior = __result;
        __result = HiddenTpGain.GrantAfterAsync(prior, player, HiddenTpGain.AttackHitTpPercent);
    }

    private static bool TryResolvePlayer(
        Creature? dealer,
        DamageResult results,
        ValueProp props,
        Creature? target,
        out Player player)
    {
        player = null!;
        if (!DanmakuTpCardSupport.IsTpBarActive || dealer == null || target == null)
            return false;

        if (!IsPoweredAttack(props))
            return false;

        // Receiver 是这一下实际打中的生物。重定向到友方（例如 Osty）时不算打到敌人。
        if (dealer.Side != CombatSide.Player
            || target.Side != CombatSide.Enemy
            || results.Receiver.Side != CombatSide.Enemy)
            return false;

        if (results.TotalDamage <= 0m && results.UnblockedDamage <= 0m)
            return false;

        var owner = dealer.Player ?? dealer.PetOwner;
        if (owner == null)
            return false;

        player = owner;
        return true;
    }

    /// <summary>与游戏 <c>ValuePropExtensions.IsPoweredAttack</c> 相同：Move 且非 Unpowered。</summary>
    private static bool IsPoweredAttack(ValueProp props) =>
        props.HasFlag(ValueProp.Move) && !props.HasFlag(ValueProp.Unpowered);
}

/// <summary>
/// 玩家每获得一次格挡（最终数量 &gt; 0）+2% TP。卡牌、遗物、能力都走
/// <see cref="Hook.AfterBlockGained"/>，数量为修正后的值。0 或被减到 0 不计。
/// 只记在玩家本体上的格挡。
/// </summary>
[HarmonyPatch(
    typeof(Hook),
    nameof(Hook.AfterBlockGained),
    typeof(ICombatState),
    typeof(Creature),
    typeof(decimal),
    typeof(ValueProp),
    typeof(CardModel))]
internal static class HiddenTpBlockGainPatch
{
    [HarmonyPriority(Priority.Last)]
    [HarmonyPostfix]
    private static void Postfix(ref Task __result, Creature creature, decimal amount)
    {
        if (!DanmakuTpCardSupport.IsTpBarActive || amount <= 0m)
            return;

        var player = creature.Player;
        if (player == null)
            return;

        var prior = __result;
        __result = HiddenTpGain.GrantAfterAsync(prior, player, HiddenTpGain.BlockGainTpPercent);
    }
}
