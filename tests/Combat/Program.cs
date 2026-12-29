using BBT_STR.Combat;
using BBT_STR.Compatibility;
using BBT_STR.Relics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using Sync = BBT_STR.Combat.DanmakuShrinkFractionSync;

var assertions = 0;
void Check(bool passed, string name)
{
    if (!passed) throw new Exception(name);
    assertions++;
    Console.WriteLine("PASS " + name);
}

var manager = CombatManager.Instance;
var room = new RunLocation(5);
var state = new State();
var caster = new Creature { CombatId = 3, CombatState = state, Monster = new ShrinkerBeetle() };
var caster2 = new Creature { CombatId = 4, CombatState = state, Monster = new ShrinkerBeetle() };
state.Enemies.AddRange([caster, caster2]);
foreach (var id in new ulong[] { 10, 20, 30 })
{
    var creature = new Creature { CombatState = state };
    var player = new Player(id, creature);
    creature.Player = player;
    state.Players.Add(player);
}
var targets = state.Players.Select(player => player.Creature).ToArray();

void Start(FakeNetwork network)
{
    Sync.ClearNetHandlerBinding();
    DanmakuShrinkPowerScaling.Applied.Clear();
    manager.State = state;
    manager.IsInProgress = true;
    RunManager.Instance = new RunManager(network, room);
    Sync.EnsureNetHandlerRegistered();
}

Sync.Register();
DanmakuPhase.Register();
var host = new FakeNetwork(NetGameType.Host, 10);
Start(host);

var firstId = new DanmakuShrinkCastId(room, 1, 3, 0);
host.Receive(new DanmakuShrinkReportMessage(firstId, 40), 20);
host.Receive(new DanmakuShrinkReportMessage(firstId, 50), 20);
using (var first = Sync.Begin(caster)!)
{
    Check(first.Id == firstId && first.Reports[20] == 40, "early report retained, duplicate ignored");
    var settling = Sync.CollectAndApplyAsync(first, targets, caster);
    Check(!settling.IsCompleted, "waits for the last player's report");
    host.Receive(new DanmakuShrinkReportMessage(firstId, 32), 30);
    await settling.WaitAsync(TimeSpan.FromSeconds(2));
    var result = host.Sent.OfType<DanmakuShrinkResultMessage>().Single();
    Check(result.Entries.SequenceEqual([new(10, 10), new(20, 40), new(30, 32)]),
        "host publishes the whole party's reports in stable order");
}

using (var second = Sync.Begin(caster)!)
using (var other = Sync.Begin(caster2)!)
{
    host.Receive(new DanmakuShrinkReportMessage(firstId, 59), 20);
    host.Receive(new DanmakuShrinkReportMessage(other.Id, 23), 20);
    Check(second.Id.Sequence == 1 && second.Reports.Count == 0 && other.Reports[20] == 23, "old and concurrent casts stay isolated");
    var waiting = Sync.CollectAndApplyAsync(second, targets, caster);
    Sync.CancelCurrentCombat();
    await waiting.WaitAsync(TimeSpan.FromSeconds(2));
    Check(host.Sent.OfType<DanmakuShrinkResultMessage>().Count() == 1, "combat cancellation stops pending host result");
}

var client = new Client();
Start(client);
var resultMessage = new DanmakuShrinkResultMessage(firstId, [new(20, 40)]);
client.Receive(resultMessage, 30);
using (var a = Sync.Begin(caster)!)
using (var b = Sync.Begin(caster2)!)
{
    Check(!a.Result.Task.IsCompleted, "guest cannot author results");
    client.Receive(resultMessage, 10);
    client.Receive(new DanmakuShrinkResultMessage(b.Id, [new(20, 25)]), 10);
    var bTask = Sync.CollectAndApplyAsync(b, targets, caster2);
    Check(!bTask.IsCompleted, "client waits for earlier host result to apply");
    await Sync.CollectAndApplyAsync(a, targets, caster);
    a.Dispose();
    await bTask.WaitAsync(TimeSpan.FromSeconds(2));
    Check(DanmakuShrinkPowerScaling.Applied.SequenceEqual([(20UL, 40U, (uint?)3), (20UL, 25U, (uint?)4)]), "client applies results in host order and preserves each caster");
}

DanmakuArenaHost.IsVisible = true;
var field = DanmakuArenaHost.Scene.BulletField;
field.IsSimulationActive = true;
Check(await DanmakuPhase.WaitUntilClearAsync(state) && field.Cleared == 1, "deadline force-clears residual bullets before returning settled");
DanmakuPhase.ArenaLease? lease = null;
await DanmakuPhase.RunAsync(() =>
{
    lease = DanmakuPhase.TryRetainArena() ?? throw new InvalidOperationException("missing arena lease");
    return Task.CompletedTask;
});
try
{
    await DanmakuPhase.WaitUntilClearAsync(state);
    throw new Exception("expected a timeout");
}
catch (TimeoutException) { Check(true, "unreleased arena stops settlement after recovery deadline"); }
finally
{
    await lease!.ReleaseAsync();
    DanmakuPhase.CancelCurrentCombat();
}

DanmakuArenaHost.IsVisible = true;
var frames = 0;
DanmakuDeathPresentationGate.IsBlocking = true;
DanmakuFrameWait.OnFrame = () =>
{
    if (++frames == 400)
    {
        DanmakuDeathPresentationGate.IsBlocking = false;
        DanmakuArenaHost.Hide();
    }
};
var cleared = field.Cleared;
Check(await DanmakuPhase.WaitUntilClearAsync(state) && field.Cleared == cleared, "death presentation does not consume cleanup deadline");

DanmakuArenaHost.IsVisible = true;
DanmakuFrameWait.OnFrame = manager.EndCombat;
Check(!await DanmakuPhase.WaitUntilClearAsync(state), "combat ending cancels its cleanup wait");
manager.IsInProgress = true;
DanmakuArenaHost.IsVisible = false;
DanmakuFrameWait.OnFrame = null;

var otherEnemy = new Creature { CombatState = state };
var actions = new List<string>();
RunManager.Instance = new RunManager(new FakeNetwork(NetGameType.Singleplayer, 10), room);
otherEnemy.Turn = () => { actions.Add("vanilla"); return Task.CompletedTask; };
caster.Turn = () => { actions.Add("danmaku"); DanmakuArenaHost.IsVisible = true; return Task.CompletedTask; };
state.Enemies.Clear();
state.Enemies.Add(otherEnemy);
await manager.RunEnemyTurnAsync();
Check(actions.SequenceEqual(["vanilla"]) && manager.EndedTurns > 0,
    "regular enemy moves use the native turn without waiting for danmaku");
actions.Clear();
state.Enemies.Clear();
state.Enemies.AddRange([otherEnemy, caster]);
DanmakuFrameWait.OnFrame = () => { actions.Add("clear"); DanmakuArenaHost.Hide(); };
RunManager.Instance!.ChecksumTracker.OnChecksum = () => actions.Add("checksum");
var priorTurns = manager.EndedTurns;
await manager.RunEnemyTurnAsync(action: () => { actions.Add("callback"); return Task.CompletedTask; });
Check(actions.SequenceEqual(["callback", "vanilla", "danmaku", "clear", "checksum"]) && manager.EndedTurns == priorTurns + 1,
    "single danmaku enemy preserves callback and native order and checksums after cleanup");

actions.Clear();
state.Enemies.Add(caster2);
var firstMove = new TaskCompletionSource();
caster.Turn = () => { actions.Add("danmaku"); DanmakuArenaHost.IsVisible = true; return firstMove.Task; };
caster2.Turn = () => { actions.Add("danmaku-2"); firstMove.TrySetResult(); return Task.CompletedTask; };
await manager.RunEnemyTurnAsync().WaitAsync(TimeSpan.FromSeconds(2));
Check(actions.SequenceEqual(["danmaku", "danmaku-2", "vanilla", "clear", "checksum"]) && manager.EndedTurns == priorTurns + 2,
    "parallel enemies also checksum after cleanup");

actions.Clear();
DanmakuFrameWait.OnFrame = manager.EndCombat;
await manager.RunEnemyTurnAsync();
Check(!actions.Contains("checksum") && manager.EndedTurns == priorTurns + 2, "cancelled cleanup performs neither checksum nor turn transition");

manager.IsInProgress = true;
DanmakuArenaHost.IsVisible = false;
DanmakuBulletNetworkState.Pending = true;
var waitingFrames = 0;
DanmakuFrameWait.OnFrame = () =>
{
    if (++waitingFrames == 4)
        DanmakuBulletNetworkState.Pending = false;
};
Check(await DanmakuPhase.WaitUntilClearAsync(state) && waitingFrames == 4, "queued hit prevents advancing during visually cleared arena");
DanmakuFrameWait.OnFrame = null;

PhaseTestContext.Run(async () =>
{
    var deadline = TimeSpan.FromSeconds(3);
    var turnHost = new FakeNetwork(NetGameType.Host, 10);
    Start(turnHost);
    DanmakuTurnSettlementSync.EnsureNetHandlerRegistered();
    state.Enemies.Clear();
    caster.Turn = () => Task.CompletedTask;
    state.Enemies.Add(caster);
    var report = new DanmakuTurnSettlementMessage(room, state.RoundNumber, Released: false);
    var endCount = manager.EndedTurns;
    var finishing = manager.RunEnemyTurnAsync();

    turnHost.Receive(report with { Round = report.Round - 1 }, 30);
    turnHost.Receive(report, 20);
    turnHost.Receive(report, 20);
    Check(!finishing.IsCompleted && RunManager.Instance!.ChecksumTracker.Count == 0,
        "host waits for the full party and rejects duplicate or old ready messages");

    var drainEntered = new TaskCompletionSource();
    var drainFrame = new TaskCompletionSource<float>();
    DanmakuBulletNetworkState.Pending = true;
    DanmakuFrameWait.NextFrame = () =>
    {
        drainEntered.TrySetResult();
        return drainFrame.Task;
    };
    turnHost.Receive(report, 30);
    await drainEntered.Task.WaitAsync(deadline);
    Check(turnHost.Sent.Count == 0 && manager.EndedTurns == endCount,
        "host drains a hit received just before the final ready message");
    DanmakuBulletNetworkState.Pending = false;
    DanmakuFrameWait.NextFrame = null;
    drainFrame.SetResult(0.05f);
    await finishing.WaitAsync(deadline);
    Check(turnHost.Sent.OfType<DanmakuTurnSettlementMessage>().Single() == report with { Released = true }
        && manager.EndedTurns == endCount + 1 && RunManager.Instance!.ChecksumTracker.Count == 1,
        "host publishes one release and advances after draining");

    Check(await DanmakuTurnSettlementSync.WaitForHitsAsync(state)
        && turnHost.Sent.OfType<DanmakuTurnSettlementMessage>().Count() == 1,
        "post-attack effects and turn end share one host release");

    var remaining = new FakeRunLobby(10,20);
    Start(new FakeNetwork(NetGameType.Host, 10));
    RunManager.Instance!.RunLobby = remaining;
    var dropped = DanmakuTurnSettlementSync.WaitAsync(state, default);
    Check(!dropped.IsCompleted && remaining.Listening, "host still waits for connected player after a peer drops");
    remaining.Drop(20);
    Check(await dropped.WaitAsync(deadline) && !remaining.Listening,
        "disconnects before and during settlement release the host and unbind the listener");

    var turnGuest = new Client();
    Start(turnGuest);
    var waiting = DanmakuTurnSettlementSync.WaitAsync(state, default);
    var result = report with { Released = true };
    var concurrent = DanmakuTurnSettlementSync.WaitForHitsAsync(state);
    turnGuest.Receive(result, 30);
    turnGuest.Receive(result with { Location = new RunLocation(4) }, 10);
    Check(!waiting.IsCompleted && turnGuest.Sent.OfType<DanmakuTurnSettlementMessage>().Single() == report,
        "client reports ready and rejects releases from another room or sender");
    turnGuest.Receive(result, 10);
    Check(await waiting.WaitAsync(deadline), "client advances only after the host releases its turn");

    Check(await concurrent.WaitAsync(deadline) && await DanmakuTurnSettlementSync.WaitForHitsAsync(state)
        && turnGuest.Sent.OfType<DanmakuTurnSettlementMessage>().Count() == 1,
        "parallel attacks and turn end share one client report");
    state.RoundNumber++;
    waiting = DanmakuTurnSettlementSync.WaitAsync(state, default);
    manager.EndCombat();
    Check(!await waiting.WaitAsync(deadline), "combat end cancels a client waiting for the host");
    DanmakuTurnSettlementSync.ClearNetHandlerBinding();
});

PhaseTestContext.Run(() => PhaseScenarios.RunAsync(manager, Check));
PhaseTestContext.Run(() => PatternScenarios.RunAsync(manager, Check));

using (var turnCancellation = new CancellationTokenSource())
{
    var api = EnemyTurnApi.Current!;
    manager.StartCombat(state);
    var turn = new CombatTurnState(state, turnCancellation.Token);
    Check(ReferenceEquals(api.GetCombat(turn), state) && api.GetCancellation(turn) == turnCancellation.Token
        && api.MoveNext.DeclaringType == api.Turn.DeclaringType,
        "private API binds the originating combat and its cancellation token");
    Check(EnemyTurnApi.Bind(typeof(UnsupportedCombat)) == null, "unsupported private signatures are rejected at binding");

    var ended = manager.EndedTurns;
    var checksums = RunManager.Instance!.ChecksumTracker.Count;
    try
    {
        await manager.RunEnemyTurnAsync(turnCancellation.Token, () =>
        {
            turnCancellation.Cancel();
            manager.StartCombat(new State());
            return Task.CompletedTask;
        });
        throw new Exception("expected vanilla cancellation after the callback");
    }
    catch (OperationCanceledException) when (turnCancellation.IsCancellationRequested)
    {
        await DanmakuParallelEnemyTurn.FinishAsync(manager, turn);
        Check(manager.EndedTurns == ended && RunManager.Instance.ChecksumTracker.Count == checksums,
            "the cancelled callback and stale finish cannot checksum or advance the next combat");
    }
}

PhaseTestContext.Run(async () =>
{
    var deadline = TimeSpan.FromSeconds(3);
    var goldHost = new FakeNetwork(NetGameType.Host, 10);
    Start(goldHost);
    var owner = state.Players.Single(player => player.NetId == 20);
    var otherOwner = state.Players.Single(player => player.NetId == 30);
    owner.Bagel = new CdBagel { PayoutIndex = 7 };
    otherOwner.Bagel = new CdBagel { PayoutIndex = 2 };
    RunManager.Instance!.DebugOnlyGetState().Players.AddRange(state.Players);
    CdBagelPayoutSync.EnsureNetHandlerRegistered();

    var report = new CdBagelGoldMessage(room, owner.NetId, owner.Bagel.PayoutIndex, 11, Resolved: false);
    goldHost.Receive(report with { Gold = 17 }, 30);
    goldHost.Receive(report with { Location = new RunLocation(4), Gold = 17 }, 20);
    goldHost.Receive(report with { Index = report.Index - 1, Gold = 17 }, 20);
    goldHost.Receive(report, 20);
    goldHost.Receive(report with { Gold = 18 }, 20);
    Check(await CdBagelPayoutSync.ResolveAsync(owner, report.Index).WaitAsync(deadline) == 11
        && goldHost.Sent.OfType<CdBagelGoldMessage>().Single() == report with { Resolved = true },
        "CD Bagel host accepts a matching owner report once and resolves early delivery");

    var waitingForReport = CdBagelPayoutSync.ResolveAsync(otherOwner, otherOwner.Bagel.PayoutIndex);
    Check(!waitingForReport.IsCompleted, "CD Bagel host waits for the next owner's report");
    var otherReport = new CdBagelGoldMessage(room, otherOwner.NetId, otherOwner.Bagel.PayoutIndex, 7, Resolved: false);
    goldHost.Receive(otherReport, otherOwner.NetId);
    Check(await waitingForReport.WaitAsync(deadline) == 7
        && goldHost.Sent.OfType<CdBagelGoldMessage>().Last() == otherReport with { Resolved = true },
        "CD Bagel host resolves the second owner's report independently");

    var goldGuest = new Client();
    Start(goldGuest);
    RunManager.Instance!.DebugOnlyGetState().Players.AddRange(state.Players);
    var waiting = CdBagelPayoutSync.ResolveAsync(owner, report.Index);
    var result = report with { Gold = 5, Resolved = true };
    goldGuest.Receive(result, 30);
    goldGuest.Receive(result with { Location = new RunLocation(4) }, 10);
    goldGuest.Receive(result with { Gold = 0 }, 10);
    Check(!waiting.IsCompleted && goldGuest.Sent.OfType<CdBagelGoldMessage>().Single() == result with { Resolved = false },
        "CD Bagel client sends its volume and waits for the result from the host in its room");
    goldGuest.Receive(result, 10);
    Check(await waiting.WaitAsync(deadline) == result.Gold, "CD Bagel client applies the authoritative result");

    waiting = CdBagelPayoutSync.ResolveAsync(otherOwner, otherOwner.Bagel.PayoutIndex);
    CdBagelPayoutSync.ClearNetHandlerBinding();
    Check(await waiting.WaitAsync(deadline) == null, "CD Bagel discards pending results on run teardown");
});

PurpleSoulScenarios.Run(Check);
TouchPadScenarios.Run(Check);
StorageScenarios.Run(Check);
BowlbugBiteScenarios.Run(Check);
SlumberingBeetleScenarios.Run(Check);
MyteScenarios.Run(Check);
LivingFogScenarios.Run(Check);

Console.WriteLine($"Combat regression passed {assertions} assertions.");

internal sealed class UnsupportedCombat
{
    private Task ExecuteEnemyTurn(string unknown) => Task.CompletedTask;
    private void EndEnemyTurn() { }
}
