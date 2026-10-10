using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;

namespace BBT_STR.Combat;

/// <summary>状态牌数量显示为 <c>?</c>（命中才给牌，张数不固定）。</summary>
internal class UnknownCountStatusIntent : StatusIntent
{
    internal UnknownCountStatusIntent()
        : base(0)
    {
    }

    public override LocString GetIntentLabel(IEnumerable<Creature> _, Creature __)
    {
        var loc = new LocString("intents", "FORMAT_STATUS_CARD_COUNT");
        loc.Add("CardCount", "?");
        return loc;
    }

    protected override LocString GetIntentDescription(IEnumerable<Creature> targets, Creature owner)
    {
        _ = targets;
        _ = owner;
        var loc = new LocString("intents", "BBT_STR.INFECT.description");
        loc.Add("CardCount", "?");
        return loc;
    }
}
