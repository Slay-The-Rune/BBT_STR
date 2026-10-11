using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 大啃的框：左边藤蔓把框推到嘴边，锯齿预警，啃掉一块，挥击再把框拧到下一条边上。
/// </summary>
internal sealed class DanmakuVineShamblerChompHost : IDisposable
{
    private readonly DanmakuArena _arena;

    private readonly Vector2 _savedOffset;

    private readonly List<Line2D> _vines = [];

    private Vector2[] _poly;

    /// <summary>下一口用的轴对齐安全范围。锯齿不参与，转框时整块跟着转。</summary>
    private Rect2 _safe;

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
        _safe = new Rect2(Vector2.Zero, _arena.Interior.Size);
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
            SyncVines(Mathf.Lerp(0.12f, 1f, t));
        }

        _arena.ApplyLayoutOffset(start + delta);
        SyncVines(1f);
    }

    internal bool TryPlanBite(int biteIndex, out DanmakuVineShamblerChompGeometry.BitePlan plan) =>
        DanmakuVineShamblerChompGeometry.TryPlanBite(_safe, Core, biteIndex, out plan);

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
        _safe = plan.Safe;
        _borderFlash = 1f;
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);
        Tick(0f);
    }

    /// <summary>
    /// 挥击已经开播。先让框停在起手里，再慢—快—慢地拧到新角度：最快的那一下对着挥击命中，停住时挥击收势。
    /// </summary>
    internal async Task RotateCcwAsync()
    {
        await HoldAsync(DanmakuVineShamblerChompConstants.SwipeWindupSeconds);
        if (_disposed)
            return;

        var from = Copy(_poly);
        var fromSafe = _safe;
        var center = Core;
        var degrees = DanmakuVineShamblerChompConstants.RotateDegrees
            + (float)GD.RandRange(-DanmakuVineShamblerChompConstants.RotateJitterDegrees, DanmakuVineShamblerChompConstants.RotateJitterDegrees);
        var radians = Mathf.DegToRad(degrees);
        var elapsed = 0f;
        var duration = DanmakuVineShamblerChompConstants.SwipeRotateSeconds;
        var shook = false;
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            var linear = Mathf.Clamp(elapsed / duration, 0f, 1f);
            if (!shook && linear >= 0.5f)
            {
                shook = true;
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
            }

            var t = EaseInOutCubic(linear);
            _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, center, radians * t);
            SyncShape(_poly, chunk: null);
            ApplyGameplay(_poly);
            SyncVines(1f);
        }

        _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, center, radians);
        _safe = DanmakuVineShamblerChompGeometry.BoundsOf(
            DanmakuVineShamblerChompGeometry.RotateAround(RectCorners(fromSafe), center, radians));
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

        for (var i = 0; i < DanmakuVineShamblerChompConstants.VineCount; i++)
        {
            var vine = new Line2D
            {
                Name = $"ChompVine{i}",
                Width = i % 2 == 0 ? 10f : 6f,
                DefaultColor = new Color(0.16f, 0.52f, 0.2f, 1f),
                JointMode = Line2D.LineJointMode.Round,
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = false,
                ZIndex = 0,
            };
            _arena.Node.AddChildSafely(vine);
            _arena.Node.MoveChild(vine, 0);
            _vines.Add(vine);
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

    private void SyncVines(float grow)
    {
        if (_vines.Count == 0 || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        var interior = _arena.Interior;
        var toLocal = _arena.Node.GetGlobalTransformWithCanvas().AffineInverse();
        var growT = Mathf.Clamp(grow, 0f, 1f);
        for (var i = 0; i < _vines.Count; i++)
        {
            var vine = _vines[i];
            if (!GodotObject.IsInstanceValid(vine))
                continue;

            var yFrac = 0.16f + i * (0.68f / Math.Max(1, _vines.Count - 1));
            var rootGlobal = new Vector2(16f, _arena.Node.GetGlobalTransformWithCanvas().Origin.Y + _arena.Node.Size.Y * yFrac);
            var root = toLocal * rootGlobal;
            var tipLocal = interior.Position + LeftPointAtY(_poly, interior.Size.Y * yFrac);

            // 柔和自然的藤蔓摆动：主频缓慢摆动，带有垂直垂坠与次级波动
            var swayPrimary = Mathf.Sin(_time * 2.2f + i * 1.1f) * 14f;
            var swaySecondary = Mathf.Cos(_time * 3.4f + i * 1.7f) * 6f;
            var sag = 12f + Mathf.Sin(_time * 1.8f + i * 0.8f) * 5f;
            var mid = (root + tipLocal) * 0.5f + new Vector2(-16f + swaySecondary, sag + swayPrimary);

            var count = 12;
            var visible = Mathf.Max(2, Mathf.RoundToInt(count * Mathf.Lerp(0.2f, 1f, growT)));
            var points = new Vector2[visible];
            for (var s = 0; s < visible; s++)
            {
                var t = s / (float)(count - 1);
                points[s] = Quad(root, mid, tipLocal, t);
            }

            vine.Points = points;
            vine.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(growT, 0f, 1f));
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

        return found ? new Vector2(best, y) : new Vector2(0f, y);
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
            Free(vine);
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

    private static Vector2[] RectCorners(Rect2 rect) =>
    [
        rect.Position,
        new Vector2(rect.End.X, rect.Position.Y),
        rect.End,
        new Vector2(rect.Position.X, rect.End.Y),
    ];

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

    /// <summary>两头慢、中间最快，用来把挥击的命中帧放在转动的中段。</summary>
    private static float EaseInOutCubic(float t) =>
        t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
}
