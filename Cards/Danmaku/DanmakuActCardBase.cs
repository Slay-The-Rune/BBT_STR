using BBT_STR.Keywords;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Cards.Danmaku;

/// <summary>行动与衍生牌均为零费缥缈技能。</summary>
public abstract class DanmakuActCardBase : CardModel
{
    /// <summary>尚无专用插画的衍生牌使用这张图。</summary>
    protected const string PlaceholderPortraitPath = "res://BBT_STR/images/cards/CocoonCard.png";

    protected DanmakuActCardBase()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self)
    {
    }

    protected override string PortraitPngPath => PortraitPath;
    public override string BetaPortraitPath => PortraitPath;

    public override IEnumerable<CardKeyword> CanonicalKeywords => [EvanescentKeyword.Evanescent];
}
