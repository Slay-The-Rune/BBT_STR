using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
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

    /// <summary>上一次挥击之前的安全范围，用来算站住的人会被夹到哪。</summary>
    private Rect2 _previousSafe;

    private float _turnRadians;

    private MonsterModel? _enemy;

    private float _vineSlack;

    private float _vineSlackTarget;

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
        _previousSafe = _safe;
    }

    internal Vector2[] Polygon => _poly;

    internal Vector2 Core => _arena.Interior.Size * 0.5f;

    internal async Task PushTowardMouthAsync(MonsterModel enemy)
    {
        if (_disposed)
            return;

        _enemy = enemy;
        _vineSlackTarget = 0f;
        HideChrome();
        EnsureVisuals();
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);
        await SlideToMouthAsync(DanmakuVineShamblerChompConstants.PushSeconds, growFrom: 0.12f);
        _vineSlackTarget = 1f;
        AlignToMouthNow();
        SyncVines(1f);
    }

    internal bool TryPlanBite(int biteIndex, out DanmakuVineShamblerChompGeometry.BitePlan plan) =>
        DanmakuVineShamblerChompGeometry.TryPlanBite(_safe, _previousSafe, _turnRadians, Core, biteIndex, out plan);

    /// <summary>啃完或转完，把当前朝嘴的边滑到蹒跚者嘴上。</summary>
    internal Task PullToMouthAsync() => SlideToMouthAsync(DanmakuVineShamblerChompConstants.AlignSeconds, growFrom: 1f);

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
        var degrees = (float)GD.RandRange(
            DanmakuVineShamblerChompConstants.RotateDegreesMin,
            DanmakuVineShamblerChompConstants.RotateDegreesMax);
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
            AlignToMouthNow();
            SyncVines(1f);
        }

        _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, center, radians);
        _previousSafe = fromSafe;
        _turnRadians = radians;
        _safe = DanmakuVineShamblerChompGeometry.BoundsOf(
            DanmakuVineShamblerChompGeometry.RotateAround(RectCorners(fromSafe), center, radians));
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);
        AlignToMouthNow();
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

    private async Task SlideToMouthAsync(float seconds, float growFrom)
    {
        if (_disposed)
            return;

        var start = _arena.LayoutOffset;
        var elapsed = 0f;
        var duration = Mathf.Max(0.01f, seconds);
        while (elapsed < duration)
        {
            var dt = await StepAsync();
            if (_disposed)
                return;

            elapsed += dt;
            Tick(dt);
            var t = EaseOutCubic(Mathf.Clamp(elapsed / duration, 0f, 1f));
            AlignToMouthNow();
            var live = _arena.LayoutOffset;
            _arena.ApplyLayoutOffset(start.Lerp(live, t));
            SyncVines(Mathf.Lerp(growFrom, 1f, t));
        }

        AlignToMouthNow();
        SyncVines(1f);
    }

    private void AlignToMouthNow()
    {
        if (_enemy == null || _disposed || !GodotObject.IsInstanceValid(_arena.Node))
            return;
        if (!TryGetMouthGlobal(_enemy, out var mouth, out var gap))
            return;

        var edge = MouthEdgeInterior();
        MoveSoInteriorHits(edge, new Vector2(mouth.X - gap, mouth.Y));
        ClampPlayableVertically(edge);
    }

    private void ClampPlayableVertically(Vector2 edge)
    {
        var node = _arena.Node;
        var minY = float.PositiveInfinity;
        var maxY = float.NegativeInfinity;
        foreach (var point in _poly)
        {
            minY = Mathf.Min(minY, point.Y);
            maxY = Mathf.Max(maxY, point.Y);
        }

        if (float.IsPositiveInfinity(minY))
            return;

        var top = InteriorGlobal(new Vector2(edge.X, minY));
        var bottom = InteriorGlobal(new Vector2(edge.X, maxY));
        var viewport = node.GetViewportRect().Size;
        if (viewport == Vector2.Zero)
            return;

        const float margin = 16f;
        var minTop = margin;
        var maxBottom = viewport.Y - DanmakuArena.HandReservedBottomPx - margin;
        if (bottom.Y - top.Y > maxBottom - minTop)
            return;

        var fix = 0f;
        if (top.Y < minTop)
            fix = minTop - top.Y;
        if (bottom.Y + fix > maxBottom)
            fix -= bottom.Y + fix - maxBottom;
        if (Mathf.Abs(fix) < 0.5f)
            return;

        MoveByGlobal(new Vector2(0f, fix));
    }

    private void MoveSoInteriorHits(Vector2 interiorPoint, Vector2 desiredGlobal) =>
        MoveByGlobal(desiredGlobal - InteriorGlobal(interiorPoint));

    private Vector2 InteriorGlobal(Vector2 interiorPoint)
    {
        var node = _arena.Node;
        return node.GetGlobalTransformWithCanvas() * (_arena.Interior.Position + interiorPoint);
    }

    private void MoveByGlobal(Vector2 globalDelta)
    {
        var node = _arena.Node;
        if (!GodotObject.IsInstanceValid(node) || globalDelta.LengthSquared() < 0.25f)
            return;

        Vector2 localDelta;
        if (node.GetParent() is CanvasItem parent && GodotObject.IsInstanceValid(parent))
        {
            var inverse = parent.GetGlobalTransformWithCanvas().AffineInverse();
            var origin = parent.GetGlobalTransformWithCanvas() * Vector2.Zero;
            localDelta = inverse * (origin + globalDelta);
        }
        else
        {
            localDelta = globalDelta;
        }

        _arena.ApplyLayoutOffset(_arena.LayoutOffset + localDelta);
    }

    private Vector2 MouthEdgeInterior()
    {
        var bestX = float.NegativeInfinity;
        var ySum = 0f;
        var count = 0;
        foreach (var point in _poly)
        {
            if (point.X > bestX + 1.5f)
            {
                bestX = point.X;
                ySum = point.Y;
                count = 1;
            }
            else if (count > 0 && point.X >= bestX - 1.5f)
            {
                bestX = Mathf.Max(bestX, point.X);
                ySum += point.Y;
                count++;
            }
        }

        return count > 0 ? new Vector2(bestX, ySum / count) : new Vector2(Core.X, Core.Y);
    }

    /// <summary>朝左的头：嘴在形象包围的左缘，而不是身体中心。</summary>
    private static bool TryGetMouthGlobal(MonsterModel enemy, out Vector2 mouth, out float gap)
    {
        mouth = default;
        gap = DanmakuVineShamblerChompConstants.MouthGapPx;
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            return false;

        var visuals = creatureNode.Visuals;
        var bounds = visuals != null && GodotObject.IsInstanceValid(visuals) ? visuals.Bounds : null;
        if (bounds != null && GodotObject.IsInstanceValid(bounds) && bounds is CanvasItem canvas)
        {
            var local = new Vector2(8f, bounds.Size.Y * 0.34f);
            mouth = canvas.GetGlobalTransformWithCanvas() * local;
            var spawn = creatureNode.VfxSpawnPosition;
            if (mouth.DistanceSquaredTo(spawn) > 480f * 480f)
                mouth = spawn + new Vector2(-DanmakuVineShamblerChompConstants.MouthFallbackLeftPx, -36f);
            return true;
        }

        mouth = creatureNode.VfxSpawnPosition + new Vector2(-DanmakuVineShamblerChompConstants.MouthFallbackLeftPx, -36f);
        return true;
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
        var slackStep = DanmakuVineShamblerChompConstants.VineSlackSeconds <= 0f
            ? 1f
            : delta / DanmakuVineShamblerChompConstants.VineSlackSeconds;
        _vineSlack = Mathf.MoveToward(_vineSlack, _vineSlackTarget, slackStep);
        if (_border != null && _borderFlash > 0f)
        {
            _borderFlash = Mathf.Max(0f, _borderFlash - delta * 9f);
            _border.DefaultColor = DanmakuArena.FrameGreen.Lerp(Colors.White, _borderFlash);
        }

        AlignToMouthNow();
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
            var slack = _vineSlack;
            var reach = Mathf.Lerp(1f, 0.62f + 0.1f * Mathf.Sin(_time * 1.4f + i), slack);
            var tip = root.Lerp(tipLocal, reach);
            var sag = 16f + slack * (42f + 18f * Mathf.Sin(_time * 1.6f + i * 0.7f));
            var whip = Mathf.Sin(_time * 2.8f + i * 1.3f) * (12f + 26f * slack);
            var curl = Mathf.Sin(_time * 4.2f + i * 2.1f) * (6f + 16f * slack);
            var midA = root.Lerp(tip, 0.34f) + new Vector2(-12f - slack * 20f, sag * 0.45f + whip);
            var midB = root.Lerp(tip, 0.68f) + new Vector2(curl, sag + whip * 0.35f);
            var count = 14;
            var visible = Mathf.Max(2, Mathf.RoundToInt(count * Mathf.Lerp(0.2f, 1f, growT)));
            var points = new Vector2[visible];
            for (var s = 0; s < visible; s++)
            {
                var t = s / (float)(count - 1);
                points[s] = Cubic(root, midA, midB, tip, t);
            }

            vine.Points = points;
            vine.Width = (i % 2 == 0 ? 10f : 6f) * Mathf.Lerp(1f, 0.72f, slack);
            vine.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(growT, 0f, 1f) * Mathf.Lerp(1f, 0.78f, slack));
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

    private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        var ab = a.Lerp(b, t);
        var bc = b.Lerp(c, t);
        var cd = c.Lerp(d, t);
        return ab.Lerp(bc, t).Lerp(bc.Lerp(cd, t), t);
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
