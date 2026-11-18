using BBT_STR.Equipments;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;

var assertions = 0;
var run = new RunState();
var player = new Player { RunState = run };
var option = new SeekRestSiteOption(player);
RelicCmd.Grant = (_, _) => Task.FromException(new IOException("before add"));
Check(!await option.OnSelect() && !run.Used && player.Relics.Count == 0, "failure before insertion permits retry");
RelicCmd.Grant = (_, _) => Task.CompletedTask;
Check(!await option.OnSelect() && !run.Used, "successful return without insertion does not consume");

var duplicate = new SeekRestSiteOption(player);
var otherPlayer = new Player { RunState = run };
var otherOption = new SeekRestSiteOption(otherPlayer);
var pending = new TaskCompletionSource();
RelicCmd.Grant = async (relic, owner) =>
{
    await pending.Task;
    Insert(relic, owner);
    SoulEquipmentRunState.OnObtained(relic);
};
var selecting = option.OnSelect();
Check(!selecting.IsCompleted && !run.Used, "awaits grant before persistence");
Check(!await duplicate.OnSelect(), "second pending choice for same player is ignored");
pending.SetResult();
Check(await selecting && run.Used && run.Recorded && player.Relics.Count == 1, "first committed grant consumes");
Check(!await duplicate.OnSelect() && player.Relics.Count == 1, "no duplicate after success");
Check(await otherOption.OnSelect() && otherPlayer.Relics.Count == 1, "co-op option already offered at this camp resolves");
Check(!await new SeekRestSiteOption(new Player { RunState = run }).OnSelect(), "later camp cannot seek");

run = new();
player = new() { RunState = run };
option = new(player);
RelicCmd.Grant = (relic, owner) =>
{
    Insert(relic, owner);
    return Task.FromException(new IOException("after add"));
};
Check(await option.OnSelect() && run.Used && run.Recorded && player.Relics.Count == 1, "fault after insertion records actual grant");
Check(!await option.OnSelect() && player.Relics.Count == 1, "retry after partial grant never duplicates");

run = new();
player = new() { RunState = run };
option = new(player);
player.RunState = new RunState();
Check(!await option.OnSelect(), "stale option cannot grant in another run");
SoulEquipmentRunState.Enabled = false;
Check(!await new SeekRestSiteOption(player).OnSelect(), "disabled feature cannot grant");
Console.WriteLine($"Seek probe passed {assertions} assertions.");

static void Insert(SoulEquipmentRelic relic, Player owner)
{
    relic.Owner = owner;
    owner.Relics.Add(relic);
}

void Check(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
    assertions++;
}
