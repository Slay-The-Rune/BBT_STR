using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib.Cards.DynamicVars;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards;

/// <summary>蛋：抽到时抽 3 张牌，然后消耗。</summary>
[RegisterCard(typeof(TokenCardPool))]
public sealed class EggCard : ModCardTemplate
{
    private const string EggPortraitPath = "res://BBT_STR/images/cards/EggCard.png";

    protected override IEnumerable<DynamicVar> CanonicalVars => [new CardsVar(3)];

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Unplayable,
        CardKeyword.Eternal,
        CardKeyword.Ethereal,
        CardKeyword.Exhaust,
    ];

    public override CardAssetProfile AssetProfile => new(PortraitPath: EggPortraitPath);

    public EggCard()
        : base(-1, CardType.Skill, CardRarity.Event, TargetType.None)
    {
    }

    public override async Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card != this)
            return;

        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.BaseValue, Owner!);
        await CardCmd.Exhaust(choiceContext, this);
    }
}
