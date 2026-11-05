using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Patches;

/// <summary>
/// 红宝石劫掠者弹幕化：36 挥舞（大力挥舞也用 36）、38 致命射击、39 殴打、40 装填、41 射击、42 追踪、43 放狗。id=37 已删除。
/// id=36 的弹道是 <c>obj_axebullet</c>（向左初速、向右重力、每 3 帧 45°）。
/// 默认红魂。不实现黄魂 / Big Shot。
/// 原版 <c>RubyRaidersNormal</c> 从五种里抽三只且不重复，抽法不改，只限制斧手不站第一格（见 <see cref="RubyRaidersFormationPatch"/>）。怒吼结算后全局 d+1。
/// </summary>
internal static class RubyRaiderDanmakuMoves
{
    internal const int SwingDamage = 5;

    internal const int SwingBlock = 5;

    internal const int HeavySwingDamage = 12;

    internal const int KillshotDamage = 10;

    internal const int BeatDamage = 7;

    internal const int ReloadBlock = 3;

    internal const int FireDamage = 14;

    /// <summary>放狗每记斩击。无进阶 4，致命敌人 5。</summary>
    internal static int HoundsDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, 5, 4);

    internal static void Apply(Harmony harmony)
    {
        Prefix(harmony, typeof(AxeRubyRaider), ["SwingMove"], nameof(SwingPrefix));
        Prefix(harmony, typeof(AxeRubyRaider), ["BigSwingMove", "HeavySwingMove"], nameof(HeavyPrefix));
        Prefix(harmony, typeof(AssassinRubyRaider), ["KillshotMove", "KillShotMove"], nameof(KillshotPrefix));
        Prefix(harmony, typeof(BruteRubyRaider), ["BeatMove", "PunchMove"], nameof(BeatPrefix));
        Postfix(harmony, typeof(BruteRubyRaider), ["ClapMove", "RoarMove", "BellowMove", "HowlMove"], nameof(ClapPostfix));
        Prefix(harmony, typeof(CrossbowRubyRaider), ["ReloadMove"], nameof(ReloadPrefix));
        Prefix(harmony, typeof(CrossbowRubyRaider), ["FireMove", "ShootMove", "FireBoltMove"], nameof(FirePrefix));
        Prefix(harmony, typeof(TrackerRubyRaider), ["TrackMove"], nameof(TrackPrefix));
        Prefix(harmony, typeof(TrackerRubyRaider), ["HoundsMove"], nameof(HoundsPrefix));
    }

    private static bool SwingPrefix(AxeRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RunSwing(__instance);
        return false;
    }

    private static bool HeavyPrefix(AxeRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RunHeavySwing(__instance);
        return false;
    }

    private static bool KillshotPrefix(AssassinRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(__instance, DanmakuRubyRaiderKillshotPattern.PatternId, KillshotDamage));
        return false;
    }

    private static bool BeatPrefix(BruteRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(__instance, DanmakuRubyRaiderBeatPattern.PatternId, BeatDamage));
        return false;
    }

    private static void ClapPostfix(BruteRubyRaider __instance, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return;

        var original = __result;
        __result = CountAfterClap(original);
    }

    private static bool ReloadPrefix(CrossbowRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RunReload(__instance);
        return false;
    }

    private static bool FirePrefix(CrossbowRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = RunFire(__instance);
        return false;
    }

    private static bool TrackPrefix(TrackerRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(__instance, DanmakuRubyRaiderTrackPattern.PatternId, 0));
        return false;
    }

    private static bool HoundsPrefix(TrackerRubyRaider __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        _ = targets;
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(
                __instance,
                DanmakuRubyRaiderHoundPattern.PatternId,
                RubyRaiderDanmakuMoves.HoundsDamage));
        return false;
    }

    private static async Task RunSwing(AxeRubyRaider raider)
    {
        await DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(raider, DanmakuRubyRaiderSwingPattern.PatternId, SwingDamage));
        if (!raider.Creature.IsAlive)
            return;

        await CreatureCmd.GainBlock(raider.Creature, SwingBlock, ValueProp.Move, null);
    }

    /// <summary>大力挥舞仍是 12 点攻势，不给格挡。弹幕沿用挥舞（id=36），不走已删除的 id=37。</summary>
    private static Task RunHeavySwing(AxeRubyRaider raider) =>
        DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(raider, DanmakuRubyRaiderSwingPattern.PatternId, HeavySwingDamage));

    /// <summary>装填不进弹场。调试覆盖别的 id 时才开框；格挡在弹场（或空场）之后结算。</summary>
    private static async Task RunReload(CrossbowRubyRaider raider)
    {
        if (DanmakuDebugOverride.HasPending)
        {
            await DanmakuPhase.RunAsync(() =>
                DanmakuPatternResolver.RunForMoveAsync(raider, DanmakuRubyRaiderReloadPattern.PatternId, 0));
        }
        else
        {
            await DanmakuRubyRaiderReloadPattern.RunDifficulty0Async(raider, 0);
        }

        if (!raider.Creature.IsAlive)
            return;

        // 空场：不打开战斗框。装填动画在空等里播完，整段对齐其它红宝石回合。
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/crossbow_ruby_raider/crossbow_ruby_raider_reload");
        var reloadAnim = CreatureCmd.TriggerAnim(raider.Creature, "Reload", DanmakuRubyRaiderPace.ReloadAnimSeconds);
        var held = 0f;
        while (held < DanmakuRubyRaiderPace.TurnSeconds)
        {
            if (!raider.Creature.IsAlive)
                return;

            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            held += await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        if (!raider.Creature.IsAlive)
            return;

        await reloadAnim;
        await CreatureCmd.GainBlock(raider.Creature, ReloadBlock, ValueProp.Move, null);
        SetCrossbowReloaded(raider, true);
    }

    private static async Task RunFire(CrossbowRubyRaider raider)
    {
        SetCrossbowReloaded(raider, false);
        await DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(raider, DanmakuRubyRaiderFirePattern.PatternId, FireDamage));
    }

    private static async Task CountAfterClap(Task original)
    {
        await original;
        DanmakuStrengthenCounter.Increment();
    }

    private static void SetCrossbowReloaded(CrossbowRubyRaider raider, bool value)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var property = raider.GetType().GetProperty("IsCrossbowReloaded", flags);
        if (property?.CanWrite == true)
        {
            property.SetValue(raider, value);
            return;
        }

        var field = raider.GetType().GetField("IsCrossbowReloaded", flags)
            ?? raider.GetType().GetField("_isCrossbowReloaded", flags)
            ?? raider.GetType().GetField("<IsCrossbowReloaded>k__BackingField", flags);
        if (field == null)
        {
            MainFile.Logger.Warn("CrossbowRubyRaider.IsCrossbowReloaded 未找到，装填后的空弩姿态可能不对。");
            return;
        }

        field.SetValue(raider, value);
    }

    private static void Prefix(Harmony harmony, Type owner, string[] names, string patchName)
    {
        var target = Find(owner, names);
        if (target == null)
        {
            MainFile.Logger.Error($"红宝石劫掠者未找到 {owner.Name} 招式：{string.Join("/", names)}");
            return;
        }

        harmony.Patch(target, prefix: new HarmonyMethod(typeof(RubyRaiderDanmakuMoves), patchName));
        MainFile.Logger.Info($"红宝石劫掠者已挂钩 {owner.Name}.{target.Name}");
    }

    private static void Postfix(Harmony harmony, Type owner, string[] names, string patchName)
    {
        var target = Find(owner, names);
        if (target == null)
        {
            MainFile.Logger.Error($"红宝石劫掠者未找到 {owner.Name} 招式：{string.Join("/", names)}");
            return;
        }

        harmony.Patch(target, postfix: new HarmonyMethod(typeof(RubyRaiderDanmakuMoves), patchName));
        MainFile.Logger.Info($"红宝石劫掠者已挂钩 {owner.Name}.{target.Name}");
    }

    private static MethodInfo? Find(Type owner, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var method = AccessTools.Method(owner, name);
            if (method != null)
                return method;
        }

        return null;
    }
}

/// <summary>
/// 无槽位遭遇按列表顺序从左往右排，第 0 位离玩家最近。斧手站那里时斧子出生点贴着框，没法躲。
/// 抽到斧手排第一就和第二格对调，斧手最近只到第二格。顺序是确定的，联机各端一致。
/// </summary>
[HarmonyPatch(typeof(RubyRaidersNormal), "GenerateMonsters")]
internal static class RubyRaidersFormationPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref IReadOnlyList<(MonsterModel, string?)> __result)
    {
        if (__result.Count < 2 || __result[0].Item1 is not AxeRubyRaider)
            return;

        var reordered = new List<(MonsterModel, string?)>(__result);
        (reordered[0], reordered[1]) = (reordered[1], reordered[0]);
        __result = reordered;
    }
}

[HarmonyPatch(typeof(AxeRubyRaider), "GenerateMoveStateMachine")]
internal static class AxeRubyRaiderIntentPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result) =>
        RubyRaiderIntentRewrite.ApplyAxe(__result);
}

[HarmonyPatch(typeof(AssassinRubyRaider), "GenerateMoveStateMachine")]
internal static class AssassinRubyRaiderIntentPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result) =>
        RubyRaiderIntentRewrite.ApplyAttack(__result, "KILL", RubyRaiderDanmakuMoves.KillshotDamage);
}

[HarmonyPatch(typeof(BruteRubyRaider), "GenerateMoveStateMachine")]
internal static class BruteRubyRaiderIntentPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result) =>
        RubyRaiderIntentRewrite.ApplyAttackAny(__result, ["BEAT", "PUNCH", "SLAM"], RubyRaiderDanmakuMoves.BeatDamage);
}

[HarmonyPatch(typeof(CrossbowRubyRaider), "GenerateMoveStateMachine")]
internal static class CrossbowRubyRaiderIntentPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result) =>
        RubyRaiderIntentRewrite.ApplyFire(__result);
}

[HarmonyPatch(typeof(TrackerRubyRaider), "GenerateMoveStateMachine")]
internal static class TrackerRubyRaiderIntentPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result) =>
        RubyRaiderIntentRewrite.ApplyTracker(__result);
}

internal static class RubyRaiderIntentRewrite
{
    private static readonly MethodInfo SetIntentsMethod =
        typeof(MoveState).GetProperty(nameof(MoveState.Intents))?.GetSetMethod(nonPublic: true)
        ?? throw new InvalidOperationException("MoveState.Intents setter is missing.");

    internal static void ApplyAxe(MonsterMoveStateMachine machine)
    {
        MoveState? swing1 = null;
        MoveState? swing2 = null;
        MoveState? heavy = null;
        foreach (var (key, state) in machine.States)
        {
            if (state is not MoveState move)
                continue;

            var id = key.ToUpperInvariant();
            if (id.Contains("BIG") || id.Contains("HEAVY"))
            {
                Set(move, new SingleAttackIntent(RubyRaiderDanmakuMoves.HeavySwingDamage));
                heavy = move;
                continue;
            }

            if (!id.Contains("SWING"))
                continue;

            Set(move, new SingleAttackIntent(RubyRaiderDanmakuMoves.SwingDamage), new DefendIntent());
            if (id.Contains('2'))
                swing2 = move;
            else
                swing1 = move;
        }

        if (swing1 == null || swing2 == null || heavy == null)
            return;

        swing1.FollowUpState = swing2;
        swing2.FollowUpState = heavy;
        heavy.FollowUpState = swing1;
    }

    internal static void ApplyAttack(MonsterMoveStateMachine machine, string token, int damage) =>
        ApplyAttackAny(machine, [token], damage);

    internal static void ApplyAttackAny(MonsterMoveStateMachine machine, string[] tokens, int damage)
    {
        foreach (var (key, state) in machine.States)
        {
            if (state is not MoveState move)
                continue;

            var id = key.ToUpperInvariant();
            if (tokens.Any(token => id.Contains(token)))
                Set(move, new SingleAttackIntent(damage));
        }
    }

    internal static void ApplyTracker(MonsterMoveStateMachine machine)
    {
        MoveState? track = null;
        MoveState? hounds = null;
        foreach (var (key, state) in machine.States)
        {
            if (state is not MoveState move)
                continue;

            var id = key.ToUpperInvariant();
            if (id.Contains("TRACK"))
            {
                track = move;
                continue;
            }

            if (!id.Contains("HOUND"))
                continue;

            hounds = move;
            Set(move, new SingleAttackIntent(RubyRaiderDanmakuMoves.HoundsDamage));
        }

        if (track == null || hounds == null)
            return;

        track.FollowUpState = hounds;
        hounds.FollowUpState = track;
    }

    internal static void ApplyFire(MonsterMoveStateMachine machine)
    {
        foreach (var (key, state) in machine.States)
        {
            if (state is not MoveState move)
                continue;

            var id = key.ToUpperInvariant();
            if (id.Contains("FIRE") || id.Contains("SHOOT"))
                Set(move, new SingleAttackIntent(RubyRaiderDanmakuMoves.FireDamage));
        }
    }

    private static void Set(MoveState move, params AbstractIntent[] intents) =>
        SetIntentsMethod.Invoke(move, [intents]);
}
