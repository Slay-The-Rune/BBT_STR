using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Events;

/// <summary>
/// 趣味事件：布满苔藓的房间。第一层第 4 个问号房间触发；多人时为团队投票事件。
/// </summary>
public sealed class MossRoom : StrEvent
{
    private const string PortraitPath = "res://BBT_STR/images/events/mosstest.png";
    private const decimal LowHpHealAmount = 16m;
    private const decimal HighHpHealAmount = 6m;
    private const int GoldRewardAmount = 60;

    public override bool IsShared => true;

    internal override string Art => PortraitPath;

    public override bool IsAllowed(IRunState runState) => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new HealVar(0m),
        new GoldVar(GoldRewardAmount),
    ];

    protected override Task BeforeEventStarted(bool isPreFinished)
    {
        if (Owner?.RunState is RunState state)
            MossRoomRunState.SetAwaitingChoice(state, awaiting: true);

        return Task.CompletedTask;
    }

    public override void CalculateVars()
    {
        if (Owner is null)
            return;

        base.DynamicVars.Heal.BaseValue = ResolveHealAmount(Owner.Creature.CurrentHp, Owner.Creature.MaxHp);
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions() =>
    [
        new EventOption(this, ConsumeMoss, StrOption("INITIAL", "CONSUME_MOSS")),
        new EventOption(this, RestrainMoss, StrOption("INITIAL", "RESTRAIN_MOSS")),
    ];

    private async Task ConsumeMoss()
    {
        ClearAwaitingChoice();
        var healAmount = ResolveHealAmount(Owner!.Creature.CurrentHp, Owner.Creature.MaxHp);
        await CreatureCmd.Heal(Owner.Creature, healAmount);
        SetEventState(
            PageDescription("AFTER_CONSUME"),
            [LeaveOption("AFTER_CONSUME")]);
    }

    private async Task RestrainMoss()
    {
        ClearAwaitingChoice();
        await PlayerCmd.GainGold(GoldRewardAmount, Owner!);
        SetEventState(
            PageDescription("AFTER_RESTRAIN"),
            [LeaveOption("AFTER_RESTRAIN")]);
    }

    private EventOption LeaveOption(string page) =>
        new EventOption(this, Leave, StrOption(page, "LEAVE"));

    private Task Leave()
    {
        SetEventFinished(PageDescription("DONE"));
        return Task.CompletedTask;
    }

    private static decimal ResolveHealAmount(int currentHp, int maxHp) =>
        currentHp * 2m <= maxHp ? LowHpHealAmount : HighHpHealAmount;

    private void ClearAwaitingChoice()
    {
        if (Owner?.RunState is RunState state)
            MossRoomRunState.ClearAwaitingChoice(state);
    }
}
