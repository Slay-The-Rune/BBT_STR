using System.Diagnostics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>主机按施放收集比例，并广播所有端按同一顺序应用的结果。</summary>
internal static class DanmakuShrinkFractionSync
{
    private static readonly TimeSpan ReportTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ResultTimeout = TimeSpan.FromSeconds(25);

    private sealed class Battle(ICombatState combat)
    {
        internal ICombatState Combat { get; } = combat;
        internal CancellationTokenSource Cancellation { get; } = new();
        internal Dictionary<DanmakuCastId, Cast> Casts { get; } = [];
        internal Task LastApplication { get; set; } = Task.CompletedTask;
    }

    private sealed class Cast
    {
        internal Dictionary<ulong, uint> Reports { get; } = [];
        internal TaskCompletionSource<Creature> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Applied { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal CancellationToken MoveCancellation { get; set; }
        internal bool HasResult { get; set; }
    }

    private static INetGameService? _registeredNetService;
    private static Battle? _battle;

    internal static void Register() =>
        CombatManager.Instance!.CombatEnded += _ => ResetBattle();

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_registeredNetService, service))
            return;
        ClearNetHandlerBinding();

        if (service == null || !service.Type.IsMultiplayer())
            return;

        service.RegisterMessageHandler<DanmakuShrinkReportMessage>(OnReportReceived);
        service.RegisterMessageHandler<DanmakuShrinkResultMessage>(OnResultReceived);
        service.Disconnected += OnDisconnected;
        _registeredNetService = service;
    }

    internal static void ClearNetHandlerBinding()
    {
        if (_registeredNetService is { } service)
        {
            service.UnregisterMessageHandler<DanmakuShrinkReportMessage>(OnReportReceived);
            service.UnregisterMessageHandler<DanmakuShrinkResultMessage>(OnResultReceived);
            service.Disconnected -= OnDisconnected;
            _registeredNetService = null;
        }
        ResetBattle();
    }

    internal static DanmakuCastId? BeginCast(Creature attacker)
    {
        if (!DanmakuBulletResolveAction.UsesActionQueue
            || CombatManager.Instance?.DebugOnlyGetState() is not { } combat)
            return null;

        EnsureNetHandlerRegistered();
        var battle = EnsureBattle(combat);
        var id = DanmakuCombatSession.For(combat).BeginCast(combat, attacker);
        if (id is { } castId)
            GetOrCreateCast(battle, castId).MoveCancellation = DanmakuPhase.MoveCancellation;
        return id;
    }

    internal static async Task CollectAndApplyAsync(DanmakuCastId id, IReadOnlyList<Creature> targets, Creature applier)
    {
        var battle = _battle;
        if (battle == null || !battle.Casts.TryGetValue(id, out var cast))
            return;

        if (_registeredNetService is not { IsConnected: true } service)
            throw new OperationCanceledException("Disconnected before shrink could be synchronized.");

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            battle.Cancellation.Token, cast.MoveCancellation);
        var token = cancellation.Token;
        var expected = targets.Where(t => !t.IsDead && t.Player != null)
            .Select(t => t.Player!.NetId).Distinct().Order().ToArray();
        var localTarget = targets.FirstOrDefault(t => t.Player?.NetId == service.NetId && !t.IsDead);
        var localReport = localTarget == null ? 0u : DanmakuShrinkPowerScaling.QuantizeHundredths(
            DanmakuShrinkPowerScaling.TryGetArenaShrinkFraction(localTarget));

        cast.Ready.TrySetResult(applier);
        if (service is INetHostGameService host)
        {
            cast.Reports.TryAdd(service.NetId, localReport);
            var start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(start) < ReportTimeout
                && expected.Any(player => !cast.Reports.ContainsKey(player)
                    && (player == service.NetId || host.GetVersionInfoForPeer(player) != null)))
            {
                await Task.Delay(50, token);
            }

            token.ThrowIfCancellationRequested();
            var result = new DanmakuShrinkResultMessage
            {
                Cast = id,
                Results = expected.Select(player => (player, cast.Reports.GetValueOrDefault(player))).ToArray(),
            };
            service.SendMessage(result);
            AcceptResult(battle, cast, result);
        }
        else
        {
            service.SendMessage(new DanmakuShrinkReportMessage { Cast = id, Hundredths = localReport });
        }

        await cast.Applied.Task.WaitAsync(ResultTimeout, token);
    }

    private static void OnReportReceived(DanmakuShrinkReportMessage message, ulong senderId)
    {
        if (_registeredNetService?.Type != NetGameType.Host
            || !TryGetMessageCast(message.Cast, out var battle, out var cast)
            || cast.HasResult || !battle.Combat.Players.Any(p => p.NetId == senderId))
            return;

        cast.Reports.TryAdd(senderId, message.Hundredths);
    }

    private static void OnResultReceived(DanmakuShrinkResultMessage message, ulong senderId)
    {
        if (_registeredNetService is INetClientGameService client && client.NetClient?.HostNetId == senderId
            && TryGetMessageCast(message.Cast, out var battle, out var cast))
            AcceptResult(battle, cast, message);
    }

    private static void AcceptResult(Battle battle, Cast cast, DanmakuShrinkResultMessage message)
    {
        if (cast.HasResult)
            return;

        cast.HasResult = true;
        battle.LastApplication = ApplyResultAsync(battle.LastApplication, battle, cast, message);
        TaskHelper.RunSafely(battle.LastApplication);
    }

    private static async Task ApplyResultAsync(Task previous, Battle battle, Cast cast, DanmakuShrinkResultMessage message)
    {
        try
        {
            await previous;
            var applier = await cast.Ready.Task.WaitAsync(battle.Cancellation.Token);
            foreach (var (playerId, hundredths) in message.Results)
            {
                cast.MoveCancellation.ThrowIfCancellationRequested();
                battle.Cancellation.Token.ThrowIfCancellationRequested();
                if (battle.Combat.Players.FirstOrDefault(p => p.NetId == playerId) is { } player)
                    await DanmakuShrinkPowerScaling.ApplyFromNetworkAsync(player, hundredths, applier);
            }
            cast.Applied.TrySetResult();
        }
        catch (OperationCanceledException ex)
        {
            cast.Applied.TrySetCanceled(ex.CancellationToken);
        }
        catch (Exception ex)
        {
            cast.Applied.TrySetException(ex);
            throw;
        }
    }

    private static bool TryGetMessageCast(DanmakuCastId id, out Battle battle, out Cast cast)
    {
        cast = null!;
        battle = null!;
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null || DanmakuCombatId.From(combat) != id.Combat
            || combat.RoundNumber != id.Round || combat.CurrentSide != CombatSide.Enemy)
            return false;

        battle = EnsureBattle(combat);
        if (battle.Casts.TryGetValue(id, out var existing))
        {
            cast = existing;
            return !cast.MoveCancellation.IsCancellationRequested;
        }

        if (DanmakuCombatSession.For(combat).PeekCast(combat, id.Attacker) != id
            || !combat.Enemies.Any(e => e.CombatId == id.Attacker && e.Monster is MegaCrit.Sts2.Core.Models.Monsters.ShrinkerBeetle))
            return false;

        cast = GetOrCreateCast(battle, id);
        return true;
    }

    private static Battle EnsureBattle(ICombatState combat)
    {
        if (!ReferenceEquals(_battle?.Combat, combat))
        {
            ResetBattle();
            _battle = new Battle(combat);
        }
        return _battle!;
    }

    private static Cast GetOrCreateCast(Battle battle, DanmakuCastId id)
    {
        if (!battle.Casts.TryGetValue(id, out var cast))
            battle.Casts.Add(id, cast = new Cast());
        return cast;
    }

    private static void OnDisconnected(NetErrorInfo _) => ResetBattle();

    private static void ResetBattle()
    {
        var battle = _battle;
        _battle = null;
        battle?.Cancellation.Cancel();
    }
}
