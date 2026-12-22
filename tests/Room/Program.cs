using System.Reflection;
using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using BBT_STR.Combat.Patterns;
using Godot;

var assertions = 0;
void Check(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
    assertions++;
    Console.WriteLine("PASS " + description);
}

using var mapFile = Assembly.GetExecutingAssembly().GetManifestResourceStream("A.bin")!;
var map = CelesteMap.FromRoot(CelesteBinaryPacker.Read(mapFile), "A.bin");
var progress = new CelesteRoomProgress(map);
var firstRoom = progress.Room;
var other = map.Rooms.First(room => room.Name != firstRoom.Name);
Check(firstRoom == (map.FindRoom("A") ?? map.FirstRoom()), "bundled map uses the original entry room");

progress.Keys += 2;
progress.MarkCollected(17);
progress.MarkLockOpen(24);
progress.RememberExit(100, other.Name, new Vector2(8, 16));
progress.RememberExit(200, other.Name, new Vector2(12, 21));
Check(progress.Room == other && progress.PreviousRoom == firstRoom.Name,
    "another player following the same exit preserves the previous room");
Check(progress.TryGetSpawnLocal(100, out var firstSpawn) && firstSpawn == new Vector2(8, 16)
    && progress.TryGetSpawnLocal(200, out var secondSpawn) && secondSpawn == new Vector2(12, 21),
    "each player gets their own destination spawn");

progress.ClearSpawns();
Check(!progress.TryGetSpawnLocal(100, out _) && !progress.TryGetSpawnLocal(200, out _)
    && progress.IsCollected(17) && progress.IsLockOpen(24) && progress.Keys == 2,
    "consuming spawn overrides preserves keys, banked eggs and opened locks");
progress.EnterRoom("not a mapped room");
progress.Keys -= 3;
Check(progress.Room == other && progress.Keys == 0, "invalid room and negative keys do not corrupt progress");

var next = new CelesteRoomProgress(map);
Check(next.Room == firstRoom && next.PreviousRoom == "" && !next.IsCollected(17) && !next.IsLockOpen(24),
    "fresh combat starts with an empty room inventory");
var twoRooms = new CelesteRoomProgress(new CelesteMap { SourceName = "test", Rooms = [firstRoom, other] });
Check(twoRooms.TryResolveExit(firstRoom, other.Origin + Vector2.One, out var destination, out var safeSpawn)
    && destination == other && safeSpawn == new Vector2(14f, 14f),
    "exit resolution chooses the neighbor and clamps the spawn away from its edge");
twoRooms.RememberExit(100, other.Name, safeSpawn);
Check(!twoRooms.TryResolveExit(other, firstRoom.Origin + Vector2.One, out _, out _),
    "the previous room is excluded from exit resolution");

static CelesteRoom ExitTestRoom(string name, int x) => new()
{
    Name = name,
    X = x,
    Width = 64,
    Height = 64,
    Solids = new bool[8, 8],
    Entities = [],
    Triggers = [],
};

var exitFrom = ExitTestRoom("A", 0);
var exitTo = ExitTestRoom("B", 64);
var exitProgress = new CelesteRoomProgress(new CelesteMap { SourceName = "test", Rooms = [exitFrom, exitTo] });
var roomExits = new CelesteRoomExitTracker(exitFrom, 2f);
roomExits.Advance(0.25f);
Check(roomExits.Check(100, new Vector2(137, 20), exitProgress) == CelesteRoomExitResult.None
    && exitProgress.Room == exitFrom && !roomExits.HasExited(100),
    "the entry grace period delays exit recording");
roomExits.Advance(0.25f);
Check(roomExits.Check(100, new Vector2(136, 20), exitProgress) == CelesteRoomExitResult.None,
    "the exact eight-pixel margin remains inside the exit threshold");
Check(roomExits.Check(100, new Vector2(137, 20), exitProgress) == CelesteRoomExitResult.NextRoom
    && roomExits.HasExited(100) && !roomExits.HasExited(200)
    && exitProgress.Room == exitTo && exitProgress.PreviousRoom == exitFrom.Name
    && exitProgress.TryGetSpawnLocal(100, out var firstExit) && firstExit == new Vector2(14, 14),
    "a valid exit records the player and the clamped spawn in map coordinates");
Check(roomExits.Check(100, new Vector2(180, 56), exitProgress) == CelesteRoomExitResult.None
    && exitProgress.TryGetSpawnLocal(100, out firstExit) && firstExit == new Vector2(14, 14),
    "an exited player cannot overwrite their spawn");
Check(roomExits.Check(200, new Vector2(180, 56), exitProgress) == CelesteRoomExitResult.NextRoom
    && roomExits.HasExited(200) && exitProgress.PreviousRoom == exitFrom.Name
    && exitProgress.TryGetSpawnLocal(200, out var secondExit) && secondExit == new Vector2(26, 28),
    "another player gets their own spawn and a valid neighbor takes priority over the void");
Check(roomExits.Check(300, new Vector2(-48, 20), exitProgress) == CelesteRoomExitResult.None
    && roomExits.Check(300, new Vector2(-49, 20), exitProgress) == CelesteRoomExitResult.Void
    && !roomExits.HasExited(300) && !exitProgress.TryGetSpawnLocal(300, out _),
    "the void starts beyond forty-eight pixels and does not record a room exit");

var movement = new Rect2(-2, -3, 4, 6);
var roomSize = new Vector2(48, 32);
var origin = new Vector2(20, 16);
Check(CelesteSpawnPlacement.FindRelocation(origin, movement, roomSize, 8f, static (_, _) => false) == null,
    "a free spawn stays in place");
Check(CelesteSpawnPlacement.FindRelocation(origin, movement, roomSize, 8f,
        (position, rect) => rect == movement && position == origin) == new Vector2(16, 12),
    "a blocked spawn uses the first free half-tile in the nearest ring");
Check(CelesteSpawnPlacement.FindRelocation(new Vector2(0, 1), movement, roomSize, 8f,
        static (_, _) => false) == new Vector2(4, 5),
    "exit spawn stays inside the room margin with its full movement rectangle");
Check(CelesteSpawnPlacement.FindRelocation(origin, movement, roomSize, 2f,
        (position, _) => position != origin + new Vector2(9, 0)) == null,
    "a clear point beyond eight half-tiles does not relocate a blocked spawn");

var boneMatrix = new float[DanmakuCeremonialBeastHitShape.Bones.Length * 6];
for (var i = 0; i < boneMatrix.Length; i += 6)
{
    boneMatrix[i] = 1f;
    boneMatrix[i + 3] = 1f;
}

var sources = new Vector2[DanmakuCeremonialBeastHitShape.VertexStart.Length - 1];
var vertices = new Vector2[DanmakuCeremonialBeastHitShape.PieceSource.Length];
var bounds = DanmakuCeremonialBeastGeometry.Sample(Transform2D.Identity, boneMatrix, sources, vertices);
Check(bounds.HasArea() && vertices.All(vertex => bounds.Grow(0.01f).HasPoint(vertex)),
    "weighted geometry bounds contain every sampled vertex");
var indices = DanmakuCeremonialBeastHitShape.Triangles;
var center = (vertices[indices[0]] + vertices[indices[1]] + vertices[indices[2]]) / 3f;
var hit = new Rect2(center - Vector2.One / 4f, Vector2.One / 2f);
Check(DanmakuCeremonialBeastGeometry.Overlaps(vertices, hit, out var tested) && tested > 0,
    "a point inside the first triangle overlaps the sampled mesh");
var outside = new Rect2(bounds.End + Vector2.One, Vector2.One);
Check(!DanmakuCeremonialBeastGeometry.Overlaps(vertices, outside, out tested) && tested == 0,
    "a distant rectangle avoids every narrow-phase test");

var offset = new Vector2(27f, -18f);
var moved = DanmakuCeremonialBeastGeometry.Sample(
    new Transform2D(0f, offset), boneMatrix, sources, vertices);
Check(moved.Position.IsEqualApprox(bounds.Position + offset) && moved.Size.IsEqualApprox(bounds.Size)
    && DanmakuCeremonialBeastGeometry.Overlaps(vertices, new Rect2(hit.Position + offset, hit.Size), out _),
    "translation preserves the live shape and its collision result");

var upperStar = new DanmakuCeremonialBeastHeartPath(100f, 0);
var lowerStar = new DanmakuCeremonialBeastHeartPath(100f, 1);
var eject = DanmakuCeremonialBeastHeartPath.EjectSec;
var turn = eject + DanmakuCeremonialBeastHeartPath.TurnSec;
var tip = turn + DanmakuCeremonialBeastHeartPath.ReturnSec;
Check(upperStar.OffsetAt(0f) == Vector2.Zero
    && upperStar.OffsetAt(eject).X > 0f && upperStar.OffsetAt(eject).Y == 0f,
    "plow stars start from the burst and eject straight right");
var upperLobe = upperStar.OffsetAt(turn);
var lowerLobe = lowerStar.OffsetAt(turn);
Check(upperLobe.X > upperStar.OffsetAt(eject).X && upperLobe.Y < 0f
    && lowerLobe.IsEqualApprox(new Vector2(upperLobe.X, -upperLobe.Y)),
    "the two sides of the plow star path form opposite heart lobes");
var tipPoint = upperStar.OffsetAt(tip);
Check(tipPoint.X < 0f && Mathf.IsZeroApprox(tipPoint.Y)
    && lowerStar.OffsetAt(tip).IsEqualApprox(tipPoint)
    && upperStar.OffsetAt(DanmakuCeremonialBeastHeartPath.DurationSec).X < tipPoint.X,
    "the heart lobes converge to a left-facing point and continue left");
Check(upperStar.DelaySec == lowerStar.DelaySec
    && new DanmakuCeremonialBeastHeartPath(100f, 2).DelaySec > upperStar.DelaySec,
    "plow stars launch in staggered mirrored pairs");

await BeastPlowSessionProbe.RunAsync(Check);
HopperProbe.Run(Check);
Console.WriteLine($"Room and beast regression passed {assertions} assertions.");
