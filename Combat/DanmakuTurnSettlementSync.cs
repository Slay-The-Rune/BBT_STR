using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal record struct DanmakuTurnSettlementMessage(RunLocation Location, int Round, bool Released)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteInt(Round);
        writer.WriteBool(Released);
    }

    public void Deserialize(PacketReader reader) => this = new(reader.Read<RunLocation>(), reader.ReadInt(), reader.ReadBool());
}

/// <summary>全队停止上报命中后，由主机统一放行回合校验。</summary>
internal static class DanmakuTurnSettlementSync
{
    private static readonly TimeSpan SettlementLimit = TimeSpan.FromSeconds(150);
    private static Binding? _binding;

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_binding?.Service, service))
            return;

        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() == true)
            _binding = new Binding(service);
    }

    internal static void ClearNetHandlerBinding()
    {
        _binding?.Dispose();
        _binding = null;
    }

    // 同框招式先释放自己的弹幕引用，等各端的最后一次命中落账再加力量或格挡。
    internal static async Task<bool> WaitForHitsAsync(ICombatState? combat) =>
        combat != null && await DanmakuPhase.WaitUntilClearAsync(combat)
        && await WaitAsync(combat, default) && DanmakuPhase.IsCurrentCombat(combat);

    internal static async Task<bool> WaitAsync(ICombatState combat, CancellationToken cancellationToken)
    {
        var manager = RunManager.Instance;
        if (manager?.NetService.Type.IsMultiplayer() != true)
            return true;
        if (!manager.NetService.IsConnected || manager.DebugOnlyGetState() is not { } state)
            return false;

        EnsureNetHandlerRegistered();
        var binding = _binding!;
        var message = new DanmakuTurnSettlementMessage(state.RunLocation, combat.RoundNumber, Released: false);
        var turn = binding.GetTurn(combat, message);
        var isHost = binding.Service.Type == NetGameType.Host;
        var lobby = isHost ? manager.RunLobby : null;

        try
        {
            if (isHost)
            {
                // Combat.Players retains disconnected players for saved lobbies. Only
                // connected peers can finish a report. Cover drops on both sides of
                // this snapshot and still drain all queued hits before releasing.
                if (lobby != null)
                {
                    lobby.RemotePlayerDisconnected += turn.Submit;
                    foreach (var player in combat.Players)
                        if (!lobby.PlayerIds.Contains(player.NetId)) turn.Submit(player.NetId);
                }
                turn.Submit(binding.Service.NetId);
            }
            else if (!turn.Reported)
            {
                turn.Reported = true;
                // 原版命中入队请求也用可靠通道，主机先收到这一端先前提交的命中。
                binding.Service.SendMessage(message);
            }

            await turn.Ready.Task.WaitAsync(SettlementLimit, cancellationToken);
            if (!await DanmakuPhase.WaitUntilClearAsync(combat, cancellationToken)
                || !binding.Service.IsConnected || !ReferenceEquals(_binding, binding))
                return false;

            if (isHost && !turn.Released)
            {
                turn.Released = true;
                binding.Service.SendMessage(message with { Released = true });
            }
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            if (lobby != null) lobby.RemotePlayerDisconnected -= turn.Submit;
        }
    }

    private sealed class Binding
    {
        internal INetGameService Service { get; }
        private readonly CombatManager _combatManager = CombatManager.Instance!;
        private Turn? _turn;

        internal Binding(INetGameService service)
        {
            Service = service;
            service.RegisterMessageHandler<DanmakuTurnSettlementMessage>(OnMessage);
            _combatManager.CombatEnded += OnCombatEnded;
        }

        internal Turn GetTurn(ICombatState combat, DanmakuTurnSettlementMessage message)
        {
            var key = message with { Released = false };
            if (_turn is not { } turn || !ReferenceEquals(turn.Combat, combat) || turn.Key != key)
            {
                _turn?.Ready.TrySetCanceled();
                _turn = turn = new Turn(combat, key);
            }
            return turn;
        }

        private void OnMessage(DanmakuTurnSettlementMessage message, ulong sender)
        {
            var manager = RunManager.Instance;
            if (manager == null || !ReferenceEquals(manager.NetService, Service)
                || manager.DebugOnlyGetState()?.RunLocation != message.Location
                || CombatManager.Instance?.DebugOnlyGetState() is not { } combat
                || !DanmakuPhase.IsCurrentCombat(combat) || combat.RoundNumber != message.Round)
                return;

            if (message.Released)
            {
                if (Service is INetClientGameService { NetClient: { } client } && sender == client.HostNetId)
                    GetTurn(combat, message).Ready.TrySetResult();
                return;
            }

            if (Service.Type == NetGameType.Host && combat.Players.Any(player => player.NetId == sender))
                GetTurn(combat, message).Submit(sender);
        }

        private void OnCombatEnded(CombatRoom room)
        {
            if (ReferenceEquals(_turn?.Combat, room.CombatState))
                ClearTurn();
        }

        private void ClearTurn()
        {
            _turn?.Ready.TrySetCanceled();
            _turn = null;
        }

        internal void Dispose()
        {
            Service.UnregisterMessageHandler<DanmakuTurnSettlementMessage>(OnMessage);
            _combatManager.CombatEnded -= OnCombatEnded;
            ClearTurn();
        }
    }

    private sealed class Turn(ICombatState combat, DanmakuTurnSettlementMessage key)
    {
        internal ICombatState Combat { get; } = combat;
        internal bool Reported { get; set; }
        internal bool Released { get; set; }
        internal DanmakuTurnSettlementMessage Key { get; } = key;
        internal TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly HashSet<ulong> _waitingPlayers = combat.Players.Select(player => player.NetId).ToHashSet();

        internal void Submit(ulong playerId)
        {
            _waitingPlayers.Remove(playerId);
            if (_waitingPlayers.Count == 0)
                Ready.TrySetResult();
        }
    }
}
