using System.Collections.Generic;
using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

/// <summary>
/// 蛇行扼杀者弹幕化。规格 tip <c>3769a39b741a317559859b104e7100a2eeb189e7</c>。
/// 只替换缠身、重击、甩动的演出。意图、遭遇和行动循环仍走原版。
/// </summary>
internal static class SlitheringStranglerDanmakuMoves
{
    internal static void Apply(Harmony harmony)
    {
        Prefix(harmony, ["ConstrictMove"], nameof(ConstrictPrefix));
        Prefix(harmony, ["ThwackMove", "TwackMove", "HeavyMove"], nameof(ThwackPrefix));
        Prefix(harmony, ["LashMove", "TailMove", "WhipMove"], nameof(LashPrefix));
    }

    private static bool ConstrictPrefix(SlitheringStrangler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuSlitheringStranglerConstrictPattern.PatternId,
                0));
        return false;
    }

    private static bool ThwackPrefix(SlitheringStrangler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        var damage = ReadInt(
            __instance,
            ["ThwackDamage", "TwackDamage", "HeavyDamage"],
            AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 8, 7));
        var block = ReadInt(
            __instance,
            ["ThwackBlock", "TwackBlock", "BlockGain"],
            DanmakuSlitheringStrangler.ThwackBlockFallback);
        __result = DanmakuPhase.RunAsync(async () =>
        {
            await DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuSlitheringStranglerThwackPattern.PatternId,
                damage);
            if (!__instance.Creature.IsDead)
                await CreatureCmd.GainBlock(__instance.Creature, block, ValueProp.Move, null);
        });
        return false;
    }

    private static bool LashPrefix(SlitheringStrangler __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        _ = targets;
        var damage = ReadInt(
            __instance,
            ["LashDamage", "TailDamage", "WhipDamage"],
            AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 13, 12));
        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuSlitheringStranglerLashPattern.PatternId,
                damage));
        return false;
    }

    private static int ReadInt(SlitheringStrangler monster, IReadOnlyList<string> names, int fallback)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = monster.GetType();
        foreach (var name in names)
        {
            var property = type.GetProperty(name, flags);
            if (property?.GetValue(monster) is int propertyValue)
                return propertyValue;

            var field = type.GetField(name, flags);
            if (field?.GetValue(monster) is int fieldValue)
                return fieldValue;

            var method = type.GetMethod(name, flags, binder: null, Type.EmptyTypes, modifiers: null);
            if (method?.Invoke(monster, null) is int methodValue)
                return methodValue;
        }

        return fallback;
    }

    private static void Prefix(Harmony harmony, string[] names, string patchName)
    {
        var target = Find(names);
        if (target == null)
        {
            MainFile.Logger.Error($"蛇行扼杀者未找到招式：{string.Join("/", names)}");
            return;
        }

        harmony.Patch(target, prefix: new HarmonyMethod(typeof(SlitheringStranglerDanmakuMoves), patchName));
        MainFile.Logger.Info($"蛇行扼杀者已挂钩 {target.Name}");
    }

    private static MethodInfo? Find(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var method = AccessTools.Method(typeof(SlitheringStrangler), name);
            if (method != null)
                return method;
        }

        return null;
    }
}
