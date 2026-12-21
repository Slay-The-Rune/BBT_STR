using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BBT_STR.Achievements;
using BBT_STR.Cards;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Events;

/// <summary>
/// 苔藓房间变体：在房间内未选择并保存退出后出现。
/// </summary>
public sealed class MossEggTree : StrEvent
{
    private const string TrunkPath = "res://BBT_STR/images/events/eggtree_trunk.png";
    private const string CanopyAPath = "res://BBT_STR/images/events/eggtree_canopy_a.png";
    private const string CanopyBPath = "res://BBT_STR/images/events/eggtree_canopy_b.png";
    private const string CanopyCPath = "res://BBT_STR/images/events/eggtree_canopy_c.png";
    private const string LeafPath = "res://BBT_STR/images/events/eggtree_leaf.png";

    public override bool IsShared => true;


    internal override string Art => TrunkPath;

    public override bool IsAllowed(IRunState runState) => false;

    internal override Node2D? CreateIllustration() => MossEggTreeVfx.Create();

    internal override IEnumerable<string> Layers => [CanopyAPath, CanopyBPath, LeafPath];

    protected override IReadOnlyList<EventOption> GenerateInitialOptions() =>
    [
        new EventOption(this, AcceptGift, StrOption("INITIAL", "ACCEPT_GIFT")),
        new EventOption(this, DeclineGift, StrOption("INITIAL", "DECLINE_GIFT")),
    ];

    protected override Task BeforeEventStarted(bool isPreFinished)
    {
        if (Owner is not null && LocalContext.IsMe(Owner) && TestMode.IsOff)
            MossEggTreeMusic.Start(Owner.RunState as RunState);

        return Task.CompletedTask;
    }

    protected override void OnEventFinished()
    {
        if (Owner is not null && LocalContext.IsMe(Owner))
        {
            MossEggTreeMusic.Stop();
            NEventRoom.Instance?.Layout?.RemoveNodesOnPortrait();
        }
    }

    private async Task AcceptGift()
    {
        var card = Owner!.RunState.CreateCard<EggCard>(Owner);
        CardCmd.PreviewCardPileAdd(await CardPileCmd.Add(card, PileType.Deck));
        StrAchievementService.NotifySecretFound();
        SetEventFinished(PageDescription("AFTER_ACCEPT"));
    }

    private Task DeclineGift()
    {
        SetEventFinished(PageDescription("AFTER_DECLINE"));
        return Task.CompletedTask;
    }
}
