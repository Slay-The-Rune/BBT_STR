using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using BBT_STR;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

var mod = typeof(MainFile).Assembly;
using (var image = new PEReader(File.OpenRead(mod.Location)))
{
    var metadata = image.GetMetadataReader();
    foreach (var handle in metadata.AssemblyReferences)
    {
        var name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
        if (name.Contains("RitsuLib", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unexpected framework assembly: {name}");
    }
    foreach (var handle in metadata.TypeReferences)
    {
        var type = metadata.GetTypeReference(handle);
        var ns = metadata.GetString(type.Namespace);
        if (ns.Contains("RitsuLib", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unexpected RitsuLib reference: {ns}.{metadata.GetString(type.Name)}");
    }
}
Console.WriteLine("PASS standalone DLL has no RitsuLib assembly or type references");
RunWireScenarios.Run(mod);
CheckInstalledApi("EnemyTurnApi", "Current");
if (mod.GetType("BBT_STR.Patches.DanmakuParallelEnemyTurnPatch", throwOnError: true)!
        .GetProperty("Supported", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null) is not true)
    throw new InvalidOperationException("The installed game has no supported enemy-turn patch sites.");
Console.WriteLine("PASS installed game enemy-turn state machine");
CheckInstalledApi("PauseMenuApi", "SaveAndQuit");
CheckInstalledApi("PauseMenuApi", "CloseToMenu");
var initFlags = BindingFlags.NonPublic | BindingFlags.Instance;
if (typeof(RunManager).GetMethod("InitializeNewRun", initFlags, Type.EmptyTypes)?.ReturnType != typeof(void)
    || typeof(RunManager).GetMethod("InitializeSavedRun", initFlags,
        [typeof(MegaCrit.Sts2.Core.Saves.SerializableRun)])?.ReturnType != typeof(void)
    || typeof(MegaCrit.Sts2.Core.Saves.Managers.RunSaveManager).GetMethod("SaveRun",
        [typeof(MegaCrit.Sts2.Core.Rooms.AbstractRoom)])?.ReturnType != typeof(Task))
    throw new InvalidOperationException("Review the installed run initialization and save hooks.");
Console.WriteLine("PASS native run setup, reload and save targets");
var firstRoom = new RunLocation(1, new MapCoord(3, 7), 2);
var nextRoom = new RunLocation(1, new MapCoord(3, 7), 3);
var phase = Construct("DanmakuNetworkPhaseId", firstRoom, 3, 70_000u);
var nextPhase = Construct("DanmakuNetworkPhaseId", nextRoom, 4, 71_000u);

CheckPacket("wide and negative soul coordinates", WithFields("DanmakuSoulPositionMessage",
    ("Phase", phase), ("Sequence", uint.MaxValue - 1), ("PositionX", 7679.25f),
    ("PositionY", -12.125f), ("ShrinkHundredths", 77u)));
CheckPacket("distinct position axes beyond the old coordinate ceiling", WithFields("DanmakuSoulPositionMessage",
    ("Phase", nextPhase), ("Sequence", 0u), ("PositionX", 409.75f),
    ("PositionY", 880.5f), ("ShrinkHundredths", 0u), ("ControlsRightHalf", true)));
CheckPacket("parked split-soul selection", Construct("DanmakuParkedSoulSwitchMessage", nextRoom, true));
CheckPacket("time stop request", WithFields("DanmakuTimeStopBeginMessage",
    ("Phase", phase), ("Confirmed", false)));
CheckPacket("time stop confirmation in the next room", WithFields("DanmakuTimeStopBeginMessage",
    ("Phase", nextPhase), ("Confirmed", true)));
CheckPacket("turn settlement release", Construct("DanmakuTurnSettlementMessage", nextRoom, 4, true));

var positions = Array.CreateInstance(mod.GetType("BBT_STR.Combat.Patterns.HunterSeat", true)!, 2);
object HunterValue(string name, params object[] values) =>
    Activator.CreateInstance(mod.GetType("BBT_STR.Combat.Patterns." + name, true)!, values)!;
var hunterSeat = HunterValue("HunterSeat", ulong.MaxValue - 1, 8193u, uint.MaxValue - 4, (byte)5, new Godot.Vector2(300.5f, 173.5f));
positions.SetValue(hunterSeat, 0);
positions.SetValue(HunterValue("HunterSeat", 1000UL, 27u, 999u, (byte)1, new Godot.Vector2(24, 67)), 1);
var hunterFrame = HunterValue("HunterFrame", 205, Enum.Parse(mod.GetType("BBT_STR.Combat.Patterns.HunterStage", true)!, "Locked"),
    4, 2, ulong.MaxValue - 1, new Godot.Vector2(504, 96), new Godot.Vector2(504, 96),
    new Godot.Vector2(470, 111), -1, 23, 4);
CheckPacket("hunter re-entry with a new visit", Construct("HunterSoulMessage", phase, hunterSeat, 187,
    Enum.Parse(Find("HunterUpdate"), "Enter")));
CheckPacket("one hunter and split-room positions", Construct("HunterWorldMessage", phase, 116, hunterFrame, positions, false));
CheckPacket("Kin shield decision", Construct("DanmakuKinCue", phase, (byte)32, (byte)3));
CheckPacket("Kin withdrawn impact", Construct("DanmakuKinCue", nextPhase, (byte)40, (byte)4));
CheckPacket("host rock interception with full-width player ID",
    Construct("DanmakuBowlbugImpact", phase, 65540u, 2, 0.4375f,
        Enum.Parse(Find("BowlbugContact"), "Card"), 0xFEDCBA9889ABCDEFUL));

var cast = Construct("DanmakuBulletCastKey", firstRoom, 3, 70_002u, 41, 1, 70_003u);
var bolt = Construct("DanmakuBulletKey", cast, 0xDEADBEEF12345678UL, 70_004u, (byte)5, 70_005u);
var effect = Enum.Parse(Find("DanmakuHitEffect"), "Wound");
CheckPacket("late hit with full-width bullet identity and restoration count",
    Construct("DanmakuBulletResolveNetAction", bolt, 4, 70_002u, 11, 2, effect, true, false));

var shrinkCast = Construct("DanmakuShrinkCastId", nextRoom, 4, 71_002u, 71_003u);
CheckPacket("shrink report", Construct("DanmakuShrinkReportMessage", shrinkCast, 46u));
var entries = Array.CreateInstance(Find("DanmakuShrinkResultEntry"), 2);
entries.SetValue(Construct("DanmakuShrinkResultEntry", (1UL << 48) + 100, 0u), 0);
entries.SetValue(Construct("DanmakuShrinkResultEntry", (1UL << 48) + 200, 77u), 1);
CheckPacket("ordered shrink results with 64-bit player IDs and an explicit zero report",
    Construct("DanmakuShrinkResultMessage", shrinkCast, entries));
CheckPacket("CD Bagel host result with a room and saved payout index",
    Construct("CdBagelGoldMessage", nextRoom, (1UL << 48) + 100, 7, (byte)14, true));

Type Find(string name) => mod.GetType("BBT_STR.Combat." + name)
    ?? mod.GetType("BBT_STR.Relics." + name, throwOnError: true)!;

void CheckInstalledApi(string adapter, string member)
{
    var type = mod.GetType("BBT_STR.Compatibility." + adapter, throwOnError: true)!;
    if (type.GetProperty(member, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) == null)
        throw new InvalidOperationException($"Installed game API did not bind: {adapter}.{member}");
    Console.WriteLine($"PASS installed game API {adapter}.{member}");
}

object Construct(string name, params object[] arguments) =>
    Activator.CreateInstance(Find(name), arguments)!;

object WithFields(string name, params (string Name, object Value)[] values)
{
    var packet = Construct(name);
    foreach (var (field, value) in values)
        packet.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(packet, value);
    return packet;
}

static void CheckPacket(string scenario, object outgoing)
{
    const byte trailer = 0xA5;
    var writer = new PacketWriter();
    ((IPacketSerializable)outgoing).Serialize(writer);
    writer.WriteByte(trailer);
    var reader = new PacketReader();
    reader.Reset(writer.Buffer);
    var type = outgoing.GetType();
    var incoming = (IPacketSerializable)Activator.CreateInstance(type)!;
    incoming.Deserialize(reader);

    foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
    {
        var expected = field.GetValue(outgoing);
        var actual = field.GetValue(incoming);
        var matches = expected is Array array
            ? actual is Array other && array.Cast<object>().SequenceEqual(other.Cast<object>())
            : Equals(expected, actual);
        if (!matches)
            throw new InvalidOperationException($"{scenario}: {field.Name} changed after round trip.");
    }

    if (reader.ReadByte() != trailer || reader.BitPosition != writer.BitPosition)
        throw new InvalidOperationException($"{scenario}: the reader did not end at the next field.");

    Console.WriteLine("PASS " + scenario);
}
