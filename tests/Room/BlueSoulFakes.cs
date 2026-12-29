using Godot;
namespace BBT_STR.Combat;

internal static class GodotObject { public static bool IsInstanceValid(object? value) => value != null; }
internal static class Engine { public static float TimeScale => 1; }
internal enum DanmakuSoulColor { Blue }
internal static class DanmakuSoulColorOverride
{
    public static bool TryGetActive(out DanmakuSoulColor c) { c = DanmakuSoulColor.Blue; return true; }
}
internal static class DanmakuTimeStopController { public static bool IsActive => false; }
internal static class UnderdocksWater { internal static float MovementFactor(DanmakuSoul soul) => 1f; }
internal static class DanmakuBlueSoulAssets { public static object? HeartForDashes(int n) => null; }
internal static class DanmakuBlueSoulDashFx
{
    public static void BeginJumpRipples(bool sustained) { }
    public static void Reset() { }
    public static void Tick(float dt) { }
    public static void TickJumpRipples(DanmakuSoul s, float dt) { }
    public static void SpawnTrail(DanmakuSoul s, bool b) { }
    public static void TickDashStreaks(DanmakuSoul s, Vector2 d, float t, bool b) { }
    public static void OnDashLaunch(DanmakuSoul s, Vector2 d, bool b) { }
}
internal static class DanmakuBlueSoulMovementFx
{
    public static int Dust, SweatTicks, GripBursts;
    public static void Reset() => Dust = SweatTicks = GripBursts = 0;
    public static void Tick(float dt, bool climbing) { }
    public static void Jump(DanmakuSoul soul, int away = 0) => Dust++;
    public static void Sweat(DanmakuSoul soul, int facing, bool up, bool tired, float dt) => SweatTicks++;
    public static void GripJump(DanmakuSoul soul, int facing) => GripBursts++;
}
internal static class DanmakuBlueSoulSounds
{
    public static int Jumps;
    public static int Stomps;
    public static void PlayBoop() => Stomps++;
    public static void PlayJump() => Jumps++;
    public static void PlayWallJump(int d) { }
    public static void PlayDash(Vector2 d, bool b, int f) { }
}
internal class DanmakuCelesteRoomHost
{
    public static DanmakuCelesteRoomHost? Active { get; set; }
    public List<Rect2> Blockers { get; } = [];
    public bool OverlapsLedgeBlocker(Rect2 w) => Blockers.Any(r => w.Intersects(r));
}
internal static class DanmakuInput
{
    public static Vector2 Direction;
    public static bool Jump { get; set; }
    public static bool Dash { get; set; }
    public static bool Grab { get; set; }
    public static Vector2 ReadMoveDirection() => Direction;
    public static bool IsJumpHeld() => Jump;
    public static bool IsDashHeld() => Dash;
    public static bool IsGrabHeld() => Grab;
}
internal sealed partial class DanmakuSoul
{
    public class FakeNode { public Vector2 Position; }
    public FakeNode Node = new();
    public bool ParticipatesInDanmaku => true;
    public bool IsBoundToLocalPlayer() => true;
    public bool HasPolygonPlayable => false;
    public bool IsAgainstPolygonWall(int dir, float distance) => false;
    public void ApplyExternalSoulTexture(object t) { }
    public void ResolvePolygonCollision(ref float a, ref float b, ref bool c, ref bool d, ref bool e, ref bool f) { }
    private bool duck;
    public void SetPhysicsDucking(bool d) => duck = d;
    private static float Scale => DanmakuBlueSoulGameplay.WorldScale;
    public Rect2 GetStandingMovementBoundsInNode() => new(-4 * Scale, -11 * Scale, 8 * Scale, 11 * Scale);
    public Rect2 GetDuckingMovementBoundsInNode() => new(-4 * Scale, -6 * Scale, 8 * Scale, 6 * Scale);
    public Rect2 GetMovementBoundsInNode() => duck ? GetDuckingMovementBoundsInNode() : GetStandingMovementBoundsInNode();
    public Rect2 GetAllowedNodePositionRect() => new(-4096, -4096, 8192, 8192);
    public Rect2 GetMovementWorldRect()
    {
        var r = GetMovementBoundsInNode();
        return new Rect2(Node.Position + r.Position, r.Size);
    }
    public Vector2 GetTrailSampleCenter() => Node.Position + GetStandingMovementBoundsInNode().GetCenter();
    public void SetMovementFeet(Vector2 point) => Node.Position = point;
    public Rect2 GetHurtboxWorldRect()
    {
        var r = GetMovementWorldRect();
        return new Rect2(r.Position, r.Size - new Vector2(0, 2 * Scale));
    }
    public Rect2 GetAllowedNodePositionRectFor(Rect2 r) => GetAllowedNodePositionRect();
}
