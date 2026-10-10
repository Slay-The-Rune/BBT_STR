using BBT_STR.Keywords;
using MegaCrit.Sts2.Core.Entities.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Cards.Danmaku;

/// <summary>寮瑰箷 ACT 琛嶇敓鐗屽叡鐢細0 璐规妧鑳借鐢熴€佺讥缂堛€?/summary>
public abstract class DanmakuActCardBase : ModCardTemplate
{
    /// <summary>鏆傛棤涓撶敤绔嬬粯鏃剁殑鍗犱綅鍥俱€?/summary>
    protected const string PlaceholderPortraitPath = "res://BBT_STR/images/cards/CocoonCard.png";

    protected DanmakuActCardBase()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords => [EvanescentKeyword.Evanescent];
}
