using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

[HarmonyPatch]
internal static class OrbDamagePatch
{
    // Keep Unpowered intact and tag only the damage commands issued directly by an orb.
    internal const ValueProp OrbDamage = (ValueProp)(1 << 24);

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.AsyncMoveNext(AccessTools.Method(typeof(LightningOrb), "ApplyLightningDamage"));
        yield return AccessTools.AsyncMoveNext(AccessTools.Method(typeof(DarkOrb), nameof(DarkOrb.Evoke)));
        yield return AccessTools.AsyncMoveNext(AccessTools.Method(typeof(GlassOrb), nameof(GlassOrb.Passive)));
        yield return AccessTools.AsyncMoveNext(AccessTools.Method(typeof(GlassOrb), nameof(GlassOrb.Evoke)));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var single = AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Damage),
            [typeof(PlayerChoiceContext), typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(Creature)]);
        var multiple = AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Damage),
            [typeof(PlayerChoiceContext), typeof(IEnumerable<Creature>), typeof(decimal), typeof(ValueProp), typeof(Creature)]);
        var markSingle = AccessTools.Method(typeof(OrbDamagePatch), nameof(DamageSingleTarget));
        var markMultiple = AccessTools.Method(typeof(OrbDamagePatch), nameof(DamageMultipleTargets));

        foreach (var instruction in instructions)
        {
            if (instruction.Calls(single))
                instruction.operand = markSingle;
            else if (instruction.Calls(multiple))
                instruction.operand = markMultiple;

            yield return instruction;
        }
    }

    private static Task<IEnumerable<DamageResult>> DamageSingleTarget(
        PlayerChoiceContext choiceContext, Creature target, decimal amount, ValueProp props, Creature dealer) =>
        CreatureCmd.Damage(choiceContext, target, amount, props | OrbDamage, dealer);

    private static Task<IEnumerable<DamageResult>> DamageMultipleTargets(
        PlayerChoiceContext choiceContext, IEnumerable<Creature> targets, decimal amount, ValueProp props, Creature dealer) =>
        CreatureCmd.Damage(choiceContext, targets, amount, props | OrbDamage, dealer);
}
