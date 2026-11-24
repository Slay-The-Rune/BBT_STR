using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Relics;

/// <summary>
/// 计数跨战斗保留。你的回合开始时加一，满 5 回合时回到 0 并获得无实体；第 4 点时遗物发光。
/// </summary>
[RegisterRelic(typeof(EventRelicPool))]
public sealed class ScarletRibbon : ModRelicTemplate
{
    private const string IconTexture = "res://BBT_STR/images/relics/scarlet_ribbon.png";
    private const string TurnsKey = "Turns";

    private bool _isActivating;
    private int _turnsSeen;

    public override RelicRarity Rarity => RelicRarity.Ancient;
    public override bool IsAllowedInShops => false;
    public override bool ShowCounter => true;

    public override int DisplayAmount => IsActivating ? DynamicVars[TurnsKey].IntValue : TurnsSeen;

    public override RelicAssetProfile AssetProfile =>
        new(IconPath: IconTexture, IconOutlinePath: IconTexture, BigIconPath: IconTexture);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DynamicVar(TurnsKey, 5m),
        new PowerVar<IntangiblePower>(1m),
    ];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips => [HoverTipFactory.FromPower<IntangiblePower>()];

    private bool IsActivating
    {
        get => _isActivating;
        set
        {
            AssertMutable();
            _isActivating = value;
            InvokeDisplayAmountChanged();
        }
    }

    [SavedProperty]
    public int TurnsSeen
    {
        get => _turnsSeen;
        set
        {
            AssertMutable();
            _turnsSeen = value;
            InvokeDisplayAmountChanged();
        }
    }

    public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner.Creature))
            return;

        var threshold = DynamicVars[TurnsKey].IntValue;
        TurnsSeen = (TurnsSeen + 1) % threshold;
        Status = TurnsSeen == threshold - 1 ? RelicStatus.Active : RelicStatus.Normal;
        if (TurnsSeen != 0)
            return;

#pragma warning disable CS4014
        TaskHelper.RunSafely(DoActivateVisuals());
#pragma warning restore CS4014
        await PowerCmd.Apply<IntangiblePower>(
            new ThrowingPlayerChoiceContext(), Owner.Creature, DynamicVars["IntangiblePower"].BaseValue, Owner.Creature, null);
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    private async Task DoActivateVisuals()
    {
        IsActivating = true;
        Flash();
        await Cmd.Wait(1f);
        IsActivating = false;
    }
}
