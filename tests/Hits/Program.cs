using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

static void Check(bool okay, string text)
{
    if (!okay) throw new Exception(text);
    Console.WriteLine("PASS " + text);
}

static MonsterModel Enemy(State state, uint id)
{
    var creature = new Creature { CombatState = state, CombatId = id };
    var model = new MonsterModel(creature);
    creature.Monster = model;
    state.Enemies.Add(creature);
    return model;
}

var run = RunManager.Instance;
run.Location = new RunLocation(1);
var local = new State();
var remote = new State();
var l1 = Enemy(local, 3);
var l2 = Enemy(local, 4);
var r1 = Enemy(remote, 3);
var r2 = Enemy(remote, 4);
var lScope1 = DanmakuBulletNetworkState.BeginEmission(l1, 22, 1)!;
var lScope2 = DanmakuBulletNetworkState.BeginEmission(l2, 22, 1)!;
var rScope2 = DanmakuBulletNetworkState.BeginEmission(r2, 22, 1)!;
var rScope1 = DanmakuBulletNetworkState.BeginEmission(r1, 22, 1)!;
var lbullet = new DanmakuBullet { DamageSource = l1, Damage = 8 };
var rbullet = new DanmakuBullet { DamageSource = r1, Damage = 8 };
var key = lScope1.Next("test.stream", lbullet);
var otherKey = lScope2.Next("test.stream", new() { DamageSource = l2 });
var remoteOther = rScope2.Next("test.stream", new() { DamageSource = r2 });
var remoteKey = rScope1.Next("test.stream", rbullet);
Check(key == remoteKey && otherKey == remoteOther && otherKey != key, "named emission IDs survive peer-local interleaving");
Check(lScope1.Next("test.stream", lbullet).Ordinal == 1 && lScope1.Next("test.other", lbullet).Ordinal == 0,
    "separate spawn sites use independent ordinals");
Check(DanmakuBulletNetworkState.BeginEmission(l1, 22, 1)!.Next("test.stream", lbullet).Cast.Sequence == 1,
    "repeated pattern gets a separate sequence");
Check(key != lScope1.At("test.stream", 0, lbullet), "sequential and planned emissions have different streams");

var plannedFirst = lScope1.At("cubex.expel.beam", 0, lbullet);
var plannedThird = rScope1.At("cubex.expel.beam", 2, rbullet);
_ = lScope1.Next("unrelated.emission", lbullet);
Check(lScope1.At("cubex.expel.beam", 2, lbullet) == plannedThird
    && rScope1.At("cubex.expel.beam", 0, rbullet) == plannedFirst
    && plannedFirst != plannedThird, "planned shots match despite missing shots and reversed arrival");
Check(lScope1.At("knife.grid.horizontal", 1, lbullet) != lScope1.At("knife.grid.vertical", 1, lbullet)
    && lScope2.At("cubex.expel.beam", 0, new() { DamageSource = l2 }) != plannedFirst,
    "explicit sites and independent casters do not alias");

var rainball = lScope1.At("inklet.rain.ball", 0, lbullet);
var remoteRainball = rScope1.At("inklet.rain.ball", 0, rbullet);
var remoteLateDrop = remoteRainball.ForChild("inklet.rain.drop", 12);
var firstDrop = rainball.ForChild("inklet.rain.drop", 0);
Check(rainball.ForChild("inklet.rain.drop", 12) == remoteLateDrop
    && remoteLateDrop != firstDrop
    && firstDrop != rainball.ForChild("inklet.rain.burst", 0)
    && firstDrop != (rainball with { Ordinal = 1 }).ForChild("inklet.rain.drop", 0),
    "Inklet children match out of order and distinguish both emission site and parent");
var rainRandom = rainball.CreateRandom("inklet.rain.drops", 42);
var remoteRainRandom = remoteRainball.CreateRandom("inklet.rain.drops", 42);
_ = remoteRainball.CreateRandom("inklet.rain.burst", 42).Next();
Check(Enumerable.Range(0, 12).All(_ => rainRandom.Next() == remoteRainRandom.Next()),
    "Inklet rain uses a shared random stream independent of burst draws");
Check(rainball.CreateRandom("inklet.rain.drops", 42).Next()
    != rainball.CreateRandom("inklet.rain.drops", 43).Next(),
    "Inklet motion uses the run seed");

var scopeHold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var running = DanmakuBulletNetworkState.RunPatternAsync(l1, 78, 0, 1, async (_, _) =>
{
    Check(ReferenceEquals(DanmakuBulletNetworkState.PatternEmission?.Source, l1), "pattern scope starts with its own caster");
    await scopeHold.Task;
    if (!ReferenceEquals(DanmakuBulletNetworkState.PatternEmission?.Source, l1))
        throw new Exception("pattern context lost across await");
});
Check(DanmakuBulletNetworkState.PatternEmission == null, "pattern scope is isolated from another invocation");
scopeHold.SetResult();
await running;
Check(DanmakuBulletNetworkState.PatternEmission == null, "pattern scope survives its await without leaking");

var packet = new DanmakuBulletResolveNetAction(key with { Child = 2, Restoration = 4 }, 3, 3, 9, 2, DanmakuHitEffect.Frail, true, true);
var writer = new PacketWriter();
packet.Serialize(writer);
var copy = new DanmakuBulletResolveNetAction();
copy.Deserialize(new PacketReader(writer.Parts));
Check(copy == packet && writer.Parts.Count == 0, "hit packet round-trips the complete scoped key and effect snapshot");
var keyWriter = new PacketWriter();
plannedThird.Serialize(keyWriter);
var keyReader = new PacketReader(keyWriter.Parts);
var plannedCopy = new DanmakuBulletKey();
plannedCopy.Deserialize(keyReader);
Check(plannedCopy == plannedThird, "planned bullet identity survives serialization");

var manager = CombatManager.Instance;
manager.State = local;
manager.IsInProgress = true;
var target = new Creature { CombatState = local };
var player = new Player(20, target);
target.Player = player;
DanmakuBulletResolveAction.Register();
DanmakuBulletResolveAction.EnsureActionHook();
lbullet.NetworkKey = key;
DanmakuBulletResolveAction.TryResolveHit(lbullet, player.NetId, target, l1);
var queue = run.ActionQueueSet.Actions;
Check(queue.Count == 1 && DanmakuBulletNetworkState.HasPending(local), "pending request plus enqueued hit hold settlement");
DanmakuBulletResolveAction.TryResolveHit(lbullet, player.NetId, target, l1);
Check(queue.Count == 1, "pending hit suppresses repeat submission");

lbullet.Damage = 99;
local.Enemies.Remove(l1.Creature);
DanmakuArenaHost.Arena = null;
await queue[0].ExecuteForTest();
Check(DanmakuBulletHit.Damage.SequenceEqual([(target, l1, 8)]), "late resolution uses captured damage and original removed attacker without a replica");
Check(!DanmakuBulletNetworkState.HasPending(local), "accepted hit releases settlement tracking upon completion");
var duplicate = queue[0].ToNetAction().ToGameAction(player);
await duplicate.ExecuteForTest();
Check(DanmakuBulletHit.Damage.Count == 1, "duplicate hit remains idempotent after arena removal");

var arena = new FakeArena();
DanmakuArenaHost.Arena = arena;
var unrelated = new DanmakuBullet { NetworkKey = otherKey, DamageSource = l2 };
arena.BulletField.Replicas.Add(otherKey, unrelated);
var hit = new DanmakuBulletResolveNetAction(key with { Child = 1 }, 1, 3, 4, 0, DanmakuHitEffect.None, true, true);
await hit.ToGameAction(player).ExecuteForTest();
Check(!unrelated.Consumed && DanmakuBulletHit.Damage.Count == 2, "late hit does not consume another caster or sibling replica");

var heldEffect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
DanmakuMaggotBullet.Effect = () => heldEffect.Task;
var statusAction = (hit with { Effect = DanmakuHitEffect.Infection, Bullet = key with { Child = 3 }, ApplyDamage = false }).ToGameAction(player);
run.ActionQueueSet.Enqueue(statusAction);
var applying = statusAction.ExecuteForTest();
Check(!applying.IsCompleted && DanmakuBulletNetworkState.HasPending(local), "status remains pending through its asynchronous application");
heldEffect.SetResult();
await applying;
Check(!DanmakuBulletNetworkState.HasPending(local), "finished status clears accepted tracking");

var cancelled = (hit with { Bullet = key with { Child = 4 } }).ToGameAction(player);
run.ActionQueueSet.Enqueue(cancelled);
cancelled.CancelForTest();
Check(!DanmakuBulletNetworkState.HasPending(local), "cancelled queued hit releases tracking");

var stale = (hit with { Bullet = key with { Child = 5 } }).ToGameAction(player);
manager.End();
manager.State = remote;
manager.IsInProgress = true;
target.CombatState = remote;
await stale.ExecuteForTest();
var newRoomAction = (hit with { Bullet = key with { Child = 6 } }).ToGameAction(player);
run.Location = new RunLocation(2);
await newRoomAction.ExecuteForTest();
Check(DanmakuBulletHit.Damage.Count == 2, "actions bound to old combat or room cannot affect the next fight");

var state = DanmakuBulletNetworkState.For(remote);
var boltKey = otherKey with { Restoration = 2 };
Check(state.TryApply(boltKey, 2, 20, false) && state.TryApply(boltKey, 2, 10, false)
    && !state.TryApply(boltKey, 2, 20, false) && state.TryApply(boltKey with { Restoration = 3 }, 2, 20, false),
    "persistent shots stay per-player and restore with a distinct incarnation");

var priorActions = queue.Count;
var otherPlayer = new Player(10, new Creature { CombatState = remote });
otherPlayer.Creature.Player = otherPlayer;
await DanmakuBulletNetworkState.RunPatternAsync(r1, 61, 0, 12, async (attacker, damage) =>
{
    await DanmakuBulletResolveAction.ResolveContactAsync(otherPlayer.Creature, attacker, damage, "beast.plow.contact", 0);
    await DanmakuBulletResolveAction.ResolveContactAsync(target, attacker, damage, "beast.plow.contact", 0);
    await DanmakuBulletResolveAction.ResolveContactAsync(target, attacker, damage, "beast.plow.contact", 0);
});
Check(queue.Count == priorActions + 1 && DanmakuBulletHit.Damage.Count == 2 && DanmakuBulletNetworkState.HasPending(remote),
    "plow contact queues only the local player's collision and holds settlement");
var contact = queue[^1];
await contact.ExecuteForTest();
await contact.ToNetAction().ToGameAction(player).ExecuteForTest();
Check(DanmakuBulletHit.Damage.Count == 3 && DanmakuBulletHit.Damage[^1] == (target, r1, 12)
    && DanmakuKnightToothBullet.Wounds.Count == 0 && !DanmakuBulletNetworkState.HasPending(remote),
    "plow contact deals captured damage once through the common queue without a replica");

await DanmakuBulletNetworkState.RunPatternAsync(r1, 60, 1, 21, (attacker, damage) =>
    DanmakuBulletResolveAction.ResolveContactAsync(
        target, attacker, damage, "vantom.dismember.spin.slash", 0, addWoundWithoutPreview: true));
await queue[^1].ExecuteForTest();
Check(DanmakuBulletHit.Damage.Count == 4 && DanmakuBulletHit.Damage[^1] == (target, r1, 21)
    && DanmakuKnightToothBullet.Wounds.Count == 1 && DanmakuKnightToothBullet.Wounds[^1] == (target, false),
    "queued slash contact adds one wound without preview");

run.NetService.Type = NetGameType.Singleplayer;
await DanmakuBulletResolveAction.ResolveContactAsync(
    target, r1, 21, "vantom.dismember.spin.slash", 0, addWoundWithoutPreview: true);
Check(DanmakuBulletHit.Damage.Count == 5 && DanmakuBulletHit.Damage[^1] == (target, r1, 21)
    && DanmakuKnightToothBullet.Wounds.Count == 2 && DanmakuKnightToothBullet.Wounds[^1] == (target, false),
    "single-player slash contact adds the same wound without preview");
run.NetService.Type = NetGameType.Host;

var weakHits = new HashSet<ulong>();
var headbuttHits = new HashSet<ulong>();
var beforeBowlbug = queue.Count;
await DanmakuBulletNetworkState.RunPatternAsync(r1, 100, 0, 16, (attacker, damage) =>
{
    var emission = DanmakuBulletNetworkState.PatternEmission!;
    for (uint i = 0; i < 2; i++)
    {
        var stone = new DanmakuBullet { Damage = damage, SharedHitPlayers = headbuttHits, Indestructible = true };
        stone.NetworkKey = emission.At("stone", i, stone);
        DanmakuBulletResolveAction.TryResolveHit(stone, player.NetId, target, attacker);
        var spit = new DanmakuBullet
        {
            TypeId = DanmakuBulletResolveNetAction.WeakSpitTypeId, SharedHitPlayers = weakHits, Indestructible = true,
        };
        spit.NetworkKey = emission.At("spit", i, spit);
        DanmakuBulletResolveAction.TryResolveHit(spit, player.NetId, target, attacker);
    }
    return Task.CompletedTask;
});
Check(queue.Count == beforeBowlbug + 2, "a headbutt cast submits only one damage hit and one silk debuff per player");
await queue[beforeBowlbug].ExecuteForTest();
await queue[beforeBowlbug + 1].ExecuteForTest();
Check(DanmakuBulletHit.Damage.Count == 6 && DanmakuBulletHit.Damage[^1] == (target, r1, 16),
    "only the damaging projectile deals headbutt damage");
Check(MegaCrit.Sts2.Core.Commands.PowerCmd.Applied.SequenceEqual(
    [(typeof(MegaCrit.Sts2.Core.Models.Powers.WeakPower), target, 1m, r1.Creature)]),
    "the queued silk spit applies one Weak with the firing creature as its source");

DanmakuDeathSource.Register();
var oldDamage = DanmakuDeathSource.BeginDanmakuDamage();
manager.End();
Check(!DanmakuDeathSource.IsApplyingDanmakuDamage, "combat ending clears its active damage");
var newDamage = DanmakuDeathSource.BeginDanmakuDamage();
DanmakuDeathSource.EndDanmakuDamage(oldDamage);
Check(DanmakuDeathSource.ShouldSuppressVanillaGameOver(), "late damage completion leaves the next combat protected");
DanmakuDeathSource.EndDanmakuDamage(newDamage);
Check(!DanmakuDeathSource.ShouldSuppressVanillaGameOver(), "current damage completion releases game-over suppression");
