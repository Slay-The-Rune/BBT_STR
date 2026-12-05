using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

// Only engine nodes, rendering, input and game services are faked. The three runners,
// tutorial state machine, Cry Cleanup and phase/config/corridor code compile unchanged.
namespace Godot
{
    public class GodotObject
    {
        public bool Freed;
        public static bool IsInstanceValid(object? value) => value != null && (value is not GodotObject g || !g.Freed);
    }
    public class Node : GodotObject
    {
        private Node? _parent;
        private readonly List<Node> _children = [];
        public string Name { get; set; } = "";
        public event Action? ChildOrderChanged;
        public Node? GetParent() => _parent;
        public int GetIndex() => _parent?._children.IndexOf(this) ?? -1;
        public int GetChildCount() => _children.Count;
        public void MoveChild(Node node, int index) { _children.Remove(node); _children.Insert(index, node); }
        public void AddChildSafely(Node node) { node._parent?._children.Remove(node); var old = node._parent; node._parent = this; _children.Add(node); old?.ChildOrderChanged?.Invoke(); ChildOrderChanged?.Invoke(); }
        public void QueueFree() { Freed = true; foreach (var child in _children) child.QueueFree(); }
    }
    public class CanvasItem : Node
    {
        public enum ClipChildrenMode { Disabled }
        public enum TextureFilterEnum { Nearest }
        public int ZIndex { get; set; }
        public bool ZAsRelative { get; set; } = true;
        public bool Visible { get; set; } = true;
        public Color Modulate { get; set; } = Colors.White;
        public Color SelfModulate { get; set; } = Colors.White;
        public ClipChildrenMode ClipChildren { get; set; }
        public TextureFilterEnum TextureFilter { get; set; }
    }
    public class Control : CanvasItem
    {
        public enum MouseFilterEnum { Ignore }
        public MouseFilterEnum MouseFilter { get; set; }
        public Vector2 Position { get; set; }
        public Vector2 Size { get; set; }
        public Vector2 Scale { get; set; } = Vector2.One;
        public Vector2 PivotOffset { get; set; }
        public float Rotation { get; set; }
        public bool ClipContents { get; set; }
        public Rect2 GetGlobalRect() => new(Position, Size);
        public Transform2D GetGlobalTransform() => new(Rotation, Position);
        public Viewport? GetViewport() => null;
    }
    public class Viewport { public Rect2 GetVisibleRect() => new(0, 0, 1920, 1080); }
    public class ColorRect : Control { public Color Color { get; set; } = Colors.Black; }
    public class Texture2D : GodotObject { public Vector2 GetSize() => new(40, 40); }
    public class Material : GodotObject;
    public class Shader : GodotObject { public string Code { get; set; } = ""; }
    public class ShaderMaterial : Material { public Shader? Shader { get; set; } public void SetShaderParameter(string name, float value) { } }
    public class TextureRect : Control
    {
        public enum ExpandModeEnum { IgnoreSize }
        public enum StretchModeEnum { Scale }
        public Texture2D? Texture { get; set; }
        public Material? Material { get; set; }
        public ExpandModeEnum ExpandMode { get; set; }
        public StretchModeEnum StretchMode { get; set; }
    }
    public class RandomNumberGenerator
    {
        public void Randomize() { }
        public int RandiRange(int min, int max) => min;
        public float RandfRange(float min, float max) => min;
    }
    public static class GD { public static void PushWarning(string s) { } }
}
namespace MegaCrit.Sts2.Core.Models { public class MonsterModel { public Creature Creature { get; set; } = new(); } }
namespace MegaCrit.Sts2.Core.Models.Monsters { public class CeremonialBeast : MonsterModel; }
namespace MegaCrit.Sts2.Core.Commands
{
    internal static class CreatureCmd { internal static Task TriggerAnim(Creature c, string a, float t) => Task.CompletedTask; }
    internal static class SfxCmd { internal static void Play(string s) { } }
    internal static class VfxCmd { internal static void PlayOnCreatureCenter(Creature c, string s) { } }
}
namespace MegaCrit.Sts2.Core.Context { internal static partial class LocalContext { internal static MegaCrit.Sts2.Core.Entities.Players.Player? GetMe(object? state) => null; } }
namespace MegaCrit.Sts2.Core.Nodes { internal class NCreature : Control { internal Visuals Visuals { get; } = new(); } public class Visuals { internal Control Bounds { get; } = new(); } }
namespace MegaCrit.Sts2.Core.Nodes.Rooms
{
    public sealed partial class NCombatRoom : Control
    {
        internal Rect2 GetViewportRect() => new(0, 0, 1920, 1080);
    }
}
namespace MegaCrit.Sts2.Core.Nodes.Vfx.Utilities { internal enum ShakeStrength { Weak, Medium } internal enum ShakeDuration { Short } }
namespace MegaCrit.Sts2.Core.Nodes { internal class NGame { internal static NGame? Instance => null; internal void ScreenShake(object s, object d) { } } }
namespace MegaCrit.Sts2.Core.Nodes.Vfx { internal class NScreamVfx : Control { internal static NScreamVfx? Create(Vector2 v) => null; } }
namespace BBT_STR.Combat
{
    internal sealed partial class DanmakuSoul
    {
        internal static readonly Vector2 HitboxSize = new(40, 40);
        internal Control Node { get; } = new();
        internal bool ParticipatesInDanmaku = true;
        internal bool ScriptedMotion;
        internal ulong? BoundPlayerNetId = 10;
        internal Rect2 PlayableBounds = new(0, 0, 40, 40);
        internal FakeGraze GrazeAppear { get; } = new();
        internal int Centers;
        internal Rect2 GetHitbox() => new(Node.Position, HitboxSize);
        internal void ResetToCenter() { Centers++; Node.Position = PlayableBounds.GetCenter() - HitboxSize * 0.5f; }
        internal void ConfigurePlayableBounds(Rect2 r) => PlayableBounds = r;
        internal void ReparentTo(Control home) => home.AddChildSafely(Node);
        internal void SetBuiltinSpriteVisible(bool b) { }
        internal bool TryGetSpriteTexture(out Texture2D? t) { t = new(); return true; }
    }
    internal class FakeGraze { internal bool Hold; internal void SetHoldFrame(bool b) => Hold = b; internal void Reset() { } internal void SetLyingFlat(bool b) { } internal void SetTipRadians(float r) { } }
    internal sealed partial class DanmakuArena
    {
        internal const float ArenaSize = 320;
        internal const float FrameBorderWidth = 12;
        internal const float OrangeFrameBorderWidth = 6;
        internal static Color FrameInteriorFill => Colors.Black;
        internal Control Node { get; } = new();
        internal ColorRect Interior { get; } = new();
        internal DanmakuSoul LocalSoul { get; } = new();
        internal DanmakuArena() => Souls.Add(LocalSoul);
        internal Rect2 BulletCoordinateBounds => new(Vector2.Zero, OuterSize - Vector2.One * 24);
        internal float RightEdgeOpen;
        internal Control GetSoulTransitionParent() => Node;
        internal static Vector2 ComputeLayoutOffsetForCenter(Vector2 viewport, Vector2 outer, Vector2 center) => center - viewport * 0.5f;
        internal Vector2 ComputeOrangeFrameTopLeft(Vector2 size) => Vector2.Zero;
        internal void SetTweenFrame(Vector2 size, Vector2 position, float thickness, float alpha) { SetOuterSize(size); Node.Position = position; }
        internal void SetRightEdgeOpen(float value) => RightEdgeOpen = value;
        internal void SetInteriorFill(Color color) => Interior.Color = color;
    }
    internal sealed partial class DanmakuBulletField
    {
        internal Control Node { get; } = new();
        internal int SimulationGeneration;
        internal int Leases;
        internal Rect2 Bounds;
        internal bool HasActiveBullets => false;
        internal List<DanmakuBullet> Bullets { get; } = [];
        internal void ConfigureBounds(Rect2 b) => Bounds = b;
        internal bool IsSimulationLive(int g) => IsSimulationActive && g == SimulationGeneration;
        internal void BeginSimulation(MonsterModel e, DanmakuSoul s) { Leases++; IsSimulationActive = true; }
        internal void EndSimulation() { if (--Leases == 0) ForceEndSimulation(); }
        internal void DestroyBulletsWhere(Predicate<DanmakuBullet> p) => Bullets.RemoveAll(p);
        internal void RemoveBulletsWhere(Predicate<DanmakuBullet> p) => Bullets.RemoveAll(p);
        internal bool AnyUnconsumed(Predicate<DanmakuBullet> p) => Bullets.Any(b => !b.Consumed && p(b));
        internal DanmakuBullet? SpawnAt(DanmakuBullet b, MonsterModel e, string s, uint i) { Bullets.Add(b); return b; }
        internal void Spawn(DanmakuBullet b, MonsterModel e, string s) => Bullets.Add(b);
    }
    internal class DanmakuBullet { internal bool Consumed = false; internal CryRuntime? CryStarRuntime; }
    internal class CryRuntime { internal Patterns.DanmakuCeremonialBeastCryStarKind Kind; }
    internal static partial class DanmakuArenaHost
    {
        internal static bool IsAttachedArena(DanmakuArena a) => ReferenceEquals(a, Scene);
        internal static bool IsCurrentArena(DanmakuArena a) => DanmakuPhase.CanAccessArena && IsAttachedArena(a);
        internal static void ExpandToOrangeFrame() => Scene.SetOuterSize(Scene.ComputeOrangeSoulOuterSize());
    }
    internal static partial class DanmakuFrameWait
    {
        internal static Func<Task<float>>? PatternFrame;
        internal static async Task<float> NextClampedDeltaAsync() { DanmakuPhase.ThrowIfWorkCancelled(); var dt = await (PatternFrame?.Invoke() ?? NextClampedProcessDeltaAsync()); DanmakuPhase.ThrowIfWorkCancelled(); return dt; }
        internal static Task<float> NextDeltaAsync() => NextClampedDeltaAsync();
        internal static Task WaitSecondsAsync(float seconds) => Task.CompletedTask;
    }
    internal static partial class DanmakuDeathPresentationGate { internal static Func<Task>? Wait; internal static Task WaitWhileBlockingAsync() => Wait?.Invoke() ?? Task.CompletedTask; }
    internal static partial class DanmakuOrangeSoulGameplay
    {
        internal const float LogicFps = 30;
        internal const float ChargeFull = 16;
        internal static bool IsDashing = false;
        internal static bool IsChargeHeld = false;
        internal static bool Hitstop;
        internal static float Charge01 = 0;
        internal static float DashPushDr = 0;
        internal static float WorldTimeScale = 1;
        internal static float? CameraSpeedOverrideDr;
        internal static bool ChargeInputLocked;
        internal static float CameraBaseDr;
        internal static float CameraSpeedDr = 0;
        internal static float FakeCamXDr;
        internal static float VisualFakeCamXDr = 0;
        internal static float ForwardSign;
        internal static float FacingRadians;
        internal static void PlaceLogicPosition(DanmakuSoul s) { }
        internal static void SetHitShiftX(DanmakuSoul s, float x) { }
        internal static void SetCameraBaseDr(float x) => CameraBaseDr = x;
        internal static void SetForwardSign(float x) => ForwardSign = x;
        internal static void SetFacingRadians(float x) => FacingRadians = x;
        internal static void InterruptCharge() { }
    }
    internal static class DanmakuOrangeSoulAssets { internal const float PixelScale = 2; internal const float HeartSourceSize = 20; internal static Color GmOrange => Colors.Orange; internal static Texture2D HeartWhite(int i) => new(); }
    internal static class DanmakuOrangeSoulScroll { internal static float Alpha; internal static Control? Pinned; internal static bool Suppressed; internal static void Restart() { } internal static void SetPinnedHost(Control? c) => Pinned = c; internal static void SetGrayRodSuppressed(bool b) => Suppressed = b; }
    internal static class DanmakuOrangeSoulSounds { internal static void PlayCue(string s, float v, float p) { } }
    internal static class DanmakuCombatSounds { internal static void PlayGreatShine(float f) { } internal static void PlayScratch() { } }
    internal static class DanmakuTutorialSounds { internal static void PlayNoise() { } internal static void PlayClosetImpact() { } }
    internal static class DanmakuTensionPoints { internal static void AddPercent(float f, ulong? player) { } }
    internal static class DanmakuGraze { internal static void SetLyingFlat(bool b) { } internal static void SetTipRadians(float r) { } }
    internal static class DanmakuPatternRandom { internal static void Initialize(RandomNumberGenerator r, string s) { } }
    internal class DanmakuScreenDim { internal static List<DanmakuScreenDim> Instances = []; internal DanmakuScreenDim() => Instances.Add(this); internal Control Node = new(); internal static DanmakuScreenDim Create(Node n, int z) => new(); internal void Tick(float a) { } internal void Free() => Node.QueueFree(); }
    internal class DanmakuWorldSlowMotion { internal static List<DanmakuWorldSlowMotion> Instances = []; internal DanmakuWorldSlowMotion() => Instances.Add(this); internal int Count => 0; internal bool Restored; internal static DanmakuWorldSlowMotion Capture(params object?[] nodes) => new(); internal void Apply(float s) { } internal void Restore() => Restored = true; }
    internal class DanmakuZHoldPrompt { internal static List<DanmakuZHoldPrompt> Instances = []; internal DanmakuZHoldPrompt() => Instances.Add(this); internal const float KeyHalfHeight = 12; internal bool IsGone; internal bool Freed; internal static DanmakuZHoldPrompt Create(Control n, int z) => new(); internal void SetAnchorGlobal(Vector2 v) { } internal void Tick(float dt, bool h, float c) { } internal void Retire() => IsGone = true; internal void Free() => Freed = true; }
    internal static class DanmakuMawlerStrikeBullet { internal const float DefaultHitSeconds = .1f; internal const float DefaultLifeSeconds = .2f; internal static DanmakuBullet Create(Rect2 r, int d, bool flipHorizontal) => new(); }
    internal static class DanmakuExclamationWarning { internal record Spec; internal static Spec ForRegion(Rect2 r, float s) => new(); internal static Task PlayAllAsync(Control c, List<Spec> s) => Task.CompletedTask; }
    internal static partial class DanmakuBulletResolveAction { internal static Task ResolveContactAsync(Creature p, MonsterModel e, int d, string s, uint i) => Task.CompletedTask; }
}
namespace BBT_STR.Combat.Patterns
{
    internal class DanmakuCeremonialBeastRig
    {
        internal static List<DanmakuCeremonialBeastRig> Instances = [];
        internal DanmakuCeremonialBeastRig() => Instances.Add(this);
        internal bool IsValid => true;
        internal Rect2 Bounds = new(600, 0, 80, 100);
        internal float Speed = 1;
        internal bool Restored;
        internal static DanmakuCeremonialBeastRig AdoptOrCreate(MonsterModel e) => new();
        internal void Restore() => Restored = true;
        internal float? GetSpineTimeScale() => Speed;
        internal void SetSpineTimeScale(float s) => Speed = s;
        internal void Lift(int z) { }
        internal void SustainAboveBox() { }
        internal bool Overlaps(Rect2 r, out int tested) { tested = 1; return Bounds.Intersects(r); }
        internal bool Overlaps(Rect2 r) => Bounds.Intersects(r);
        internal Vector2 BodyGlobal => Bounds.Position;
        internal void Place(float x, float y) => Place(x, new Vector2(0, y));
        internal bool TryVisualGlobalRect(out Rect2 r) { r = Bounds; return true; }
        internal void PlayHurt() { }
        internal void PlayEndCharge() { }
        internal void PlayCry() { }
        internal bool TryMountCryWave(Node n) => false;
        internal void PlayStand() { }
        internal void PlayCharge() { }
        internal void SetFlash(float a) { }
        internal void Place(float x, Vector2 jitter = default) => Bounds = new(new Vector2(600 + x, 0) + jitter, Bounds.Size);
        internal void UpdateShape() { }
        internal bool TryLeadInBand(float y, float end, out float lead) { lead = Bounds.Position.X; return true; }
    }
    internal class DanmakuCeremonialBeastHitFx { internal void Play(Node n, Vector2 p, bool s, int z) { } internal void Tick(float dt) { } internal void Clear() { } }
    internal enum DanmakuCeremonialBeastCryStarKind { Border, ClockwiseLine, CounterClockwiseLine, Orbit, Conveyor }
    internal static class DanmakuCryBorderStars
    {
        internal static void Spawn(DanmakuBulletField field, Rect2 bounds, MonsterModel enemy, int damage,
            float grazePoints = 0f) { }
    }
    internal static class DanmakuCeremonialBeastCryStarBullet
    {
        internal const float MidBandExtentPx = 20, DrawnSoulHeightPx = 40, HitboxScale = 1, MidBandPaceScale = .88f,
            MidBandYSpeedScale = 1, NonConveyorMotionScale = 1, OrbitRadiusScale = 1, PoseEaseRate = 1,
            ConveyorGapPx = 40, ConveyorSpeedPx = 20, ConveyorSpeedScale = 1;
        internal static DanmakuBullet Create(DanmakuCeremonialBeastCryStarKind kind, Vector2 center, float entryCamXDr,
            float spin, float spinRate, float bobAmp, float bobOmega, int damage, MonsterModel damageSource,
            float orbitRadius, float orbitOmega, float orbitPhase, float beltSpeedPxPerSec, float loopPeriod,
            float loopOffset, float pathSpeedScale, float bobPhase, float grazePoints = 0f) => new();
    }
}
