using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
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

SculptureChecks.Run();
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
CyanScenarios.Run(key, Check);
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

var beforeSoloSpit = queue.Count;
var beforeWeakCount = MegaCrit.Sts2.Core.Commands.PowerCmd.Applied.Count;
var beforeSoloSpitDamage = DanmakuBulletHit.Damage.Count;
await DanmakuBulletNetworkState.RunPatternAsync(r2, 104, 0, 0, (attacker, _) =>
{
    var emission = DanmakuBulletNetworkState.PatternEmission!;
    for (uint i = 0; i < 2; i++)
    {
        var blob = new DanmakuBullet
        {
            TypeId = DanmakuBulletResolveNetAction.WeakSpitTypeId,
            Damage = 0,
            DamageSource = attacker,
            Indestructible = false,
            SharedHitPlayers = null,
        };
        blob.NetworkKey = emission.At(DanmakuBulletResolveNetAction.WeakSpitTypeId, i, blob);
        arena.BulletField.Replicas[blob.NetworkKey.Value] = blob;
        DanmakuBulletResolveAction.TryResolveHit(blob, player.NetId, target, attacker);
    }
    return Task.CompletedTask;
});
Check(queue.Count == beforeSoloSpit + 2, "standalone silk spit submits each hit blob independently");
await queue[beforeSoloSpit].ExecuteForTest();
await queue[beforeSoloSpit + 1].ExecuteForTest();
Check(MegaCrit.Sts2.Core.Commands.PowerCmd.Applied.Count == beforeWeakCount + 2
    && MegaCrit.Sts2.Core.Commands.PowerCmd.Applied[^2] == (typeof(MegaCrit.Sts2.Core.Models.Powers.WeakPower), target, 1m, r2.Creature)
    && MegaCrit.Sts2.Core.Commands.PowerCmd.Applied[^1] == (typeof(MegaCrit.Sts2.Core.Models.Powers.WeakPower), target, 1m, r2.Creature)
    && DanmakuBulletHit.Damage.Count == beforeSoloSpitDamage,
    "standalone silk spit applies 1 Weak per blob attributed to the firing silk bug with zero damage");

var beforeBiteContact = queue.Count;
DanmakuInvulnerability.Invulnerable = true;
await DanmakuBulletNetworkState.RunPatternAsync(r2, 101, 0, 5, async (attacker, damage) =>
{
    await DanmakuBulletResolveAction.ResolveContactAsync(target, attacker, damage, "bowlbug.bite.eat", 0, ignoreInvulnerability: false);
    await DanmakuBulletResolveAction.ResolveContactAsync(target, attacker, damage, "bowlbug.bite.spit", 0, ignoreInvulnerability: true);
});
DanmakuInvulnerability.Invulnerable = false;
Check(queue.Count == beforeBiteContact + 1, "spit wall-impact ignores invulnerability while normal contact respects it");
await queue[beforeBiteContact].ExecuteForTest();
Check(DanmakuBulletHit.Damage[^1] == (target, r2, 5), "queued spit wall-impact deals the second hit damage");

var beforeRock = queue.Count;
var beforeRockDamage = DanmakuBulletHit.Damage.Count;
DanmakuInvulnerability.Invulnerable = true;
await DanmakuBulletNetworkState.RunPatternAsync(r1, 100, 0, 15, async (attacker, damage) =>
{
    var network = DanmakuBulletNetworkState.For(remote);
    var contact = DanmakuBulletNetworkState.PatternEmission!.Contact("bowlbug.charge", 0);
    await DanmakuBulletResolveAction.ResolveContactAsync(target, attacker, damage, "bowlbug.charge", 0, reportMiss: true);
    Check(queue.Count == beforeRock + 1 && !network.HasSettled(contact, remote.RoundNumber, player.NetId),
        "invulnerable headbutt sends a confirmation and waits for execution");
    await queue[beforeRock].ExecuteForTest();
    Check(network.HasSettled(contact, remote.RoundNumber, player.NetId) && DanmakuBulletHit.Damage.Count == beforeRockDamage,
        "headbutt confirmation without damage releases the rock");
});
DanmakuInvulnerability.Invulnerable = false;

var beforeMytes = queue.Count;
var beforeMyteDamage = DanmakuBulletHit.Damage.Count;
var sharedToxic = new HashSet<ulong>();
var toxicBubble = new DanmakuBullet
{
    TypeId = DanmakuMyteProjectiles.BubbleTypeId, DamageSource = r1, Indestructible = true, SharedHitPlayers = sharedToxic,
};
var toxicDrop = new DanmakuBullet
{
    TypeId = DanmakuMyteProjectiles.DropTypeId, DamageSource = r1, Indestructible = true, SharedHitPlayers = sharedToxic,
};
var toxicPool = new DanmakuBullet
{
    TypeId = DanmakuMyteProjectiles.PuddleTypeId, DamageSource = r1, Indestructible = true, SharedHitPlayers = sharedToxic,
};
var myteEmission = DanmakuBulletNetworkState.BeginEmission(r1, 119, 1)!;
var bubbleKey = myteEmission.Next("myte.bubble", toxicBubble);
toxicBubble.NetworkKey = bubbleKey;
toxicDrop.NetworkKey = bubbleKey.ForChild("myte.drop", 0);
toxicPool.NetworkKey = bubbleKey.ForChild("myte.puddle", 0);
foreach (var bullet in new[] { toxicBubble, toxicPool, toxicDrop })
{
    arena.BulletField.Replicas[bullet.NetworkKey!.Value] = bullet;
    Check(DanmakuBulletResolveNetAction.EffectFor(bullet) == DanmakuHitEffect.Toxic,
        $"{bullet.TypeId} carries the toxic card effect");
}

DanmakuInvulnerability.Invulnerable = true;
DanmakuBulletResolveAction.TryResolveHit(toxicPool, player.NetId, target, r1);
DanmakuBulletResolveAction.TryResolveHit(toxicDrop, player.NetId, target, r1);
Check(queue.Count == beforeMytes + 1 && sharedToxic.Contains(player.NetId)
    && queue[^1].ToNetAction() is DanmakuBulletResolveNetAction
        { Effect: DanmakuHitEffect.Toxic, Damage: 0, ApplyDamage: false, Consumes: false },
    "a queued pool contact blocks an overlapping drop even before the toxic grant completes");
var poolAction = queue[^1];
await poolAction.ExecuteForTest();
await poolAction.ToNetAction().ToGameAction(player).ExecuteForTest();
Check(!toxicPool.Consumed && toxicPool.HitPlayerNetIds.Contains(player.NetId)
    && DanmakuMyteProjectiles.Grants.SequenceEqual([(r1, target)]),
    "replayed pool contact grants only once and leaves the pool intact");
sharedToxic.Clear(); // The owner's cooldown has elapsed.
DanmakuBulletResolveAction.TryResolveHit(toxicDrop, player.NetId, target, r1);
await queue[^1].ExecuteForTest();
Check(!toxicDrop.Consumed && !toxicBubble.Consumed && !toxicPool.Consumed
    && DanmakuMyteProjectiles.Grants.SequenceEqual([(r1, target), (r1, target)])
    && DanmakuBulletHit.Damage.Count == beforeMyteDamage,
    "the moving drop grants toxic without HP damage and keeps drifting after contact");

var myteBite = new DanmakuBullet
{
    TypeId = DanmakuMyteProjectiles.BiteTypeId, DamageSource = r2, Indestructible = true, Damage = 13,
};
myteBite.NetworkKey = DanmakuBulletNetworkState.BeginEmission(r2, 120, 0)!.Next("myte.bite", myteBite);
DanmakuBulletResolveAction.TryResolveHit(myteBite, player.NetId, target, r2);
Check(queue[^1].ToNetAction() is DanmakuBulletResolveNetAction
        { ApplyDamage: true, Damage: 13, Consumes: false, Effect: DanmakuHitEffect.None },
    "the bite snapshots damage through invulnerability without adding toxic");
await queue[^1].ExecuteForTest();
Check(DanmakuBulletHit.Damage.Count == beforeMyteDamage + 1 && DanmakuBulletHit.Damage[^1] == (target, r2, 13),
    "a queued bite retains its own caster alongside a toxic attack");

run.NetService.Type = NetGameType.Singleplayer;
sharedToxic.Clear();
DanmakuBulletResolveAction.TryResolveHit(toxicBubble, player.NetId, target, r1);
Check(!toxicBubble.Consumed && DanmakuMyteProjectiles.Grants.Count == 3
    && DanmakuMyteProjectiles.Grants[^1] == (r1, target) && DanmakuBulletHit.Damage.Count == beforeMyteDamage + 1,
    "single-player toxic bubbles grant the card without HP damage and still reach their burst");
var debris = new DanmakuBullet { TypeId = DanmakuMyteProjectiles.DebrisTypeId, Damage = 4, DamageSource = r1 };
DanmakuBulletResolveAction.TryResolveHit(debris, player.NetId, target, r1);
var directBite = new DanmakuBullet { TypeId = DanmakuMyteProjectiles.BiteTypeId, Damage = 15, Indestructible = true };
DanmakuBulletResolveAction.TryResolveHit(directBite, player.NetId, target, r2);
DanmakuBulletResolveAction.TryResolveHit(directBite, player.NetId, target, r2);
Check(debris.Consumed && !directBite.Consumed && DanmakuMyteProjectiles.Grants.Count == 3
    && DanmakuBulletHit.Damage.Count == beforeMyteDamage + 2 && DanmakuBulletHit.Damage[^1] == (target, r2, 15),
    "ordinary debris respects invulnerability while one direct bite penetrates it exactly once");
run.NetService.Type = NetGameType.Host;
DanmakuInvulnerability.Invulnerable = false;

var hopperCount = queue.Count;
var hopperDamage = DanmakuBulletHit.Damage.Count;
await DanmakuBulletNetworkState.RunPatternAsync(r1, 107, 0, 17, async (hopper, damage) =>
{
    await DanmakuBulletResolveAction.ResolveHopperAsync(otherPlayer, hopper, damage, true);
    await DanmakuBulletResolveAction.ResolveHopperAsync(player, hopper, damage, true);
    await DanmakuBulletResolveAction.ResolveHopperAsync(player, hopper, damage, false);
});
Check(queue.Count == hopperCount + 1, "only the local soul reports the first theft outcome");
var coil = (DanmakuBulletResolveNetAction)queue[^1].ToNetAction();
var gap = coil with { ApplyDamage = false, Damage = 0 };
var safeAction = gap.ToGameAction(otherPlayer);
run.ActionQueueSet.Enqueue(safeAction);
Check(state.TryGetTheft(coil.Bullet, 20, out var caught) && caught
    && state.TryGetTheft(coil.Bullet, 10, out var safeHit) && !safeHit && !state.HasSettled(coil.Bullet, coil.Round, 10),
    "both pictures can react to accepted thefts before either card is removed");
await queue[^1].ExecuteForTest();
await queue[^2].ExecuteForTest();
await gap.ToGameAction(player).ExecuteForTest();
await coil.ToGameAction(otherPlayer).ExecuteForTest();
Check(DanmakuHopperTheftPattern.Thefts.SequenceEqual([(10UL, hopperDamage), (20UL, hopperDamage)])
    && DanmakuBulletHit.Damage.Count == hopperDamage + 1 && DanmakuBulletHit.Damage[^1] == (target, r1, 17)
    && state.HasSettled(coil.Bullet, coil.Round, 10) && state.HasSettled(coil.Bullet, coil.Round, 20),
    "theft precedes damage, each owner loses at most one card and the safe soul takes no hit");

var beforeEgg = queue.Count;
await DanmakuBulletNetworkState.RunPatternAsync(r1, 56, 0, 4, async (attacker, _) =>
{
    await DanmakuBulletResolveAction.BankEggAsync(otherPlayer.Creature, attacker, 21);
    await DanmakuBulletResolveAction.BankEggAsync(target, attacker, 21);
    await DanmakuBulletResolveAction.BankEggAsync(target, attacker, 21);
});
Check(queue.Count == beforeEgg + 1 && DanmakuBulletNetworkState.HasPending(remote)
    && DanmakuCelesteSession.Rewards.Count == 0, "only the picker queues an egg, and settlement waits for it");
var eggAction = queue[^1];
await eggAction.ExecuteForTest();
await eggAction.ToNetAction().ToGameAction(player).ExecuteForTest();
await eggAction.ToNetAction().ToGameAction(otherPlayer).ExecuteForTest();
Check(DanmakuCelesteSession.Rewards.SequenceEqual([(target, 21), (otherPlayer.Creature, 21)])
    && !DanmakuBulletNetworkState.HasPending(remote), "egg replay is idempotent and teammates can earn their own egg");

var beforeWall = queue.Count;
await DanmakuBulletNetworkState.RunPatternAsync(r1, 56, 0, 4, (attacker, _) =>
{
    DanmakuBulletResolveAction.BreakDashWall(otherPlayer.Creature, attacker, 240);
    DanmakuBulletResolveAction.BreakDashWall(target, attacker, 240);
    DanmakuBulletResolveAction.BreakDashWall(target, attacker, 240);
    return Task.CompletedTask;
});
Check(queue.Count == beforeWall + 1 && DanmakuBulletNetworkState.HasPending(remote)
    && DanmakuCelesteSession.Walls.Count == 0, "wall waits for the local owner's single queued contact");
var wallAction = queue[^1];
await wallAction.ExecuteForTest();
await wallAction.ToNetAction().ToGameAction(otherPlayer).ExecuteForTest();
await wallAction.ToNetAction().ToGameAction(player).ExecuteForTest();
Check(DanmakuCelesteSession.Walls.SequenceEqual([240]) && !DanmakuBulletNetworkState.HasPending(remote),
    "simultaneous dashes and replay consume one shared wall");

var beforeOil = DanmakuBulletHit.Damage.Count;
var powers = MegaCrit.Sts2.Core.Commands.PowerCmd.Applied;
var effectsBeforeOil = powers.Count;
foreach (bool networked in new[] { false, true })
{
    run.NetService.Type = networked ? NetGameType.Host : NetGameType.Singleplayer;
    await DanmakuBulletNetworkState.RunPatternAsync(r1, 7, 0, 9, async (attacker, damage) =>
    {
        for (uint i = 0; i < 3; i++)
        {
            var blob = new DanmakuBullet { TypeId = DanmakuBulletResolveNetAction.SludgeOilTypeId, Damage = damage };
            blob.NetworkKey = DanmakuBulletNetworkState.PatternEmission!.At("spinner.spray", i, blob);
            DanmakuInvulnerability.Invulnerable = i == 1;
            DanmakuBulletResolveAction.TryResolveHit(blob, player.NetId, target, attacker);
            if (!networked) continue;
            var action = queue[^1];
            await action.ExecuteForTest();
            await action.ToNetAction().ToGameAction(player).ExecuteForTest();
        }
    });
    int expected = networked ? 4 : 2;
    Check(DanmakuBulletHit.Damage.Count == beforeOil + expected && powers.Count == effectsBeforeOil + expected
        && powers[^1] == (typeof(MegaCrit.Sts2.Core.Models.Powers.WeakPower), target, 1m, r1.Creature)
        && DanmakuBulletHit.Damage[^1] == (target, r1, 9),
        $"oil deals damage and one Weak per valid hit, ignoring grace and replay (network={networked})");
}

DanmakuDeathSource.Register();
var oldDamage = DanmakuDeathSource.BeginDanmakuDamage();
manager.End();
Check(!DanmakuDeathSource.IsApplyingDanmakuDamage, "combat ending clears its active damage");
var newDamage = DanmakuDeathSource.BeginDanmakuDamage();
DanmakuDeathSource.EndDanmakuDamage(oldDamage);
Check(DanmakuDeathSource.ShouldSuppressVanillaGameOver(), "late damage completion leaves the next combat protected");
DanmakuDeathSource.EndDanmakuDamage(newDamage);
Check(!DanmakuDeathSource.ShouldSuppressVanillaGameOver(), "current damage completion releases game-over suppression");
