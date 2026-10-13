using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 大啃的框：左边藤蔓把框推到嘴边后收回。朝嘴的一边被咬下一小块，挥击再按咬点把框拧过去。
/// </summary>
internal sealed class DanmakuVineShamblerChompHost : IDisposable
{
    private readonly DanmakuArena _arena;

    private readonly Vector2 _savedOffset;

    private readonly List<PushVine> _vines = [];

    private Vector2[] _poly;

    private bool _vinesRetracted;

    private static Curve? _taper;

    private Polygon2D? _fill;

    private Line2D? _border;

    private Polygon2D? _chunkFill;

    private Line2D? _chunkEdge;

    private float _time;

    private float _borderFlash;

    private bool _chromeHidden;

    private bool _disposed;

    internal DanmakuVineShamblerChompHost(DanmakuArena arena)
    {
        _arena = arena;
        _savedOffset = arena.LayoutOffset;
        _poly = Rectangle();
    }

    internal Vector2[] Polygon => _poly;

    internal Vector2 Core => _arena.Interior.Size * 0.5f;

    internal async Task PushTowardMouthAsync(MonsterModel enemy)
    {
        if (_disposed)
            return;

        HideChrome();
        EnsureVisuals();
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);

        var start = _arena.LayoutOffset;
        var delta = ComputePush(enemy);
        var elapsed = 0f;
        var duration = DanmakuVineShamblerChompConstants.PushSeconds;
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            var t = EaseOutCubic(Mathf.Clamp(elapsed / duration, 0f, 1f));
            _arena.ApplyLayoutOffset(start + delta * t);
            SyncVines(Mathf.Lerp(0.22f, 1f, t), retract: 0f);
        }

        _arena.ApplyLayoutOffset(start + delta);
        SyncVines(1f, retract: 0f);
    }

    /// <summary>推到位之后把藤收回屏幕左边。后面的啃和挥击不再留着这几根。</summary>
    internal async Task RetractVinesAsync()
    {
        if (_disposed || _vinesRetracted)
            return;

        var elapsed = 0f;
        var duration = DanmakuVineShamblerChompConstants.VineRetractSeconds;
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            var t = EaseInCubic(Mathf.Clamp(elapsed / duration, 0f, 1f));
            SyncVines(Mathf.Lerp(1f, 0.2f, t), t);
        }

        _vinesRetracted = true;
        foreach (var vine in _vines)
        {
            if (GodotObject.IsInstanceValid(vine.Shade))
                vine.Shade.Visible = false;
            if (GodotObject.IsInstanceValid(vine.Body))
                vine.Body.Visible = false;
        }
    }

    internal bool TryPlanBite(int biteIndex, out DanmakuVineShamblerChompGeometry.BitePlan plan) =>
        DanmakuVineShamblerChompGeometry.TryPlanBite(_poly, Vector2.Right, biteIndex, out plan);

    internal bool TryPlanSimpleBite(int biteIndex, out DanmakuVineShamblerChompGeometry.BitePlan plan) =>
        DanmakuVineShamblerChompGeometry.TryPlanSimpleBite(_poly, Vector2.Right, biteIndex, out plan);

    internal void HideChunk() => SyncShape(_poly, chunk: null);

    internal async Task ShowTelegraphAsync(DanmakuVineShamblerChompGeometry.BitePlan plan)
    {
        SyncShape(_poly, plan.Chunk);
        var elapsed = 0f;
        var duration = DanmakuVineShamblerChompConstants.TelegraphSeconds;
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            PulseChunk(elapsed);
            SyncVines(1f);
        }
    }

    internal void CommitBite(DanmakuVineShamblerChompGeometry.BitePlan plan)
    {
        _poly = plan.Kept;
        _borderFlash = 1f;
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);
        Tick(0f);
    }

    /// <summary>
    /// 挥击已经开播。框先停一停，再顺着这一口的力矩拧过去：起手慢，冲过落点，再阻尼收回。
    /// 咬在重心下方就顺时针，咬在上方就逆时针；正中的一口才两边都可能。
    /// </summary>
    internal async Task RotateFromBiteAsync(DanmakuVineShamblerChompGeometry.BitePlan plan)
    {
        await HoldAsync(DanmakuVineShamblerChompConstants.SwipeWindupSeconds);
        if (_disposed)
            return;

        var from = Copy(_poly);
        var pivot = DanmakuVineShamblerChompGeometry.AreaCentroid(from);
        var offset = plan.BiteCentroid - pivot;
        // 嘴从右边往里推，力朝左。咬点在重心下方时框顺时针转。
        var torque = offset.Y;
        var bias = torque > 8f ? -1f : torque < -8f ? 1f : GD.Randf() < 0.5f ? -1f : 1f;
        if (Mathf.Abs(torque) >= 8f && GD.Randf() < 0.16f)
            bias = -bias;

        var magnitude = (float)GD.RandRange(
            DanmakuVineShamblerChompConstants.RotateMinDegrees,
            DanmakuVineShamblerChompConstants.RotateMaxDegrees);
        magnitude += Mathf.Clamp(Mathf.Abs(torque) / 90f, 0f, 1f) * DanmakuVineShamblerChompConstants.RotateTorqueDegrees;
        var rest = Mathf.DegToRad(bias * magnitude);
        var elapsed = 0f;
        var duration = DanmakuVineShamblerChompConstants.SpringSeconds;
        var shook = false;
        var previous = 0f;
        var previousSpeed = 0f;
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            var angle = rest * Spring01(elapsed);
            var speed = Mathf.Abs(angle - previous) / Mathf.Max(dt, 0.001f);
            if (!shook && elapsed > 0.08f && speed + 0.02f < previousSpeed)
            {
                shook = true;
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
            }

            previousSpeed = speed;
            previous = angle;
            _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, pivot, angle);
            SyncShape(_poly, chunk: null);
            ApplyGameplay(_poly);
            SyncVines(1f, retract: 0f);
        }

        _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, pivot, rest);
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);
        await HoldAsync(DanmakuVineShamblerChompConstants.SwipeSettleSeconds);
    }

    internal async Task HoldAsync(float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            SyncVines(1f);
        }
    }

    internal void TickVines(float delta)
    {
        Tick(delta);
        SyncVines(1f);
    }

    internal async Task RestoreAsync()
    {
        if (_disposed || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        var from = Copy(_poly);
        var rect = Rectangle();
        var fromOffset = _arena.LayoutOffset;
        var center = Core;
        var bounds = new Rect2(Vector2.Zero, _arena.Interior.Size);
        var elapsed = 0f;
        var duration = DanmakuVineShamblerChompConstants.RestoreSeconds;
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            elapsed += dt;
            Tick(dt);
            var t = EaseInOut(Mathf.Clamp(elapsed / duration, 0f, 1f));
            var blended = new Vector2[from.Length];
            for (var i = 0; i < from.Length; i++)
            {
                var target = DanmakuVineShamblerChompGeometry.RayToRectBoundary(center, from[i], bounds);
                blended[i] = from[i].Lerp(target, t);
            }

            _poly = blended;
            SyncShape(_poly, chunk: null);
            ApplyGameplay(_poly);
            _arena.ApplyLayoutOffset(fromOffset.Lerp(_savedOffset, t));
            SyncVines(1f - t);
        }

        ClearGameplay();
        RestoreChrome();
        FreeVisuals();
        if (GodotObject.IsInstanceValid(_arena.Node))
            _arena.ApplyLayoutOffset(_savedOffset);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ClearGameplay();
        RestoreChrome();
        FreeVisuals();
    }

    private Vector2 ComputePush(MonsterModel enemy)
    {
        var node = _arena.Node;
        if (!GodotObject.IsInstanceValid(node))
            return new Vector2(DanmakuVineShamblerChompConstants.MinPushPx, 0f);

        var rightLocal = new Vector2(node.Size.X, node.Size.Y * 0.5f);
        var rightGlobal = node.GetGlobalTransformWithCanvas() * rightLocal;
        var mouth = DanmakuMonsterAnchor.TryGetSpitMouthGlobal(enemy);
        var desiredX = DanmakuVineShamblerChompConstants.MinPushPx;
        var desiredY = 0f;
        if (mouth is { } rawMouth)
        {
            var mouthPos = rawMouth + new Vector2(
                DanmakuVineShamblerChompConstants.ShamblerMouthOffsetX,
                DanmakuVineShamblerChompConstants.ShamblerMouthOffsetY);

            desiredX = Mathf.Max(desiredX, mouthPos.X - DanmakuVineShamblerChompConstants.MouthGapPx - rightGlobal.X);
            desiredY = mouthPos.Y - rightGlobal.Y;
        }

        var viewport = node.GetViewportRect().Size;
        var maxDx = viewport.X - 24f - rightGlobal.X;
        if (desiredX > maxDx)
            desiredX = Mathf.Max(24f, maxDx);

        var maxDown = viewport.Y - DanmakuArena.HandReservedBottomPx - 16f - (rightGlobal.Y + node.Size.Y * 0.5f);
        var maxUp = 16f - (rightGlobal.Y - node.Size.Y * 0.5f);
        if (maxDown >= maxUp)
            desiredY = Mathf.Clamp(desiredY, maxUp, maxDown);
        else
            desiredY = 0f;

        return new Vector2(desiredX, desiredY);
    }

    private void ApplyGameplay(Vector2[] draw)
    {
        var probe = DanmakuVineShamblerChompGeometry.SafeInteriorPoint(draw, Core);
        var gameplay = DanmakuVineShamblerChompGeometry.GameplayInset(
            draw,
            DanmakuVineShamblerChompConstants.GameplayInsetPx,
            probe);
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;

            soul.SetPolygonPlayable(gameplay);
        }
    }

    private void ClearGameplay()
    {
        var bounds = new Rect2(Vector2.Zero, _arena.Interior.Size);
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ScriptedMotion = false;
            soul.ClearPolygonPlayable();
            soul.ConfigurePlayableBounds(bounds);
            soul.ClampIntoPlayable();
        }
    }

    private void EnsureVisuals()
    {
        if (_fill != null)
            return;

        var interior = _arena.Interior;
        _fill = new Polygon2D
        {
            Name = "ChompFill",
            Color = DanmakuArena.FrameInteriorFill,
            Antialiased = false,
            ZIndex = -1,
        };
        _border = new Line2D
        {
            Name = "ChompBorder",
            Width = DanmakuArena.FrameBorderWidth,
            DefaultColor = DanmakuArena.FrameGreen,
            Closed = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = false,
            ZIndex = 5,
        };
        _chunkFill = new Polygon2D
        {
            Name = "ChompChunk",
            Color = new Color(1f, 0.24f, 0.08f, 0.55f),
            Antialiased = false,
            ZIndex = 1,
            Visible = false,
        };
        _chunkEdge = new Line2D
        {
            Name = "ChompChunkEdge",
            Width = 3f,
            DefaultColor = new Color(1f, 0.86f, 0.42f, 0.95f),
            Closed = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = false,
            ZIndex = 4,
            Visible = false,
        };
        interior.AddChildSafely(_fill);
        interior.AddChildSafely(_chunkFill);
        interior.AddChildSafely(_chunkEdge);
        interior.AddChildSafely(_border);

        var taper = TaperCurve();
        for (var i = 0; i < VineShapes.Length; i++)
        {
            var shape = VineShapes[i];
            var shade = MakeVineLine($"ChompVineShade{i}", shape.Width + 6f, new Color(0.04f, 0.16f, 0.05f), 2, taper);
            var body = MakeVineLine($"ChompVine{i}", shape.Width, new Color(0.20f, 0.58f, 0.16f), 3, taper);
            _arena.Node.AddChildSafely(shade);
            _arena.Node.AddChildSafely(body);
            _arena.Node.MoveChild(shade, 0);
            _arena.Node.MoveChild(body, 1);
            _vines.Add(new PushVine
            {
                Shade = shade,
                Body = body,
                YFrac = shape.YFrac,
                RootPullPx = shape.RootPullPx,
                SagScale = shape.SagScale,
                Phase = shape.Phase,
            });
        }
    }

    private void SyncShape(Vector2[] polygon, Vector2[]? chunk)
    {
        if (_fill == null || _border == null || _chunkFill == null || _chunkEdge == null)
            return;

        _fill.Polygon = polygon;
        _border.Points = polygon;
        var showChunk = chunk is { Length: >= 3 };
        _chunkFill.Visible = showChunk;
        _chunkEdge.Visible = showChunk;
        if (!showChunk)
            return;

        _chunkFill.Polygon = chunk;
        _chunkEdge.Points = chunk;
    }

    private void PulseChunk(float elapsed)
    {
        if (_chunkFill == null)
            return;

        var alpha = 0.42f + 0.28f * (0.5f + 0.5f * Mathf.Sin(elapsed * 9f));
        _chunkFill.Color = new Color(1f, 0.22f, 0.07f, alpha);
    }

    private void Tick(float delta)
    {
        _time += delta;
        if (_border == null || _borderFlash <= 0f)
            return;

        _borderFlash = Mathf.Max(0f, _borderFlash - delta * 9f);
        _border.DefaultColor = DanmakuArena.FrameGreen.Lerp(Colors.White, _borderFlash);
    }

    /// <param name="tension">0 松、下垂；1 绷直，只留一点弧和抖动。</param>
    /// <param name="retract">0 还顶在框上；1 已经收回屏幕左侧。</param>
    private void SyncVines(float tension, float retract = 0f)
    {
        if (_vinesRetracted || _vines.Count == 0 || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        tension = Mathf.Clamp(tension, 0f, 1f);
        retract = Mathf.Clamp(retract, 0f, 1f);
        var slack = 1f - tension;
        var interior = _arena.Interior;
        var global = _arena.Node.GetGlobalTransformWithCanvas();
        var toLocal = global.AffineInverse();
        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(_poly);
        var alpha = retract < 0.72f ? 1f : Mathf.Lerp(1f, 0f, (retract - 0.72f) / 0.28f);
        var modulate = new Color(1f, 1f, 1f, alpha);
        foreach (var vine in _vines)
        {
            if (!GodotObject.IsInstanceValid(vine.Body) || !GodotObject.IsInstanceValid(vine.Shade))
                continue;

            var y = bounds.Size.Y < 24f
                ? bounds.GetCenter().Y
                : Mathf.Lerp(bounds.Position.Y + 8f, bounds.End.Y - 8f, vine.YFrac);
            var contact = interior.Position + LeftPointAtY(_poly, y);
            var contactGlobal = global * contact;
            var root = toLocal * new Vector2(-36f - vine.RootPullPx, contactGlobal.Y);
            var liveTip = contact.Lerp(root + new Vector2(-20f, 14f * vine.SagScale), retract);
            var sag = Mathf.Lerp(16f, 56f * vine.SagScale, slack);
            var baseSway = Mathf.Sin(_time * 1.65f + vine.Phase);
            var delayed = Mathf.Sin(_time * 1.65f + vine.Phase - 0.75f);
            var wobble = Mathf.Sin(_time * 13.5f + vine.Phase) * 2.6f * tension;
            const int count = 8;
            var body = new Vector2[count];
            var shade = new Vector2[count];
            var control = (root + liveTip) * 0.5f + new Vector2(-28f * slack, sag);
            for (var s = 0; s < count; s++)
            {
                var t = s / (float)(count - 1);
                var env = Mathf.Sin(t * Mathf.Pi);
                var sway = Mathf.Lerp(baseSway, delayed, t) * Mathf.Lerp(5f, 18f, slack);
                var wave = Mathf.Sin(_time * 5.8f - t * 4.8f + vine.Phase) * (3.4f + 5.5f * slack);
                var point = Quad(root, control, liveTip, t);
                point += new Vector2(sway * env, (wave + wobble) * env);
                point = new Vector2(Mathf.Round(point.X), Mathf.Round(point.Y));
                body[s] = point;
                shade[s] = point + new Vector2(1f, 2f);
            }

            vine.Body.Points = body;
            vine.Shade.Points = shade;
            vine.Body.Modulate = modulate;
            vine.Shade.Modulate = modulate;
            vine.Body.Visible = alpha > 0.02f;
            vine.Shade.Visible = alpha > 0.02f;
        }
    }

    private static Vector2 LeftPointAtY(IReadOnlyList<Vector2> polygon, float y)
    {
        var best = float.MaxValue;
        var found = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var span = b.Y - a.Y;
            if (Mathf.Abs(span) < 0.001f)
                continue;
            var t = (y - a.Y) / span;
            if (t < 0f || t > 1f)
                continue;

            var x = Mathf.Lerp(a.X, b.X, t);
            if (x >= best)
                continue;

            best = x;
            found = true;
        }

        if (found)
            return new Vector2(best, y);

        var nearest = polygon.Count > 0 ? polygon[0] : new Vector2(0f, y);
        var nearestScore = float.MaxValue;
        for (var i = 0; i < polygon.Count; i++)
        {
            var score = Mathf.Abs(polygon[i].Y - y) * 8f + polygon[i].X;
            if (score >= nearestScore)
                continue;

            nearestScore = score;
            nearest = polygon[i];
        }

        return nearest;
    }

    private static Vector2 Quad(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        var u = 1f - t;
        return a * (u * u) + b * (2f * u * t) + c * (t * t);
    }

    private Vector2[] Rectangle()
    {
        var size = _arena.Interior.Size;
        return
        [
            Vector2.Zero,
            new Vector2(size.X, 0f),
            size,
            new Vector2(0f, size.Y),
        ];
    }

    private void HideChrome()
    {
        if (_chromeHidden)
            return;

        _arena.SetDefaultChromeVisible(false);
        _chromeHidden = true;
    }

    private void RestoreChrome()
    {
        if (!_chromeHidden || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        _arena.SetDefaultChromeVisible(true);
        _chromeHidden = false;
    }

    private void FreeVisuals()
    {
        Free(_fill);
        Free(_border);
        Free(_chunkFill);
        Free(_chunkEdge);
        foreach (var vine in _vines)
        {
            Free(vine.Shade);
            Free(vine.Body);
        }

        _vines.Clear();
        _fill = null;
        _border = null;
        _chunkFill = null;
        _chunkEdge = null;
    }

    private static void Free(Node? node)
    {
        if (node != null && GodotObject.IsInstanceValid(node))
            node.QueueFree();
    }

    private static Vector2[] Copy(Vector2[] polygon)
    {
        var copy = new Vector2[polygon.Length];
        polygon.CopyTo(copy, 0);
        return copy;
    }

    private static async Task<float> StepAsync()
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        return await DanmakuFrameWait.NextClampedDeltaAsync();
    }

    private static float EaseOutCubic(float t)
    {
        var u = 1f - t;
        return 1f - u * u * u;
    }

    private static float EaseInOut(float t) => t * t * (3f - 2f * t);

    private static float EaseInCubic(float t) => t * t * t;

    /// <summary>静止起步，冲过 1，再阻尼落回 1。</summary>
    private static float Spring01(float time)
    {
        var omega = DanmakuVineShamblerChompConstants.SpringOmega;
        var zeta = DanmakuVineShamblerChompConstants.SpringZeta;
        var wd = omega * Mathf.Sqrt(Mathf.Max(0.0001f, 1f - zeta * zeta));
        var decay = Mathf.Exp(-zeta * omega * time);
        var beta = zeta / Mathf.Sqrt(Mathf.Max(0.0001f, 1f - zeta * zeta));
        return 1f - decay * (Mathf.Cos(wd * time) + beta * Mathf.Sin(wd * time));
    }

    private static Curve TaperCurve()
    {
        if (_taper != null && GodotObject.IsInstanceValid(_taper))
            return _taper;

        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 1f), 0f, -0.12f);
        curve.AddPoint(new Vector2(0.55f, 0.7f), -0.18f, -0.4f);
        curve.AddPoint(new Vector2(1f, 0.22f), -0.35f, 0f);
        _taper = curve;
        return curve;
    }

    private static Line2D MakeVineLine(string name, float width, Color color, int z, Curve taper) =>
        new()
        {
            Name = name,
            Width = width,
            WidthCurve = taper,
            DefaultColor = color,
            JointMode = Line2D.LineJointMode.Sharp,
            BeginCapMode = Line2D.LineCapMode.Box,
            EndCapMode = Line2D.LineCapMode.Box,
            Antialiased = false,
            ZIndex = z,
        };

    private readonly record struct VineShape(float YFrac, float RootPullPx, float SagScale, float Width, float Phase);

    private static readonly VineShape[] VineShapes =
    [
        new(0.14f, 28f, 1.12f, 16f, 0.4f),
        new(0.33f, 70f, 0.84f, 11f, 1.6f),
        new(0.50f, 16f, 1.25f, 8f, 2.9f),
        new(0.68f, 58f, 0.92f, 14f, 4.2f),
        new(0.86f, 40f, 1.05f, 9f, 5.4f),
    ];

    private sealed class PushVine
    {
        internal Line2D Shade = null!;

        internal Line2D Body = null!;

        internal float YFrac;

        internal float RootPullPx;

        internal float SagScale;

        internal float Phase;
    }
}
