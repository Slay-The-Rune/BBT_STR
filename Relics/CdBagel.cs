using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

/// <summary>
/// 战斗结束时按全局音量给金币。v 是设置里保存的全局音量，范围 0–1，金币 = floor(15v + 3)，所以是 3 到 18。
/// 联机时由遗物主人读取自己的音量，并把金币数发给其他端。
/// </summary>
[RegisterRelic(typeof(SharedRelicPool))]
public sealed class CdBagel : ModRelicTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/cd_bagel.png";
    private const int MaxGold = 18;

    private static readonly object Gate = new();
    private static readonly Dictionary<(ulong OwnerId, int Index), int> EarlyGold = [];
    private static readonly Dictionary<(ulong OwnerId, int Index), TaskCompletionSource<int>> Waiters = [];
    private static INetGameService? _netService;

    private int _payoutIndex;
    private int? _shownGold;

    public override RelicRarity Rarity => RelicRarity.Uncommon;
    public override bool ShowCounter => IsMutable && LocalContext.IsMe(Owner);
    public override int DisplayAmount => GoldFromMasterVolume();

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    /// <summary>本局已经结算过的次数。各端按同一顺序递增，用来对上同一次战斗的金币消息。</summary>
    [SavedProperty]
    public int PayoutIndex
    {
        get => _payoutIndex;
        set
        {
            AssertMutable();
            _payoutIndex = value;
        }
    }

    /// <summary>遗物图标上的数字只在收到通知时重绘。音量变了就通知一次。</summary>
    internal void NotifyVolumeChanged()
    {
        var gold = GoldFromMasterVolume();
        if (_shownGold == gold)
            return;

        _shownGold = gold;
        InvokeDisplayAmountChanged();
    }

    internal static void NotifyLocalVolumeChanged()
    {
        var players = RunManager.Instance?.DebugOnlyGetState()?.Players;
        if (players == null)
            return;

        LocalContext.GetMe(players)?.GetRelic<CdBagel>()?.NotifyVolumeChanged();
    }

    public override async Task AfterCombatEnd(CombatRoom room)
    {
        var gold = await AgreeGold();
        if (gold <= 0)
            return;

        Flash();
        await PlayerCmd.GainGold(gold, Owner);
    }

    internal static void EnsureNetHandlerRegistered()
    {
        var netService = RunManager.Instance?.NetService;
        if (ReferenceEquals(_netService, netService))
            return;

        _netService?.UnregisterMessageHandler<CdBagelGoldMessage>(OnGoldMessage);
        _netService = null;
        if (netService == null || !netService.Type.IsMultiplayer())
            return;

        netService.RegisterMessageHandler<CdBagelGoldMessage>(OnGoldMessage);
        _netService = netService;
    }

    internal static void ClearNetHandlerBinding()
    {
        _netService?.UnregisterMessageHandler<CdBagelGoldMessage>(OnGoldMessage);
        _netService = null;

        List<TaskCompletionSource<int>> pending;
        lock (Gate)
        {
            pending = Waiters.Values.ToList();
            Waiters.Clear();
            EarlyGold.Clear();
        }

        foreach (var waiter in pending)
            waiter.TrySetCanceled();
    }

    internal static int GoldFromMasterVolume()
    {
        var volume = SaveManager.Instance?.SettingsSave?.VolumeMaster ?? 0f;
        if (float.IsNaN(volume) || float.IsInfinity(volume))
            volume = 0f;

        volume = Math.Clamp(volume, 0f, 1f);
        return (int)Math.Floor(15m * (decimal)volume + 3m);
    }

    private async Task<int> AgreeGold()
    {
        var service = RunManager.Instance?.NetService;
        if (service is not { IsConnected: true } || !service.Type.IsMultiplayer())
            return GoldFromMasterVolume();

        EnsureNetHandlerRegistered();
        var index = PayoutIndex;
        PayoutIndex = index + 1;
        var key = (Owner.NetId, index);

        if (LocalContext.IsMe(Owner))
        {
            var gold = Math.Clamp(GoldFromMasterVolume(), 0, MaxGold);
            service.SendMessage(new CdBagelGoldMessage
            {
                OwnerId = Owner.NetId,
                Index = index,
                Gold = (byte)gold,
            });
            return gold;
        }

        var waiter = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Gate)
        {
            if (EarlyGold.Remove(key, out var early))
                return early;

            Waiters[key] = waiter;
        }

        try
        {
            return await waiter.Task.WaitAsync(TimeSpan.FromSeconds(8));
        }
        catch (TimeoutException)
        {
            lock (Gate)
                Waiters.Remove(key);

            MainFile.Logger.Error($"CD百吉饼没有收到玩家 {Owner.NetId} 的金币数量。");
            if (service.IsConnected)
                service.Disconnect(NetError.StateDivergence);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
    }

    private static void OnGoldMessage(CdBagelGoldMessage message, ulong senderId)
    {
        if (senderId != message.OwnerId || message.Gold > MaxGold)
            return;

        var key = (message.OwnerId, message.Index);
        lock (Gate)
        {
            if (Waiters.Remove(key, out var waiter))
                waiter.TrySetResult(message.Gold);
            else
                EarlyGold[key] = message.Gold;
        }
    }
}

/// <summary>遗物主人报告这次战斗结束要发的金币。金币已经按主人的全局音量算好。</summary>
internal struct CdBagelGoldMessage : INetMessage, IPacketSerializable
{
    public ulong OwnerId;
    public int Index;
    public byte Gold;

    public readonly bool ShouldBroadcast => true;
    public readonly bool ShouldBuffer => true;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.WriteULong(OwnerId);
        writer.WriteInt(Index);
        writer.WriteByte(Gold);
    }

    public void Deserialize(PacketReader reader)
    {
        OwnerId = reader.ReadULong();
        Index = reader.ReadInt();
        Gold = reader.ReadByte();
    }
}
