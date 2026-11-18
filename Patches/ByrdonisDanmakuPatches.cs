using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using BBT_STR.Compatibility;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Patches;

/// <summary>
/// 多尼斯异鸟飞扑改为蔚蓝地图弹幕 <c>id=56</c>。意图伤害 4。
/// <c>dm 998</c> 仍是同一套图。
/// </summary>
internal static class ByrdonisDanmakuMoves
{
    internal const int SwoopDanmakuPatternId = DanmakuCelesteMapPattern.PatternId;

    internal const int SwoopDamage = 4;

    internal static Task RunSwoop(Byrdonis byrdonis, IReadOnlyList<Creature> targets)
    {
        _ = targets;
        DanmakuSoulColorOverride.TrySet(DanmakuSoulColor.Blue);
        DanmakuCelesteMapPattern.InstantSpawn = true;
        var viewport = NGame.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);
        var scale = DanmakuCelesteSession.PickWorldScale(viewport);
        DanmakuBlueSoulGameplay.SetWorldScale(scale);
        DanmakuArenaHost.RequestOuterSize(DanmakuCelesteSession.ComputeOuterSize(scale));
        return DanmakuPhase.RunAsync(() =>
            DanmakuPatternResolver.RunForMoveAsync(byrdonis, SwoopDanmakuPatternId, SwoopDamage));
    }
}

[HarmonyPatch(typeof(Byrdonis), "SwoopDamage", MethodType.Getter)]
internal static class ByrdonisSwoopDamagePatch
{
    [HarmonyPostfix]
    private static void Postfix(ref int __result) => __result = ByrdonisDanmakuMoves.SwoopDamage;
}

/// <summary>去掉啃咬。飞扑之后仍是飞扑。</summary>
[HarmonyPatch(typeof(Byrdonis), "GenerateMoveStateMachine")]
internal static class ByrdonisOnlySwoopPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref MonsterMoveStateMachine __result)
    {
        if (__result.States.TryGetValue("SWOOP_MOVE", out var state) && state is MoveState swoop)
            swoop.FollowUpState = swoop;
    }
}

/// <summary>暂停菜单「保存并退出」时丢掉本场房间、钥匙和已收的蛋。</summary>
[HarmonyPatch]
internal static class ByrdonisSaveAndQuitClearsRoomPatch
{
    private static bool Prepare() => PauseMenuApi.SaveAndQuit != null;
    private static MethodBase TargetMethod() => PauseMenuApi.SaveAndQuit!;
    private static void Prefix() => DanmakuCelesteSession.ClearIfInByrdonisCombat();
}

[HarmonyPatch(typeof(Byrdonis), "SwoopMove")]
internal static class ByrdonisSwoopDanmakuPatch
{
    [HarmonyPrefix]
    private static bool Prefix(Byrdonis __instance, IReadOnlyList<Creature> targets, ref Task __result)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance))
            return true;

        __result = ByrdonisDanmakuMoves.RunSwoop(__instance, targets);
        return false;
    }
}
