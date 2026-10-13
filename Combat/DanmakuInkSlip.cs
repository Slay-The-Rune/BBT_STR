using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 墨渍打滑。椭圆只测灵魂中心；不造成伤害、不可擦、不能被消。
/// 画在子弹层下面、战斗框背景上面。只改本地灵魂的移动，不另做位置广播。
/// 多滩重叠不叠加。离开后用 <see cref="DanmakuInkletConstants.SlipExitK"/> 过渡
/// <see cref="DanmakuInkletConstants.SlipExitTime"/> 秒，再回到平时的瞬时速度。
/// </summary>
internal static class DanmakuInkSlip
{
    private static readonly List<Puddle> Puddles = [];

    private static Control? _layer;

    private static SceneTree? _tree;

    private static Callable? _frameCallable;

    private static ulong _lastTickMsec;

    private static Vector2 _velocity;

    private static bool _inside;

    private static float _exitRemaining;

    private static ImageTexture? _ellipseTexture;

    internal static bool HasPuddle => Puddles.Count > 0;

    internal static void Spawn(DanmakuArena arena, Vector2 center, float rx, float lifetimeSeconds)
    {
        if (arena == null || !GodotObject.IsInstanceValid(arena.Interior))
            return;

        rx = Mathf.Max(1f, rx);
        var ry = rx * DanmakuInkletConstants.PuddleRyOverRx;
        var node = CreateVisual(center, rx, ry);
        EnsureLayer(arena).AddChildSafely(node);
        Puddles.Add(new Puddle(node, center, rx, ry, Mathf.Max(0.05f, lifetimeSeconds)));
        EnsureTicking(arena.Interior);
    }

    /// <summary>下一场弹幕开始前清掉残留墨渍，并停掉打滑惯性。</summary>
    internal static void ClearForNewPattern()
    {
        foreach (var puddle in Puddles)
        {
            if (GodotObject.IsInstanceValid(puddle.Node))
                puddle.Node.QueueFree();
        }

        Puddles.Clear();
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
            _layer.QueueFree();

        _layer = null;
        StopTicking();
        _velocity = Vector2.Zero;
        _inside = false;
        _exitRemaining = 0f;
    }

    internal static bool Contains(Vector2 soulCenter)
    {
        foreach (var puddle in Puddles)
        {
            if (puddle.Contains(soulCenter))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 墨渍内或离渍过渡中接管移动。返回 false 时调用方走平时的瞬时速度。
    /// </summary>
    internal static bool TryIntegrate(DanmakuSoul soul, float dt)
    {
        if (dt <= 0f || !GodotObject.IsInstanceValid(soul.Node))
            return false;

        var center = soul.GetHitbox().GetCenter();
        var inside = Contains(center);
        var speed = soul.GetPlanarMoveSpeedPxPerSec();

        if (inside)
        {
            _inside = true;
            _exitRemaining = 0f;
            Step(soul, dt, speed, DanmakuInkletConstants.SlipK);
            return true;
        }

        if (_inside)
        {
            _inside = false;
            _exitRemaining = DanmakuInkletConstants.SlipExitTime;
        }

        if (_exitRemaining <= 0f)
            return false;

        var step = Mathf.Min(dt, _exitRemaining);
        Step(soul, step, speed, DanmakuInkletConstants.SlipExitK);
        _exitRemaining -= step;
        var rest = dt - step;
        if (rest > 0.0001f)
        {
            ApplyInstant(soul, rest, speed);
            _velocity = Vector2.Zero;
            soul.ClampIntoPlayable();
        }

        return true;
    }

    private static void ApplyInstant(DanmakuSoul soul, float dt, float speed)
    {
        var direction = DanmakuInput.ReadMoveDirection();
        if (direction == Vector2.Zero)
            return;

        soul.Node.Position += direction.Normalized() * speed * dt;
    }

    private static void Step(DanmakuSoul soul, float dt, float speed, float response)
    {
        var direction = DanmakuInput.ReadMoveDirection();
        var target = direction == Vector2.Zero ? Vector2.Zero : direction.Normalized() * speed;
        var blend = 1f - Mathf.Exp(-response * dt);
        _velocity += (target - _velocity) * blend;

        var before = soul.Node.Position;
        soul.Node.Position = before + _velocity * dt;
        soul.ClampIntoPlayable();
        var actual = soul.Node.Position - before;
        if (dt > 0.0001f)
            _velocity = actual / dt;
    }

    private static Control EnsureLayer(DanmakuArena arena)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            if (_layer.GetParent() == arena.Interior)
                return _layer;

            _layer.QueueFree();
        }

        _layer = new Control
        {
            Name = "InkSlipLayer",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = false,
            // 相对父节点的负 Z 会画到 Interior 黑底后面。Z=0 且排在子节点最前：盖住背景，低于后加入的弹场。
            ZIndex = 0,
        };
        arena.Interior.AddChildSafely(_layer);
        if (_layer.GetParent() == arena.Interior)
            arena.Interior.MoveChild(_layer, 0);

        return _layer;
    }

    private static Control CreateVisual(Vector2 center, float rx, float ry)
    {
        var size = new Vector2(rx * 2f, ry * 2f);
        var node = new TextureRect
        {
            Name = "InkPuddle",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = GetEllipseTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Size = size,
            PivotOffset = size * 0.5f,
            Position = center - size * 0.5f,
            Scale = Vector2.Zero,
            Modulate = DanmakuInkletConstants.InkColor with { A = 0f },
        };
        return node;
    }

    private static void EnsureTicking(Node anchor)
    {
        if (_frameCallable.HasValue && _tree != null && GodotObject.IsInstanceValid(_tree))
            return;

        if (!GodotObject.IsInstanceValid(anchor))
            return;

        var tree = anchor.GetTree();
        if (tree == null)
            return;

        _tree = tree;
        _frameCallable ??= Callable.From(OnFrame);
        _lastTickMsec = 0;
        if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _frameCallable.Value))
            tree.Connect(SceneTree.SignalName.ProcessFrame, _frameCallable.Value);
    }

    private static void StopTicking()
    {
        if (_tree != null && _frameCallable.HasValue && GodotObject.IsInstanceValid(_tree)
            && _tree.IsConnected(SceneTree.SignalName.ProcessFrame, _frameCallable.Value))
            _tree.Disconnect(SceneTree.SignalName.ProcessFrame, _frameCallable.Value);

        _tree = null;
        _lastTickMsec = 0;
    }

    private static void OnFrame()
    {
        if (Puddles.Count == 0)
        {
            StopTicking();
            return;
        }

        var now = Time.GetTicksMsec();
        // 弹幕时间轴和子弹在时停 / 蓝魂冲刺冻结里都不走。墨渍寿命跟同一套钟，避免冻结时提前消失。
        if (DanmakuTimeStopController.IsActive || DanmakuBlueSoulGameplay.IsDashFreezeActive)
        {
            _lastTickMsec = now;
            return;
        }

        var dt = _lastTickMsec == 0 ? 1f / 60f : Mathf.Min(0.1f, (now - _lastTickMsec) / 1000f);
        _lastTickMsec = now;
        Tick(dt);
    }

    private static void Tick(float dt)
    {
        for (var i = Puddles.Count - 1; i >= 0; i--)
        {
            var puddle = Puddles[i];
            if (!GodotObject.IsInstanceValid(puddle.Node))
            {
                Puddles.RemoveAt(i);
                continue;
            }

            puddle.Age += dt;
            if (puddle.Age >= puddle.Lifetime)
            {
                puddle.Node.QueueFree();
                Puddles.RemoveAt(i);
                continue;
            }

            var appear = DanmakuInkletConstants.PuddleAppearSeconds <= 0f
                ? 1f
                : Mathf.Clamp(puddle.Age / DanmakuInkletConstants.PuddleAppearSeconds, 0f, 1f);
            var fadeStart = puddle.Lifetime - DanmakuInkletConstants.PuddleFadeSeconds;
            var fade = puddle.Age <= fadeStart || DanmakuInkletConstants.PuddleFadeSeconds <= 0f
                ? 1f
                : Mathf.Clamp(1f - (puddle.Age - fadeStart) / DanmakuInkletConstants.PuddleFadeSeconds, 0f, 1f);
            puddle.VisualScale = appear;
            puddle.Node.Scale = new Vector2(appear, appear);
            puddle.Node.Modulate = DanmakuInkletConstants.InkColor with
            {
                A = DanmakuInkletConstants.InkAlpha * fade,
            };
        }
    }

    private static ImageTexture GetEllipseTexture()
    {
        if (_ellipseTexture != null && GodotObject.IsInstanceValid(_ellipseTexture))
            return _ellipseTexture;

        const int n = 64;
        var image = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var center = (n - 1) * 0.5f;
        var radius = n * 0.5f;
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var dx = (x + 0.5f - (center + 0.5f)) / radius;
                var dy = (y + 0.5f - (center + 0.5f)) / radius;
                var a = dx * dx + dy * dy <= 1f ? 1f : 0f;
                image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        _ellipseTexture = ImageTexture.CreateFromImage(image);
        return _ellipseTexture;
    }

    private sealed class Puddle(Control node, Vector2 center, float rx, float ry, float lifetime)
    {
        internal Control Node { get; } = node;

        internal float Lifetime { get; } = lifetime;

        internal float Age { get; set; }

        internal float VisualScale { get; set; }

        private readonly Vector2 _center = center;

        private readonly float _rx = rx;

        private readonly float _ry = ry;

        internal bool Contains(Vector2 point)
        {
            var scale = VisualScale;
            if (scale <= 0.001f)
                return false;

            var rx = _rx * scale;
            var ry = _ry * scale;
            var dx = (point.X - _center.X) / rx;
            var dy = (point.Y - _center.Y) / ry;
            return dx * dx + dy * dy <= 1f;
        }
    }
}
