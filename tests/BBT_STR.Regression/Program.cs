using BBT_STR.Combat;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

var assertions = 0;
var combat = new DanmakuCombatId(new RunLocation(1, new MapCoord(3, 7), 2), (1UL << 40) + 42);
var phase = new DanmakuPhaseId(combat, 3, 4);
var cast = new DanmakuCastId(combat, phase.Round, 17, 2);
var otherRoom = new DanmakuCombatId(new RunLocation(1, new MapCoord(3, 7), 3), combat.RunSeed);

foreach (var (x, y) in new[] { (180.1f, 260.2f), (1400.75f, 450.25f), (-17.25f, 999.5f) })
{
    var position = RoundTrip(new DanmakuSoulPositionMessage
    {
        Phase = phase,
        Sequence = uint.MaxValue - 1,
        PositionX = x,
        PositionY = y,
        ShrinkHundredths = 60,
    });
    Check(position.Phase == phase && position.Sequence == uint.MaxValue - 1, "position stage and sequence");
    Check(position.PositionX == x && position.PositionY == y, "position axes and wide coordinates");
    Check(position.ShrinkHundredths == 60, "position shrink");
}

foreach (var fps in new[] { 30, 60, 144 })
{
    var window = new DanmakuSoulPositionSendWindow();
    var sent = 0u;
    var lastSend = 0UL;
    for (var i = 0; i < fps * 10; i++)
    {
        var now = (ulong)(i * 1000 / fps);
        if (!window.TryStart(now, out var sequence))
            continue;

        if (sent != 0 && now - lastSend < 50)
            throw new InvalidOperationException($"Position updates came less than 50 ms apart at {fps} FPS.");
        if (sequence != ++sent || window.TryStart(now, out _))
            throw new InvalidOperationException("Duplicate or out-of-order position sequence.");
        lastSend = now;
    }
    Check(sent is >= 150 and <= 200, $"position rate at {fps} FPS");
    Console.WriteLine($"{fps} FPS: {sent} position updates in 10 seconds");
}

var beamStream = DanmakuBulletId.HashStream("cubex-expel-beam");
var dropStream = DanmakuBulletId.HashStream("inklet-raindrop");
var local = new DanmakuBulletSequence(cast);
var remote = new DanmakuBulletSequence(cast);
var first = local.Next(beamStream);
remote.Next(dropStream);
var firstRemote = remote.Next(beamStream);
Check(first == firstRemote, "another emission does not affect beam identity");
Check(first != new DanmakuBulletSequence(cast with { Attacker = 18 }).Next(beamStream), "parallel attacker identity");
Check(first != new DanmakuBulletSequence(cast with { Number = 3 }).Next(beamStream), "repeated cast identity");
Check(first != new DanmakuBulletSequence(cast with { Combat = otherRoom }).Next(beamStream), "old room identity");
Check(first.Child("split", 2) != local.Next(beamStream).Child("split", 2), "split children retain parent identity");
Check(first.Child("split", 2) != first.Child("other-split", 2), "split child streams are independent");
var localMotion = first.CreateRandom("motion");
var remoteMotion = firstRemote.CreateRandom("motion");
Check(Enumerable.Range(0, 5).All(_ => localMotion.Next() == remoteMotion.Next()), "deterministic projectile motion");

var hit = RoundTrip(new DanmakuBulletHitSnapshot
{
    Bullet = first with { Index = 70_001 },
    Damage = 23,
    ApplyDamage = true,
    Indestructible = false,
    Effect = DanmakuBulletHitEffect.Frail,
});
Check(hit.Bullet == first with { Index = 70_001 }, "full-width bullet index");
Check(hit.Damage == 23 && hit.ApplyDamage && !hit.Indestructible && hit.Effect == DanmakuBulletHitEffect.Frail,
    "hit snapshot survives packet serialization");

var ledger = new DanmakuHitLedger();
Check(ledger.TryRequest(first, 101, applyDamage: false), "first local hit is queued");
ledger.MarkQueued(first, 101, applyDamage: false);
Check(!ledger.TryRequest(first, 102, applyDamage: true), "pending invulnerable consume shields teammate");
var finishing = ledger.WaitUntilDrainedAsync(default);
Check(!finishing.IsCompleted, "phase waits for known hit");
Check(ledger.TryResolve(first, 101, indestructible: false), "late hit resolves without an arena");
Check(!ledger.TryResolve(first, 101, indestructible: false), "late hit is idempotent");
Check(!ledger.TryResolve(first, 102, indestructible: false) && ledger.IsConsumed(first), "destructible bullet resolves once");
ledger.Complete(first, 101);
await finishing.WaitAsync(TimeSpan.FromSeconds(1));
Check(finishing.IsCompletedSuccessfully, "hit completion releases phase wait");

var solid = first with { Index = 5 };
Check(ledger.TryResolve(solid, 101, indestructible: true)
    && ledger.TryResolve(solid, 102, indestructible: true)
    && !ledger.TryResolve(solid, 102, indestructible: true), "persistent bullet resolves once per player");
Check(!ledger.IsConsumed(solid), "persistent bullet remains active");

var shrink = RoundTrip(new DanmakuShrinkResultMessage { Cast = cast, Results = [(101UL, 0u), (102UL, 70u)] });
Check(shrink.Cast == cast && shrink.Results.SequenceEqual(new[] { (101UL, 0u), (102UL, 70u) }),
    "ordered shrink results retain zero defaults");
var report = RoundTrip(new DanmakuShrinkReportMessage { Cast = cast, Hundredths = 46 });
Check(report.Cast == cast && report.Hundredths == 46, "shrink reports identify the cast");
Check(RoundTrip(new DanmakuDeathDecisionVoteMessage { Combat = combat }).Combat == combat, "vote identifies combat");
Check(RoundTrip(new DanmakuDeathDecisionResolvedMessage { Combat = combat }).Combat == combat, "decision identifies combat");
var stop = RoundTrip(new DanmakuTimeStopBeginMessage { PhaseId = phase, Activator = 102 });
Check(stop.PhaseId == phase && stop.Activator == 102, "time stop identifies phase and activator");

Console.WriteLine($"{assertions} regression assertions passed.");

void Check(bool condition, string scenario)
{
    if (!condition)
        throw new InvalidOperationException($"Regression failed: {scenario}");
    assertions++;
}

T RoundTrip<T>(T value) where T : struct, IPacketSerializable
{
    var writer = new PacketWriter();
    writer.Write(value);
    var reader = new PacketReader();
    reader.Reset(writer.Buffer);
    var result = reader.Read<T>();
    if (reader.BitPosition != writer.BitPosition)
        throw new InvalidOperationException($"Packet length differs for {typeof(T).Name}.");
    return result;
}
