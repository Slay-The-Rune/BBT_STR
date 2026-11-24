using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

/// <summary>
/// 战斗结束时按全局音量给金币。v 是设置里保存的全局音量，范围 0–1，金币 = floor(15v + 3)，所以是 3 到 18。
/// 联机时由遗物主人上报换算值，主机统一结算。
/// </summary>
[RegisterRelic(typeof(SharedRelicPool))]
public sealed class CdBagel : ModRelicTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/cd_bagel.png";
    private int _payoutIndex;
    private int? _shownGold;
    private WeakReference<CombatRoom>? _payoutRoom;
    private Task? _payoutTask;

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

    public override Task AfterCombatEnd(CombatRoom room)
    {
        if (_payoutRoom?.TryGetTarget(out var previous) == true && ReferenceEquals(previous, room))
            return _payoutTask!;

        _payoutRoom = new(room);
        return _payoutTask = PayGold();
    }

    private async Task PayGold()
    {
        if (await CdBagelPayoutSync.ResolveAsync(Owner, PayoutIndex) is not int gold)
            return;

        PayoutIndex++;
        Flash();
        await PlayerCmd.GainGold(gold, Owner);
    }

    internal static int GoldFromMasterVolume()
    {
        var volume = SaveManager.Instance?.SettingsSave?.VolumeMaster ?? 0f;
        if (float.IsNaN(volume) || float.IsInfinity(volume))
            volume = 0f;

        volume = Math.Clamp(volume, 0f, 1f);
        return (int)Math.Floor(15m * (decimal)volume + 3m);
    }
}
