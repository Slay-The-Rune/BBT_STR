using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary><c>hb</c> 碰撞箱调试叠层：弹幕黄框、灵魂白框。</summary>
internal static class DanmakuHitboxDebug
{
    private const float BorderWidth = 1.5f;

    private static readonly Color BulletColor = Colors.Yellow;

    private static readonly Color SoulColor = Colors.White;

    /// <summary>蔚蓝调试里受伤盒是绿色，叠在白色实体碰撞之上。</summary>
    private static readonly Color HurtColor = new(0.45f, 1f, 0.35f);

    /// <summary>尖刺、圆刺和异鸟撞击盒。</summary>
    private static readonly Color HazardColor = new(1f, 0.28f, 0.22f);

    private static bool _enabled;

    private static Control? _overlayHost;

    private static Callable? _processFrameCallable;

    private static Callable? _syncDeferredCallable;

    private static SceneTree? _processFrameTree;

    private static readonly List<Control> _frames = [];

    private static readonly List<Line2D> _circles = [];

    private static int _activeFrameCount;

    private static int _activeCircleCount;

    internal static bool IsEnabled => _enabled;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static bool Toggle()
    {
        SetEnabled(!_enabled);
        return _enabled;
    }

    internal static void SetEnabled(bool enabled)
    {
        if (_enabled == enabled)
            return;

        if (enabled)
            InvalidateStaleOverlayHost();

        _enabled = enabled;

        if (_enabled)
        {
            EnsureOverlayHost();
            SetFrameSignalConnected(true);
            SyncOverlays();
            return;
        }

        SetFrameSignalConnected(false);
        HideAllFrames();
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        SetEnabled(false);
        DestroyOverlayHost();
    }

    internal static void OnArenaDetached()
    {
        SetFrameSignalConnected(false);
        DestroyOverlayHost();
    }

    private static void EnsureOverlayHost()
    {
        InvalidateStaleOverlayHost();

        var interior = DanmakuArenaHost.Arena?.Interior;
        if (interior == null || !GodotObject.IsInstanceValid(interior))
            return;

        if (_overlayHost != null && _overlayHost.GetParent() == interior)
            return;

        DestroyOverlayHost();

        _overlayHost = new Control
        {
            Name = "HitboxDebugOverlay",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 50,
        };
        interior.AddChildSafely(_overlayHost);
        _overlayHost.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    private static void DestroyOverlayHost()
    {
        _frames.Clear();
        _circles.Clear();
        _activeFrameCount = 0;
        _activeCircleCount = 0;

        if (_overlayHost != null)
        {
            if (GodotObject.IsInstanceValid(_overlayHost))
                _overlayHost.QueueFree();
            _overlayHost = null;
        }
    }

    private static void InvalidateStaleOverlayHost()
    {
        if (_overlayHost != null && !GodotObject.IsInstanceValid(_overlayHost))
            _overlayHost = null;
    }

    private static void OnProcessFrame()
    {
        if (!_enabled)
            return;

        EnsureOverlayHost();
        // ProcessFrame 回调按连接顺序执行；hb 常比灵魂移动更早连接，
        // 同帧内会读到上一帧位置。延后到 idle flush（绘制前）再采样。
        _syncDeferredCallable ??= Callable.From(SyncOverlays);
        _syncDeferredCallable.Value.CallDeferred();
    }

    private static void SyncOverlays()
    {
        if (_overlayHost == null || !GodotObject.IsInstanceValid(_overlayHost))
            return;

        _activeFrameCount = 0;
        _activeCircleCount = 0;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null || !GodotObject.IsInstanceValid(arena.Node) || !arena.Node.Visible)
        {
            HideAllFrames();
            return;
        }

        var bulletField = arena.BulletField;
        if (bulletField != null)
        {
            bulletField.CollectDebugHitboxes(
                rect => AddRect(rect, BulletColor),
                (center, size, rotation) => AddOrientedRect(center, size, rotation, BulletColor));
        }

        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.Node.Visible)
                continue;

            var parent = soul.Node.GetParent() as CanvasItem;
            if (DanmakuBlueSoulGameplay.IsActive)
            {
                AddRect(ToOverlaySpace(soul.GetMovementWorldRect(), parent), SoulColor);
                AddRect(ToOverlaySpace(soul.GetHurtboxWorldRect(), parent), HurtColor);
            }
            else
            {
                AddRect(ToOverlaySpace(soul.GetHitbox(), parent), SoulColor);
            }
        }

        DanmakuGreenSoulGameplay.CollectDebugHitboxes(rect => AddRect(rect, new Color(0.2f, 1f, 0.85f)));
        DanmakuCelesteRoomHost.Active?.CollectDebugHitboxes(
            (rect, source, color) => AddRect(ToOverlaySpace(rect, source), color),
            AddCircle);

        for (var i = _activeFrameCount; i < _frames.Count; i++)
            _frames[i].Visible = false;

        for (var i = _activeCircleCount; i < _circles.Count; i++)
            _circles[i].Visible = false;
    }

    private static void AddRect(Rect2 rect, Color color)
    {
        if (_overlayHost == null || rect.Size.X <= 0f || rect.Size.Y <= 0f)
            return;

        var frame = AcquireFrame();
        frame.Rotation = 0f;
        frame.PivotOffset = Vector2.Zero;
        frame.Position = rect.Position;
        frame.Size = rect.Size;
        frame.Visible = true;
        UpdateFrameColor(frame, color);
    }

    /// <summary>绕中心旋转的矩形。复用轴对齐框时必须把旋转清掉，否则下一发会带着上一发的角度。</summary>
    private static void AddOrientedRect(Vector2 center, Vector2 size, float rotationRadians, Color color)
    {
        if (_overlayHost == null || size.X <= 0f || size.Y <= 0f)
            return;

        var frame = AcquireFrame();
        frame.PivotOffset = size * 0.5f;
        frame.Position = center - size * 0.5f;
        frame.Rotation = rotationRadians;
        frame.Size = size;
        frame.Visible = true;
        UpdateFrameColor(frame, color);
    }

    /// <summary>
    /// <see cref="DanmakuSoul.GetHitbox"/> 在父节点空间；soul 挂在滚动房间上时需变到 interior 叠层。
    /// </summary>
    private static Rect2 ToOverlaySpace(Rect2 rectInSource, CanvasItem? source)
    {
        var a = ToOverlayPoint(rectInSource.Position, source);
        var b = ToOverlayPoint(rectInSource.End, source);
        var pos = new Vector2(Mathf.Min(a.X, b.X), Mathf.Min(a.Y, b.Y));
        var end = new Vector2(Mathf.Max(a.X, b.X), Mathf.Max(a.Y, b.Y));
        return new Rect2(pos, end - pos);
    }

    private static Vector2 ToOverlayPoint(Vector2 point, CanvasItem? source)
    {
        if (_overlayHost == null || source == null || !GodotObject.IsInstanceValid(source))
            return point;

        var src = source.GetGlobalTransformWithCanvas();
        var dstInv = _overlayHost.GetGlobalTransformWithCanvas().AffineInverse();
        return dstInv * (src * point);
    }

    private static void AddCircle(Vector2 center, float radius, CanvasItem source, Color color)
    {
        if (_overlayHost == null || radius <= 0f)
            return;

        var overlayCenter = ToOverlayPoint(center, source);
        var edge = ToOverlayPoint(center + new Vector2(radius, 0f), source);
        var overlayRadius = overlayCenter.DistanceTo(edge);
        var line = AcquireCircle();
        line.DefaultColor = color;
        line.Width = BorderWidth;
        line.Closed = true;
        line.ClearPoints();
        const int steps = 20;
        for (var i = 0; i < steps; i++)
        {
            var angle = i / (float)steps * Mathf.Tau;
            line.AddPoint(overlayCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * overlayRadius);
        }
    }

    private static Line2D AcquireCircle()
    {
        if (_overlayHost == null)
            throw new InvalidOperationException("Hitbox debug overlay host is missing.");

        if (_activeCircleCount < _circles.Count)
        {
            var existing = _circles[_activeCircleCount++];
            existing.Visible = true;
            return existing;
        }

        var line = new Line2D
        {
            Name = "HitCircle",
            Width = BorderWidth,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
        };
        _overlayHost.AddChildSafely(line);
        _circles.Add(line);
        _activeCircleCount++;
        return line;
    }

    private static Control AcquireFrame()
    {
        if (_overlayHost == null)
            throw new InvalidOperationException("Hitbox debug overlay host is missing.");

        if (_activeFrameCount < _frames.Count)
            return _frames[_activeFrameCount++];

        var frame = CreateBorderFrame();
        _overlayHost.AddChildSafely(frame);
        _frames.Add(frame);
        _activeFrameCount++;
        return frame;
    }

    private static Control CreateBorderFrame()
    {
        var frame = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        frame.AddChildSafely(CreateBorderStrip());
        frame.AddChildSafely(CreateBorderStrip());
        frame.AddChildSafely(CreateBorderStrip());
        frame.AddChildSafely(CreateBorderStrip());
        return frame;
    }

    private static ColorRect CreateBorderStrip() =>
        new()
        {
            Name = "Strip",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

    private static void UpdateFrameColor(Control frame, Color color)
    {
        var size = frame.Size;
        var width = BorderWidth;
        var strips = frame.GetChildren().OfType<ColorRect>().ToArray();
        if (strips.Length != 4)
            return;

        strips[0].Color = color;
        strips[0].Position = Vector2.Zero;
        strips[0].Size = new Vector2(size.X, width);

        strips[1].Color = color;
        strips[1].Position = new Vector2(0f, Mathf.Max(0f, size.Y - width));
        strips[1].Size = new Vector2(size.X, width);

        strips[2].Color = color;
        strips[2].Position = Vector2.Zero;
        strips[2].Size = new Vector2(width, size.Y);

        strips[3].Color = color;
        strips[3].Position = new Vector2(Mathf.Max(0f, size.X - width), 0f);
        strips[3].Size = new Vector2(width, size.Y);
    }

    private static void HideAllFrames()
    {
        foreach (var frame in _frames)
        {
            if (GodotObject.IsInstanceValid(frame))
                frame.Visible = false;
        }

        foreach (var circle in _circles)
        {
            if (GodotObject.IsInstanceValid(circle))
                circle.Visible = false;
        }

        _activeFrameCount = 0;
        _activeCircleCount = 0;
    }

    private static void SetFrameSignalConnected(bool connected)
    {
        if (connected)
        {
            var tree = ResolveSceneTree();
            if (tree == null)
                return;

            _processFrameTree = tree;
            _processFrameCallable ??= Callable.From(OnProcessFrame);

            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);

            return;
        }

        var disconnectTree = _processFrameTree;
        _processFrameTree = null;
        if (disconnectTree == null || !_processFrameCallable.HasValue)
            return;

        if (!GodotObject.IsInstanceValid(disconnectTree.Root))
            return;

        if (disconnectTree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            disconnectTree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }

    private static SceneTree? ResolveSceneTree()
    {
        var overlayTree = TryGetSceneTree(_overlayHost);
        if (overlayTree != null)
            return overlayTree;

        var arena = DanmakuArenaHost.Arena?.Node;
        var arenaTree = TryGetSceneTree(arena);
        if (arenaTree != null)
            return arenaTree;

        return Engine.GetMainLoop() as SceneTree;
    }

    private static SceneTree? TryGetSceneTree(Node? node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node))
            return null;

        return node.IsInsideTree() ? node.GetTree() : null;
    }
}
