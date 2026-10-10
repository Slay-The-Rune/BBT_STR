using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BBT_STR.Cards.Danmaku;
using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Powers;

/// <summary>
/// [涓嬫敞] 鈥?鏁屼汉涓嬪洖鍚堟摝寮?TP +15%锛涜嫢璇ュ洖鍚堟湭鍙椾激锛岀帺瀹跺啀涓嬪洖鍚堝紑濮嬫椂杩旇繕 24% TP 鍚庣Щ闄ゃ€?
/// </summary>
[RegisterPower]
public sealed class BetPower : ModPowerTemplate
{
    internal const float GrazeBonusPercent = 15f;

    internal const float TpRefundPercent = 24f;

    private bool _tookDamageDuringEnemyTurn;

    private bool _enemyTurnEnded;

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Single;

    public override PowerAssetProfile AssetProfile => new(
        IconPath: "res://BBT_STR/images/powers/ACTPower.png",
        BigIconPath: "res://BBT_STR/images/powers/ACTPower.png");

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        [HoverTipFactory.FromCard<ActBetCard>()];

    internal static float ApplyGrazeBonus(float baseTp, ulong? playerNetId)
    {
        var combatState = CombatManager.Instance.DebugOnlyGetState();
        if (combatState?.CurrentSide != CombatSide.Enemy)
            return baseTp;

        var player = combatState.Players.FirstOrDefault(p => p.NetId == playerNetId);
        if (player?.Creature.GetPower<BetPower>() is null)
            return baseTp;

        return baseTp * (1f + GrazeBonusPercent / 100f);
    }

    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || result.TotalDamage <= 0)
            return Task.CompletedTask;

        if (CombatManager.Instance.DebugOnlyGetState()?.CurrentSide != CombatSide.Enemy)
            return Task.CompletedTask;

        _tookDamageDuringEnemyTurn = true;
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || Owner.Player == null)
            return Task.CompletedTask;

        _enemyTurnEnded = true;
        return Task.CompletedTask;
    }

    public override async Task BeforeHandDraw(
        Player player,
        PlayerChoiceContext choiceContext,
        ICombatState combatState)
    {
        if (player != Owner.Player || !_enemyTurnEnded)
            return;

        Flash();

        if (!_tookDamageDuringEnemyTurn)
            DanmakuTpCardSupport.GainTpPercent(TpRefundPercent, player);

        await PowerCmd.Remove(this);
    }
}
