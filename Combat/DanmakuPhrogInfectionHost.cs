using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 异蛙感染框：overlay 裁剪揭开 + 隐形边框判定。本场第一次盖满后一直留到战斗结束。
/// </summary>
internal static class DanmakuPhrogInfectionHost
{
    internal const int OverlayFrameCount = 30;

    internal const float OverlayFps = 12f;

    internal const float RingThicknessFieldPx = 20f;

    internal const float RingGrazePoints = 1f;

    internal const int RingDamage = 3;

    private const string OverlayRoot = "res://BBT_STR/images/overlays/n";

    private const float FeatherPx = 42f;

    private const string MaskShaderCode = """
        shader_type canvas_item;
        uniform float reveal : hint_range(0.0, 1.0) = 0.0;
        uniform float feather : hint_range(0.0, 0.5) = 0.12;
        void fragment() {
        	float edge = 1.0 - clamp(reveal, 0.0, 1.0);
        	float wobble = (fract(sin(dot(vec2(UV.x * 22.0, UV.y * 48.0), vec2(12.9898, 78.233))) * 43758.5453) - 0.5) * feather * 0.9;
        	float fade = reveal >= 0.999
        		? 1.0
        		: smoothstep(edge + wobble, edge + wobble + max(feather, 0.001), UV.y);
        	COLOR.a *= fade;
        }
        """;

    private static readonly Color FillColor = new(0.4f, 0.4f, 0.2f, 0.22f);

    private static Control? _root;

    private static Control? _clip;

    private static ColorRect? _fill;

    private static TextureRect? _overlay;

    private static Texture2D[]? _frames;

    private static float _revealOuterPx;

    private static float _animElapsed;

    private static MonsterModel? _attacker;

    private static ShaderMaterial? _maskMaterial;

    private static Callable? _visualProcessCallable;

    private static SceneTree? _visualProcessTree;

    private static ulong _lastVisualTickMsec;

    private static readonly List<DanmakuGrazeTarget> GrazeTargets = [];

    internal static bool HasCompletedCover { get; private set; }

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static bool HasCoveredThisCombat => HasCompletedCover;

    internal static void EnsureAttached(DanmakuArena arena, MonsterModel attacker)
    {
        _attacker = attacker;
        if (_root != null && GodotObject.IsInstanceValid(_root) && _root.GetParent() == arena.Node)
        {
            SyncLayout(arena);
            return;
        }

        DisposeVisuals();
        LoadFrames();
        EnsureMaskMaterial();

        var outer = arena.OuterSize;
        _root = new Control
        {
            Name = "PhrogInfectionOverlay",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1,
            Position = Vector2.Zero,
            Size = outer,
        };
        arena.Node.AddChildSafely(_root);

        _clip = new Control
        {
            Name = "Clip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = false,
            Position = Vector2.Zero,
            Size = outer,
        };
        _root.AddChildSafely(_clip);

        _fill = new ColorRect
        {
            Name = "Fill",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = FillColor,
            Position = Vector2.Zero,
            Size = outer,
            Material = _maskMaterial,
        };
        _clip.AddChildSafely(_fill);

        _overlay = new TextureRect
        {
            Name = "Overlay",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Position = Vector2.Zero,
            Size = outer,
            Material = _maskMaterial,
        };
        _clip.AddChildSafely(_overlay);

        ApplyReveal(arena, _revealOuterPx);
        ApplyOverlayFrame(0);
        SetVisualProcessConnected(true);
    }

    internal static void OnArenaShowing(DanmakuArena arena)
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
            return;

        if (_root.GetParent() != arena.Node)
            arena.Node.AddChildSafely(_root);

        _root.Visible = true;
        SyncLayout(arena);
        SetVisualProcessConnected(true);
    }

    internal static void SetRevealOuterPx(DanmakuArena arena, float revealOuterPx)
    {
        _revealOuterPx = Mathf.Clamp(revealOuterPx, 0f, arena.OuterSize.Y);
        ApplyReveal(arena, _revealOuterPx);
        if (_revealOuterPx >= arena.OuterSize.Y - 0.5f)
            HasCompletedCover = true;
    }

    internal static void CompleteCover(DanmakuArena arena)
    {
        SetRevealOuterPx(arena, arena.OuterSize.Y);
        HasCompletedCover = true;
    }

    internal static void OnSimulationBegan(DanmakuBulletField field, MonsterModel? attacker = null)
    {
        if (attacker != null)
            _attacker = attacker;

        if (_root == null || !GodotObject.IsInstanceValid(_root))
            return;

        UnregisterGraze(field);
        EnsureGrazeTargets();
        foreach (var target in GrazeTargets)
        {
            target.HasEnteredGrazeMask = false;
            field.RegisterGrazeTarget(target);
        }
    }

    internal static void Tick(DanmakuBulletField field, float _) =>
        TickRingDamage(field);

    internal static void CollectDebugHitboxes(Action<Rect2> add)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        foreach (var rect in EnumerateRingRects(arena))
            add(rect);
    }

    internal static void Dispose()
    {
        var field = DanmakuArenaHost.Arena?.BulletField;
        if (field != null)
            UnregisterGraze(field);

        DisposeVisuals();
        SetVisualProcessConnected(false);
        _revealOuterPx = 0f;
        _animElapsed = 0f;
        _attacker = null;
        HasCompletedCover = false;
        GrazeTargets.Clear();
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Dispose();
    }

    private static void LoadFrames()
    {
        if (_frames != null)
            return;

        _frames = new Texture2D[OverlayFrameCount];
        for (var i = 0; i < OverlayFrameCount; i++)
        {
            var path = $"{OverlayRoot}/infection_{i:00}.png";
            if (ResourceLoader.Exists(path))
                _frames[i] = GD.Load<Texture2D>(path);
        }
    }

    private static void ApplyOverlayFrame(int index)
    {
        if (_overlay == null || !GodotObject.IsInstanceValid(_overlay) || _frames == null)
            return;

        var frame = _frames[Mathf.Clamp(index, 0, OverlayFrameCount - 1)];
        if (frame != null)
            _overlay.Texture = frame;
    }

    private static void SyncLayout(DanmakuArena arena)
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
            return;

        _root.Size = arena.OuterSize;
        if (_clip != null)
            _clip.Size = arena.OuterSize;
        if (_fill != null)
            _fill.Size = arena.OuterSize;
        if (_overlay != null)
            _overlay.Size = arena.OuterSize;
        ApplyReveal(arena, _revealOuterPx);
    }

    private static void ApplyReveal(DanmakuArena arena, float revealOuterPx)
    {
        if (_clip == null || !GodotObject.IsInstanceValid(_clip) || _root == null)
            return;

        var outer = arena.OuterSize;
        var height = Mathf.Clamp(revealOuterPx, 0f, outer.Y);
        var reveal = outer.Y <= 0.5f ? 0f : height / outer.Y;
        _clip.Visible = height > 0.5f;
        _clip.Position = Vector2.Zero;
        _clip.Size = outer;
        _clip.ClipContents = false;
        if (_fill != null)
            _fill.Position = Vector2.Zero;
        if (_overlay != null)
            _overlay.Position = Vector2.Zero;

        if (_maskMaterial != null)
        {
            var feather = reveal >= 0.999f
                ? 0f
                : Mathf.Min(FeatherPx / outer.Y, Mathf.Max(0.02f, reveal * 0.45f));
            _maskMaterial.SetShaderParameter("reveal", reveal);
            _maskMaterial.SetShaderParameter("feather", feather);
        }
    }

    private static void EnsureMaskMaterial()
    {
        if (_maskMaterial != null)
            return;

        _maskMaterial = new ShaderMaterial
        {
            Shader = new Shader { Code = MaskShaderCode },
        };
    }

    private static void TickVisual(float delta)
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
            return;

        if (_revealOuterPx <= 0.5f && !HasCompletedCover)
            return;

        if (DanmakuTimeStopController.IsActive)
            return;

        _animElapsed += delta;
        var frame = (int)(_animElapsed * OverlayFps) % OverlayFrameCount;
        if (frame < 0)
            frame = 0;
        ApplyOverlayFrame(frame);
    }

    private static void OnVisualProcess()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root) || !_root.IsVisibleInTree())
            return;

        var now = Time.GetTicksMsec();
        var delta = _lastVisualTickMsec == 0 ? 1f / 60f : Mathf.Min(0.1f, (now - _lastVisualTickMsec) / 1000f);
        _lastVisualTickMsec = now;
        TickVisual(delta);
    }

    private static void SetVisualProcessConnected(bool connected)
    {
        if (connected)
        {
            if (_root == null || !GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree())
                return;

            var tree = _root.GetTree();
            if (tree == null)
                return;

            _visualProcessTree = tree;
            _visualProcessCallable ??= Callable.From(OnVisualProcess);
            _lastVisualTickMsec = 0;
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _visualProcessCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _visualProcessCallable.Value);
            return;
        }

        var disconnectTree = _visualProcessTree;
        _visualProcessTree = null;
        if (disconnectTree == null || !_visualProcessCallable.HasValue)
            return;

        if (disconnectTree.IsConnected(SceneTree.SignalName.ProcessFrame, _visualProcessCallable.Value))
            disconnectTree.Disconnect(SceneTree.SignalName.ProcessFrame, _visualProcessCallable.Value);
    }

    private static void EnsureGrazeTargets()
    {
        if (GrazeTargets.Count > 0)
            return;

        GrazeTargets.Add(CreateGrazeTarget(0));
        GrazeTargets.Add(CreateGrazeTarget(1));
        GrazeTargets.Add(CreateGrazeTarget(2));
        GrazeTargets.Add(CreateGrazeTarget(3));
    }

    private static DanmakuGrazeTarget CreateGrazeTarget(int index) =>
        new()
        {
            GrazePoints = RingGrazePoints,
            GetHitbox = () =>
            {
                var arena = DanmakuArenaHost.Arena;
                if (arena == null)
                    return default;

                var i = 0;
                foreach (var rect in EnumerateRingRects(arena))
                {
                    if (i == index)
                        return rect;
                    i++;
                }

                return default;
            },
        };

    private static void UnregisterGraze(DanmakuBulletField field)
    {
        foreach (var target in GrazeTargets)
            field.UnregisterGrazeTarget(target);
    }

    private static void TickRingDamage(DanmakuBulletField field)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null || _attacker == null)
            return;

        var soul = arena.LocalSoul;
        if (soul == null || !soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
            return;

        if (soul.BoundPlayerNetId is not ulong netId)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        var creature = combatState?.Players.FirstOrDefault(p => p.NetId == netId)?.Creature;
        if (creature == null || creature.IsDead)
            return;

        if (DanmakuInvulnerability.IsInvulnerable(creature))
            return;

        var soulHitbox = soul.GetHitbox();
        foreach (var rect in EnumerateRingRects(arena))
        {
            if (rect.Size.X <= 0f || rect.Size.Y <= 0f)
                continue;

            if (!DanmakuBulletCollision.Intersects(soulHitbox, rect))
                continue;

            TaskHelper.RunSafely(DanmakuBulletHit.TryApplyHitAsync(creature, _attacker, RingDamage));
            return;
        }
    }

    internal static IEnumerable<Rect2> EnumerateRingRects(DanmakuArena arena)
    {
        var playable = arena.BulletCoordinateBounds;
        var outerH = arena.OuterSize.Y;
        var border = 12f;
        var visibleInner = Mathf.Clamp(_revealOuterPx - border, 0f, playable.Size.Y);
        if (visibleInner <= 0.5f)
            yield break;

        var thickness = RingThicknessFieldPx;
        var left = playable.Position.X;
        var top = playable.Position.Y;
        var right = playable.End.X;
        var bottom = playable.End.Y;
        var width = playable.Size.X;
        var coveredTop = bottom - visibleInner;

        var bottomH = Mathf.Min(thickness, visibleInner);
        yield return new Rect2(left, bottom - bottomH, width, bottomH);

        var sideH = visibleInner;
        var sideTop = coveredTop;
        yield return new Rect2(left, sideTop, thickness, sideH);
        yield return new Rect2(right - thickness, sideTop, thickness, sideH);

        if (visibleInner >= playable.Size.Y - 0.5f)
            yield return new Rect2(left, top, width, thickness);
    }

    private static void DisposeVisuals()
    {
        if (_root != null && GodotObject.IsInstanceValid(_root))
            _root.QueueFree();

        _root = null;
        _clip = null;
        _fill = null;
        _overlay = null;
    }
}
