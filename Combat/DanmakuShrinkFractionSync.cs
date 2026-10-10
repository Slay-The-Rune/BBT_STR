using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 多人弹末缩小：各端在 ShrinkMove 内上报本机比例，凑齐后再于同一招式内施加。
/// 避免额外 GameAction 晚于主机「敌方回合结束」checksum。
/// </summary>
internal static class DanmakuShrinkFractionSync
{
    private static INetGameService? _registeredNetService;

    private static readonly Dictionary<ulong, uint> Reports = new();

    private static HashSet<ulong>? _expected;

    private static TaskCompletionSource? _completed;

    internal static void Register()
    {
        EnsureNetHandlerRegistered();
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void EnsureNetHandlerRegistered() => TryRegisterNetHandler(force: false);

    internal static void ClearNetHandlerBinding() => _registeredNetService = null;

    internal static async Task CollectAndApplyAsync(IReadOnlyList<Creature> targets)
    {
        EnsureNetHandlerRegistered();

        var expected = new HashSet<ulong>();
        foreach (var target in targets)
        {
            if (target.IsDead)
                continue;
            var netId = target.Player?.NetId;
            if (netId != null)
                expected.Add(netId.Value);
        }

        Creature? localTarget = null;
        var localNetId = LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState())?.NetId;
        foreach (var target in targets)
        {
            if (target.Player?.NetId == localNetId)
            {
                localTarget = target;
                break;
            }
        }

        var localFraction = localTarget == null || localTarget.IsDead
            ? 0f
            : DanmakuShrinkPowerScaling.TryGetArenaShrinkFraction(localTarget);
        var localHundredths = DanmakuShrinkPowerScaling.QuantizeHundredths(localFraction);

        foreach (var stale in Reports.Keys.Where(id => !expected.Contains(id)).ToArray())
            Reports.Remove(stale);

        _expected = expected;
        _completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            if (localNetId != null)
                Record(localNetId.Value, localHundredths);

            var netService = RunManager.Instance?.NetService;
            if (netService is { IsConnected: true })
            {
                netService.SendMessage(new DanmakuShrinkReportMessage
                {
                    Hundredths = localHundredths,
                });
            }

            if (!HasAll())
                await _completed.Task;

            foreach (var netId in expected.OrderBy(id => id))
            {
                if (!Reports.TryGetValue(netId, out var hundredths))
                    continue;

                var player = FindPlayer(netId);
                if (player == null)
                    continue;

                await DanmakuShrinkPowerScaling.ApplyFromNetworkAsync(player, hundredths);
            }
        }
        catch (TaskCanceledException)
        {
            // 等待对端上报时战斗已结束。
        }
        finally
        {
            ResetSession();
        }
    }

    private static void OnCombatEnded(CombatRoom _) => ResetSession(cancelWait: true);

    private static void TryRegisterNetHandler(bool force)
    {
        var netService = RunManager.Instance?.NetService;
        if (netService == null)
            return;

        if (!force && ReferenceEquals(_registeredNetService, netService))
            return;

        netService.RegisterMessageHandler<DanmakuShrinkReportMessage>(OnReportReceived);
        _registeredNetService = netService;
    }

    private static void OnReportReceived(DanmakuShrinkReportMessage message, ulong senderId) =>
        Record(senderId, message.Hundredths);

    private static void Record(ulong netId, uint hundredths)
    {
        Reports[netId] = hundredths;
        if (HasAll())
            _completed?.TrySetResult();
    }

    private static bool HasAll() =>
        _expected != null && _expected.All(id => Reports.ContainsKey(id));

    private static Player? FindPlayer(ulong netId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return null;

        foreach (var player in combatState.Players)
        {
            if (player.NetId == netId)
                return player;
        }

        return null;
    }

    private static void ResetSession(bool cancelWait = false)
    {
        if (cancelWait)
            _completed?.TrySetCanceled();

        _expected = null;
        _completed = null;
        Reports.Clear();
    }
}
