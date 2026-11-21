using BBT_STR.Combat;
using BBT_STR.Compatibility;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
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

void Start(FakeNetwork network, RunLobby lobby)
{
    Sync.ClearNetHandlerBinding();
    DanmakuShrinkPowerScaling.Applied.Clear();
    manager.State = state;
    manager.IsInProgress = true;
    RunManager.Instance = new RunManager(network, lobby, room);
    Sync.EnsureNetHandlerRegistered();
}

Sync.Register();
DanmakuPhase.Register();
var host = new FakeNetwork(NetGameType.Host, 10);
var lobby = new RunLobby(10, 20, 30);
Start(host, lobby);

var firstId = new DanmakuShrinkCastId(room, 1, 3, 0);
host.Receive(new DanmakuShrinkReportMessage(firstId, 40), 20);
host.Receive(new DanmakuShrinkReportMessage(firstId, 50), 20);
using (var first = Sync.Begin(caster)!)
{
    Check(first.Id == firstId && first.Reports[20] == 40, "early report retained, duplicate ignored");
    var settling = Sync.CollectAndApplyAsync(first, targets, caster);
    Check(!settling.IsCompleted, "waits for an online player");
    lobby.Depart(30);
    await settling.WaitAsync(TimeSpan.FromSeconds(2));
    var result = host.Sent.OfType<DanmakuShrinkResultMessage>().Single();
    Check(result.Entries.SequenceEqual([new(10, 10), new(20, 40), new(30, 0)]), "disconnect fills missing report with zero in stable order");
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

host = new FakeNetwork(NetGameType.Host, 10);
Start(host, new RunLobby(10, 20, 30));
using (var timed = Sync.Begin(caster)!)
{
    await Sync.CollectAndApplyAsync(timed, targets, caster).WaitAsync(TimeSpan.FromSeconds(12));
    Check(host.Sent.OfType<DanmakuShrinkResultMessage>().Single().Entries.SequenceEqual([new(10, 10), new(20, 0), new(30, 0)]), "host deadline produces one fallback result");
}

var client = new Client();
Start(client, new RunLobby(10, 20, 30));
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
otherEnemy.Turn = () => { actions.Add("vanilla"); return Task.CompletedTask; };
caster.Turn = () => { actions.Add("danmaku"); DanmakuArenaHost.IsVisible = true; return Task.CompletedTask; };
state.Enemies.Clear();
state.Enemies.AddRange([otherEnemy, caster]);
DanmakuFrameWait.OnFrame = () => { actions.Add("clear"); DanmakuArenaHost.Hide(); };
RunManager.Instance!.ChecksumTracker.OnChecksum = () => actions.Add("checksum");
var priorTurns = manager.EndedTurns;
await DanmakuParallelEnemyTurn.ExecuteAsync(manager, new CombatTurnState(default), null);
Check(actions.SequenceEqual(["vanilla", "danmaku", "clear", "checksum"]) && manager.EndedTurns == priorTurns + 1,
    "single danmaku enemy preserves native order and checksums after cleanup");

actions.Clear();
state.Enemies.Add(caster2);
caster2.Turn = () => { actions.Add("danmaku-2"); return Task.CompletedTask; };
await DanmakuParallelEnemyTurn.ExecuteAsync(manager, new CombatTurnState(default), null);
Check(actions.SequenceEqual(["danmaku", "danmaku-2", "vanilla", "clear", "checksum"]) && manager.EndedTurns == priorTurns + 2,
    "parallel enemies also checksum after cleanup");

actions.Clear();
DanmakuFrameWait.OnFrame = manager.EndCombat;
await DanmakuParallelEnemyTurn.ExecuteAsync(manager, new CombatTurnState(default), null);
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

PhaseTestContext.Run(() => PhaseScenarios.RunAsync(manager, Check));

using (var turnCancellation = new CancellationTokenSource())
{
    var turn = new CombatTurnState(turnCancellation.Token);
    Func<Task> action = () => Task.CompletedTask;
    var api = EnemyTurnApi.Current!;
    var nativeArgs = new object[] { turn, action };
    Check(ReferenceEquals(api.GetTurnState(nativeArgs), turn) && ReferenceEquals(api.GetAction(nativeArgs), action)
        && api.GetCancellation(manager, turn) == turnCancellation.Token,
        "current private API preserves the original turn and callback");

    var legacyManager = new LegacyCombat();
    var legacy = EnemyTurnApi.Bind(typeof(LegacyCombat))!;
    await legacy.EndTurnAsync(legacyManager, null);
    Check(legacy.GetCancellation(legacyManager, null) == legacyManager.RootToken
        && legacyManager.EndedWith == legacyManager.RootToken,
        "legacy end signature keeps its token despite unrelated overloads");
    var noArgumentManager = new LegacyNoArgCombat();
    var noArgument = EnemyTurnApi.Bind(typeof(LegacyNoArgCombat))!;
    await noArgument.EndTurnAsync(noArgumentManager, null);
    Check(noArgumentManager.Ended && noArgument.GetCancellation(noArgumentManager, null) == noArgumentManager.RootToken,
        "legacy no-argument end still observes the combat cancellation token");
    Check(EnemyTurnApi.Bind(typeof(UnsupportedCombat)) == null, "unsupported private signatures are rejected at binding");

    turnCancellation.Cancel();
    var ended = manager.EndedTurns;
    manager.StartCombat(new State());
    await DanmakuParallelEnemyTurn.ExecuteAsync(manager, turn, () => throw new Exception("stale callback ran"));
    Check(manager.EndedTurns == ended, "a cancelled original turn cannot invoke the callback or end the next turn");
}

Console.WriteLine($"Combat regression passed {assertions} assertions.");

internal sealed class LegacyCombat
{
    private readonly CancellationTokenSource _cancellation = new();
    internal CancellationToken RootToken => _cancellation.Token;
    private CancellationToken CombatCt => RootToken;
    internal CancellationToken EndedWith { get; private set; }

    private Task ExecuteEnemyTurn(Func<Task>? action) => action?.Invoke() ?? Task.CompletedTask;
    private Task ExecuteEnemyTurn(string other) => Task.CompletedTask;
    private Task EndEnemyTurn(string other) => Task.CompletedTask;
    private Task EndEnemyTurn(CancellationToken cancellation)
    {
        EndedWith = cancellation;
        return Task.CompletedTask;
    }
}

internal sealed class LegacyNoArgCombat
{
    private readonly CancellationTokenSource _cancellation = new();
    internal CancellationToken RootToken => _cancellation.Token;
    internal bool Ended { get; private set; }
    private CancellationToken CombatCt => RootToken;
    private Task ExecuteEnemyTurn() => Task.CompletedTask;

    private Task EndEnemyTurn()
    {
        Ended = true;
        return Task.CompletedTask;
    }
}

internal sealed class UnsupportedCombat
{
    private Task ExecuteEnemyTurn(string unknown) => Task.CompletedTask;
    private void EndEnemyTurn() { }
}
