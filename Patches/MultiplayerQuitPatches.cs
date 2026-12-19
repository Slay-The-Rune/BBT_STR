using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

// 主机可以在客机仍等待 EnterAct 的淡出时离开。此时直接拆掉 NRun 会让后续 ClearScreens 访问已释放的界面。
[HarmonyPatch]
internal static class MultiplayerStartupQuitPatch
{
    private sealed class Startup(Task task)
    {
        internal readonly Task Task = task;
        internal bool QuitPending;
    }

    private static readonly ConditionalWeakTable<RunState, Startup> Starts = new();

    [HarmonyPostfix, HarmonyPatch(typeof(NGame), nameof(NGame.StartNewMultiplayerRun))]
    private static void OnNewRun(Task __result) => Track(__result);

    [HarmonyPostfix, HarmonyPatch(typeof(NGame), nameof(NGame.LoadRun))]
    private static void OnLoadRun(Task __result) => Track(__result);

    private static void Track(Task task)
    {
        if (!task.IsCompleted && RunManager.Instance is { NetService.Type: NetGameType.Client } manager
            && manager.DebugOnlyGetState() is { } run)
            Starts.AddOrUpdate(run, new Startup(task));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RunManager), nameof(RunManager.LocalPlayerDisconnected))]
    private static bool OnDisconnect(RunManager __instance, NetErrorInfo info)
    {
        if (info.SelfInitiated || info.GetReason() != NetError.Quit || __instance.IsCleaningUp
            || __instance.NetService is not { Type: NetGameType.Client, IsConnected: false } net
            || __instance.DebugOnlyGetState() is not { } run
            || !Starts.TryGetValue(run, out var start))
            return true;
        if (start.QuitPending)
            return false;
        if (start.Task.IsCompleted)
            return true;

        start.QuitPending = true;
        TaskHelper.RunSafely(FinishQuitAsync(__instance, run, net, start, info));
        return false;
    }

    private static async Task FinishQuitAsync(RunManager manager, RunState run, INetGameService net,
        Startup start, NetErrorInfo info)
    {
        // 慢加载时提前超时仍会拆掉 EnterAct 需要的节点。启动异常由原版调用者处理，这里只观察完成状态。
        await start.Task.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!Starts.TryGetValue(run, out var current) || current != start)
            return;
        Starts.Remove(run);
        // 不可让旧的退出请求影响后来载入的跑局。
        if (!start.Task.IsCompletedSuccessfully || manager.IsCleaningUp || net.IsConnected
            || !ReferenceEquals(manager.NetService, net) || !ReferenceEquals(manager.DebugOnlyGetState(), run))
            return;
        manager.LocalPlayerDisconnected(info);
    }
}

// 退回菜单会隐藏地图，原版隐藏回调仍尝试向已经断开的主机上报绘图状态。
[HarmonyPatch]
internal static class DisconnectedMapDrawingPatch
{
    private static bool Prepare() =>
        AccessTools.Field(typeof(NMapDrawings), "_netService")?.FieldType == typeof(INetGameService);

    [HarmonyPrefix, HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.StopLineLocal))]
    private static bool StopLine(INetGameService? ____netService) =>
        ____netService is not { Type: NetGameType.Client, IsConnected: false };

    [HarmonyPrefix, HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.SetDrawingModeLocal))]
    private static bool SetMode(INetGameService? ____netService) => StopLine(____netService);
}
