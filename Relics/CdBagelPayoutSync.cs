using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Relics;

internal record struct CdBagelGoldMessage(RunLocation Location, ulong OwnerId, int Index, byte Gold, bool Resolved)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteULong(OwnerId, 64);
        writer.WriteInt(Index);
        writer.WriteByte(Gold);
        writer.WriteBool(Resolved);
    }

    public void Deserialize(PacketReader reader) => this = new(
        reader.Read<RunLocation>(), reader.ReadULong(64), reader.ReadInt(), reader.ReadByte(), reader.ReadBool());
}

/// <summary>为战斗结束时的每个遗物持有者同步一次金币结果。</summary>
internal static class CdBagelPayoutSync
{
    private static readonly TimeSpan SettlementLimit = TimeSpan.FromSeconds(30);
    private static Binding? _binding;

    internal static void EnsureNetHandlerRegistered()
    {
        var manager = RunManager.Instance;
        var run = manager?.DebugOnlyGetState();
        var service = manager?.NetService;
        if (_binding is { } current && ReferenceEquals(current.Service, service) && ReferenceEquals(current.Run, run))
            return;

        ClearNetHandlerBinding();
        if (run != null && service?.Type.IsMultiplayer() == true)
            _binding = new Binding(run, service);
    }

    internal static void ClearNetHandlerBinding()
    {
        _binding?.Dispose();
        _binding = null;
    }

    internal static async Task<int?> ResolveAsync(Player owner, int index)
    {
        var service = RunManager.Instance?.NetService;
        if (service?.Type.IsMultiplayer() != true)
            return CdBagel.GoldFromMasterVolume();
        if (!service.IsConnected)
            return null;

        EnsureNetHandlerRegistered();
        if (_binding is not { } binding)
            return null;

        var location = binding.Run.RunLocation;
        var payout = binding.GetPayout(location, owner.NetId, index);
        var isLocalOwner = LocalContext.IsMe(owner);
        try
        {
            if (service.Type == NetGameType.Host)
            {
                var amount = isLocalOwner
                    ? CdBagel.GoldFromMasterVolume()
                    : await payout.Report.Task.WaitAsync(SettlementLimit);
                if (!binding.IsCurrent(location))
                    return null;

                service.SendMessage(new CdBagelGoldMessage(location, owner.NetId, index, (byte)amount, Resolved: true));
                return amount;
            }

            if (isLocalOwner && !payout.Result.Task.IsCompleted)
                service.SendMessage(new CdBagelGoldMessage(location, owner.NetId, index,
                    (byte)CdBagel.GoldFromMasterVolume(), Resolved: false));
            var gold = await payout.Result.Task.WaitAsync(SettlementLimit);
            return binding.IsCurrent(location) ? gold : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private sealed class Payout
    {
        internal TaskCompletionSource<int> Report { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<int> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Binding
    {
        internal RunState Run { get; }
        internal INetGameService Service { get; }
        private RunLocation? _location;
        private readonly Dictionary<(ulong Owner, int Index), Payout> _payouts = [];

        internal Binding(RunState run, INetGameService service)
        {
            Run = run;
            Service = service;
            service.RegisterMessageHandler<CdBagelGoldMessage>(OnMessage);
        }

        internal bool IsCurrent(RunLocation location) => Service.IsConnected
            && ReferenceEquals(RunManager.Instance?.NetService, Service)
            && ReferenceEquals(RunManager.Instance?.DebugOnlyGetState(), Run) && Run.RunLocation == location;

        internal Payout GetPayout(RunLocation location, ulong owner, int index)
        {
            if (_location != location)
            {
                CancelPayouts();
                _location = location;
            }

            var key = (owner, index);
            if (!_payouts.TryGetValue(key, out var payout))
                _payouts[key] = payout = new Payout();
            return payout;
        }

        private void OnMessage(CdBagelGoldMessage message, ulong sender)
        {
            if (!IsCurrent(message.Location)
                || message.Gold is < 3 or > 18
                || Run.Players.FirstOrDefault(player => player.NetId == message.OwnerId)
                    ?.GetRelic<CdBagel>()?.PayoutIndex != message.Index)
                return;

            if (message.Resolved)
            {
                if (Service is INetClientGameService { NetClient: { } client } && sender == client.HostNetId)
                    GetPayout(message.Location, message.OwnerId, message.Index).Result.TrySetResult(message.Gold);
                return;
            }

            if (Service.Type == NetGameType.Host && sender == message.OwnerId)
                GetPayout(message.Location, message.OwnerId, message.Index).Report.TrySetResult(message.Gold);
        }

        private void CancelPayouts()
        {
            foreach (var payout in _payouts.Values)
            {
                payout.Report.TrySetCanceled();
                payout.Result.TrySetCanceled();
            }
            _payouts.Clear();
        }

        internal void Dispose()
        {
            Service.UnregisterMessageHandler<CdBagelGoldMessage>(OnMessage);
            CancelPayouts();
        }
    }
}
