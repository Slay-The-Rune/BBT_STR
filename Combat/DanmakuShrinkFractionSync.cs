using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>缩小按施放收集上报，由主机确定数值与结算顺序。</summary>
internal static class DanmakuShrinkFractionSync
{
    private static readonly TimeSpan HostReportLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ClientResultLimit = TimeSpan.FromSeconds(30);

    private static INetGameService? _netService;
    private static CombatCasts? _current;

    internal static void Register()
    {
        EnsureNetHandlerRegistered();
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_netService, service))
            return;

        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() != true)
            return;

        _netService = service;
        service.RegisterMessageHandler<DanmakuShrinkReportMessage>(OnReport);
        service.RegisterMessageHandler<DanmakuShrinkResultMessage>(OnResult);
        service.Disconnected += OnDisconnected;
    }

    internal static void ClearNetHandlerBinding()
    {
        CancelCurrentCombat();
        if (_netService is not { } service)
            return;

        _netService = null;
        service.UnregisterMessageHandler<DanmakuShrinkReportMessage>(OnReport);
        service.UnregisterMessageHandler<DanmakuShrinkResultMessage>(OnResult);
        service.Disconnected -= OnDisconnected;
    }

    internal static Cast? Begin(Creature applier)
    {
        if (!DanmakuBulletResolveAction.UsesActionQueue)
            return null;

        EnsureNetHandlerRegistered();
        if (_netService is not { IsConnected: true })
            return null;

        var combat = applier.CombatState ?? throw new InvalidOperationException("缩小施放缺少战斗状态。");
        var source = applier.CombatId ?? throw new InvalidOperationException("缩小施放缺少怪物编号。");
        var location = RunManager.Instance!.DebugOnlyGetState()?.RunLocation
            ?? throw new InvalidOperationException("缩小施放缺少跑局位置。");
        var casts = GetCombatCasts(combat);
        var sequence = casts.NextSequence.GetValueOrDefault(source);
        var id = new DanmakuShrinkCastId(location, combat.RoundNumber, source, sequence);
        casts.NextSequence[source] = sequence + 1;
        return casts.GetOrCreate(id);
    }

    internal static async Task CollectAndApplyAsync(Cast? cast, IReadOnlyList<Creature> targets, Creature applier)
    {
        if (cast == null || cast.Owner.Token.IsCancellationRequested
            || _netService is not { IsConnected: true } service)
            return;

        var localTarget = targets.FirstOrDefault(target => target.Player?.NetId == service.NetId && !target.IsDead);
        var localFraction = localTarget == null ? 0f : DanmakuShrinkPowerScaling.TryGetArenaShrinkFraction(localTarget);
        var localHundredths = DanmakuShrinkPowerScaling.QuantizeHundredths(localFraction);

        try
        {
            if (service.Type == NetGameType.Host)
            {
                if (localTarget != null)
                    cast.RecordReport(service.NetId, localHundredths);

                await PublishHostResultAsync(cast, service, targets);
            }
            else if (localTarget != null && !cast.Result.Task.IsCompleted)
            {
                service.SendMessage(new DanmakuShrinkReportMessage(cast.Id, localHundredths));
            }

            Resolution resolution;
            try
            {
                resolution = await cast.Result.Task.WaitAsync(ClientResultLimit, cast.Owner.Token);
                await resolution.Previous.WaitAsync(ClientResultLimit, cast.Owner.Token);
            }
            catch (TimeoutException)
            {
                MainFile.Logger.Error($"缩小结算没有在期限内完成，当前施放 {cast.Id}。");
                if (service.IsConnected && ReferenceEquals(_netService, service))
                    service.Disconnect(NetError.StateDivergence);
                throw;
            }
            foreach (var entry in resolution.Entries)
            {
                cast.Owner.Token.ThrowIfCancellationRequested();
                var player = cast.Owner.Combat.Players.FirstOrDefault(candidate => candidate.NetId == entry.PlayerId);
                if (player != null)
                    await DanmakuShrinkPowerScaling.ApplyFromNetworkAsync(player, entry.Hundredths, applier);
            }
        }
        catch (OperationCanceledException) when (cast.Owner.Token.IsCancellationRequested)
        {
            // 战斗切换或断线时，结束当前施放的等待。
        }
    }

    private static async Task PublishHostResultAsync(Cast cast, INetGameService host, IReadOnlyList<Creature> targets)
    {
        var lobby = RunManager.Instance?.RunLobby;
        cast.Expected = targets.Where(target => !target.IsDead)
            .Select(target => target.Player?.NetId)
            .OfType<ulong>()
            .Distinct()
            .Order()
            .ToArray();
        cast.Lobby = lobby;

        void OnDeparture(ulong _) => cast.CheckQuorum();
        if (lobby != null)
            lobby.RemotePlayerDisconnected += OnDeparture;
        try
        {
            cast.CheckQuorum();
            try
            {
                await cast.ReportsReady.Task.WaitAsync(HostReportLimit, cast.Owner.Token);
            }
            catch (TimeoutException)
            {
                MainFile.Logger.Warn($"缩小上报超时，缺席玩家按 0 结算，当前施放 {cast.Id}。");
            }

            cast.Owner.Token.ThrowIfCancellationRequested();
            var entries = cast.Expected.Select(
                id => new DanmakuShrinkResultEntry(id, cast.Reports.GetValueOrDefault(id))).ToArray();
            host.SendMessage(new DanmakuShrinkResultMessage(cast.Id, entries));
            cast.AcceptResult(entries);
        }
        finally
        {
            if (lobby != null)
                lobby.RemotePlayerDisconnected -= OnDeparture;
            cast.Lobby = null;
        }
    }

    private static void OnReport(DanmakuShrinkReportMessage message, ulong senderId)
    {
        if (_netService is not { Type: NetGameType.Host, IsConnected: true }
            || message.Hundredths > DanmakuShrinkPowerScaling.MaxHundredths)
            return;

        var cast = FindMessageCast(message.Id);
        if (cast != null && cast.Owner.Combat.Players.Any(player => player.NetId == senderId))
            cast.RecordReport(senderId, message.Hundredths);
    }

    private static void OnResult(DanmakuShrinkResultMessage message, ulong senderId)
    {
        if (_netService is not INetClientGameService { IsConnected: true, NetClient: { } client }
            || senderId != client.HostNetId)
            return;

        var cast = FindMessageCast(message.Id);
        if (cast != null)
            cast.AcceptResult(message.Entries);
    }

    private static Cast? FindMessageCast(DanmakuShrinkCastId id)
    {
        if (RunManager.Instance?.DebugOnlyGetState()?.RunLocation != id.Location
            || CombatManager.Instance is not { IsInProgress: true } manager
            || manager.DebugOnlyGetState() is not { } combat || combat.RoundNumber != id.Round
            || !combat.Enemies.Any(enemy => enemy.CombatId == id.Source && enemy.Monster is ShrinkerBeetle))
            return null;

        var casts = GetCombatCasts(combat);
        if (casts.Active.TryGetValue(id, out var cast))
            return cast;

        // 远端可能先播完。只缓冲本怪物紧接着要开的施放。
        return id.Sequence == casts.NextSequence.GetValueOrDefault(id.Source) ? casts.GetOrCreate(id) : null;
    }

    private static CombatCasts GetCombatCasts(ICombatState combat)
    {
        if (_current is { } current && ReferenceEquals(current.Combat, combat))
            return current;

        CancelCurrentCombat();
        return _current = new CombatCasts(combat);
    }

    private static void OnCombatEnded(CombatRoom _) => CancelCurrentCombat();

    private static void OnDisconnected(NetErrorInfo _) => CancelCurrentCombat();

    internal static void CancelCurrentCombat()
    {
        var current = _current;
        _current = null;
        current?.Cancel();
    }

    internal sealed class CombatCasts(ICombatState combat)
    {
        private readonly CancellationTokenSource _cancellation = new();
        internal readonly ICombatState Combat = combat;
        internal readonly Dictionary<uint, uint> NextSequence = [];
        internal readonly Dictionary<DanmakuShrinkCastId, Cast> Active = [];
        internal Task SettlementTail = Task.CompletedTask;

        internal CancellationToken Token => _cancellation.Token;

        internal Cast GetOrCreate(DanmakuShrinkCastId id)
        {
            if (!Active.TryGetValue(id, out var cast))
                Active.Add(id, cast = new Cast(this, id));
            return cast;
        }

        internal void Cancel()
        {
            _cancellation.Cancel();
            Active.Clear();
        }
    }

    internal sealed class Cast(CombatCasts owner, DanmakuShrinkCastId id) : IDisposable
    {
        private readonly TaskCompletionSource _applied = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly CombatCasts Owner = owner;
        internal readonly DanmakuShrinkCastId Id = id;
        internal readonly Dictionary<ulong, uint> Reports = [];
        internal readonly TaskCompletionSource ReportsReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<Resolution> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal RunLobby? Lobby;
        internal ulong[]? Expected;

        internal void RecordReport(ulong player, uint hundredths)
        {
            if (!Result.Task.IsCompleted && Reports.TryAdd(player, hundredths))
                CheckQuorum();
        }

        internal void CheckQuorum()
        {
            if (Expected == null)
                return;

            var online = Lobby?.PlayerIds.ToHashSet();
            if (Expected.All(id => Reports.ContainsKey(id) || (online != null && !online.Contains(id))))
                ReportsReady.TrySetResult();
        }

        internal void AcceptResult(DanmakuShrinkResultEntry[] entries)
        {
            if (Result.Task.IsCompleted)
                return;

            var previous = Owner.SettlementTail;
            Owner.SettlementTail = Task.WhenAll(previous, _applied.Task);
            Result.TrySetResult(new Resolution(previous, entries));
        }

        public void Dispose()
        {
            Owner.Active.Remove(Id);
            _applied.TrySetResult();
        }
    }

    internal readonly record struct Resolution(Task Previous, DanmakuShrinkResultEntry[] Entries);
}
