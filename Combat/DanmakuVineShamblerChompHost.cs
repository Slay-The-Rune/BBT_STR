using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 大啃的框：左边藤蔓把框推向嘴边。框还要往下让时，上边再压几根。推完都收回。
/// 朝嘴的一边被咬下一块，挥击再把框只往逆时针拧。藤和框绕同一个重心转，根贴着当前的边。
/// 这一击结束并要离场时，啃过的多边形留到框消失之后再还原成矩形。
/// </summary>
internal sealed class DanmakuVineShamblerChompHost : IDisposable
{
    private static int _latestHost;

    private readonly DanmakuArena _arena;

    private readonly int _hostId;

    private readonly Vector2 _savedOffset;

    private readonly List<PushVine> _vines = [];

    private Vector2[][]? _pushSpinBody;

    private Vector2[][]? _pushSpinShade;

    private Vector2 _spinPivot;

    private bool _pushSpinning;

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

    internal bool KeptForExit { get; private set; }

    internal DanmakuVineShamblerChompHost(DanmakuArena arena)
    {
        _arena = arena;
        _hostId = ++_latestHost;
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
        var start = _arena.LayoutOffset;
        var delta = ComputePush(enemy);
        EnsureVisuals();
        EnsureTopVines(delta.Y);
        SyncShape(_poly, chunk: null);
        ApplyGameplay(_poly);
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

    /// <summary>推到位之后把左边和上边的藤收回屏幕外。后面的啃和挥击不再留着这几根。</summary>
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
        DanmakuVineShamblerGraspingVinesBullet.SnapRootsToEdge(_arena.BulletField, _poly);
    }

    /// <summary>灵魂撞上框边时把描边闪一下，和咬中的那下同一套。</summary>
    internal void FlashBorder()
    {
        if (_disposed)
            return;

        _borderFlash = 1f;
        Tick(0f);
    }

    /// <summary>
    /// 挥击已经开播。框先停一停，再只朝逆时针拧：起手慢，冲过落点。
    /// 弹簧往回荡的那一段是顺时针，不跟着走，停在逆时针最远的角度。
    /// 咬点离重心越远转得越多，方向不变。
    /// </summary>
    internal async Task RotateFromBiteAsync(DanmakuVineShamblerChompGeometry.BitePlan plan)
    {
        await HoldAsync(DanmakuVineShamblerChompConstants.SwipeWindupSeconds);
        if (_disposed)
            return;

        var from = Copy(_poly);
        var pivot = DanmakuVineShamblerChompGeometry.AreaCentroid(from);
        var field = _arena.BulletField;
        var torque = Mathf.Abs((plan.BiteCentroid - pivot).Y);
        var magnitude = (float)GD.RandRange(
            DanmakuVineShamblerChompConstants.RotateMinDegrees,
            DanmakuVineShamblerChompConstants.RotateMaxDegrees);
        magnitude += Mathf.Clamp(torque / 90f, 0f, 1f) * DanmakuVineShamblerChompConstants.RotateTorqueDegrees;
        var rest = Mathf.DegToRad(magnitude);
        DanmakuVineShamblerGraspingVinesBullet.BeginBoxSpin(field);
        BeginPushSpin(pivot);
        var applied = 0f;
        try
        {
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
                var desired = rest * Spring01(elapsed);
                if (desired > applied)
                    applied = desired;

                var speed = Mathf.Abs(applied - previous) / Mathf.Max(dt, 0.001f);
                if (!shook && elapsed > 0.08f && speed + 0.02f < previousSpeed)
                {
                    shook = true;
                    NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
                }

                previousSpeed = speed;
                previous = applied;
                _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, pivot, applied);
                SyncShape(_poly, chunk: null);
                ApplyGameplay(_poly);
                DanmakuVineShamblerGraspingVinesBullet.ApplyBoxSpin(field, pivot, applied);
                ApplyPushSpin(applied);
                if (!_pushSpinning)
                    SyncVines(1f, retract: 0f);
            }

            _poly = DanmakuVineShamblerChompGeometry.RotateAround(from, pivot, applied);
            SyncShape(_poly, chunk: null);
            ApplyGameplay(_poly);
            DanmakuVineShamblerGraspingVinesBullet.ApplyBoxSpin(field, pivot, applied);
            ApplyPushSpin(applied);
        }
        finally
        {
            DanmakuVineShamblerGraspingVinesBullet.EndBoxSpin();
            EndPushSpin();
        }

        DanmakuVineShamblerGraspingVinesBullet.SnapRootsToEdge(field, _poly);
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

    /// <summary>
    /// 这一击结束就要离场。填充和描边保持最后一口的形状，等框完全看不见再拆掉，下一回合才是矩形。
    /// </summary>
    internal void KeepShapeForExit()
    {
        if (_disposed || KeptForExit)
            return;

        KeptForExit = true;
        SettleFrameColors();
        ReleasePolygonClamp();
        _arena.FrameHidden += FinishAfterExit;
    }

    internal void Pump(float delta) => Tick(delta);

    internal async Task RestoreAsync()
    {
        if (_disposed || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        SettleFrameColors();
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
        _arena.FrameHidden -= FinishAfterExit;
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

    private void ReleasePolygonClamp()
    {
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ClearPolygonPlayable();
        }
    }

    private void FinishAfterExit()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_hostId == _latestHost && GodotObject.IsInstanceValid(_arena.Node))
        {
            ClearGameplay();
            RestoreChrome();
        }

        FreeVisuals();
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
            AddPushVine(interior, taper, $"ChompVine{i}", shape.Width, shape.YFrac, shape.RootPullPx, shape.SagScale, shape.Phase, fromTop: false, sagSign: 1f);
        }
    }

    /// <summary>框要往下让时，从上边压下来。根在屏幕外，梢顶在框的上沿，推完和左边的藤一起收回。</summary>
    private void EnsureTopVines(float downPx)
    {
        if (_fill == null || downPx <= DanmakuVineShamblerChompConstants.TopPushMinPx)
            return;

        var taper = TaperCurve();
        for (var i = 0; i < TopVineShapes.Length; i++)
        {
            var shape = TopVineShapes[i];
            AddPushVine(
                _arena.Interior,
                taper,
                $"ChompTopVine{i}",
                shape.Width,
                shape.YFrac,
                shape.RootPullPx,
                shape.SagScale,
                shape.Phase,
                fromTop: true,
                sagSign: i % 2 == 0 ? -1f : 1f);
        }
    }

    private void AddPushVine(
        Control parent,
        Curve taper,
        string name,
        float width,
        float along,
        float rootPull,
        float sagScale,
        float phase,
        bool fromTop,
        float sagSign)
    {
        var shade = MakeVineLine($"{name}Shade", width + 6f, new Color(0.04f, 0.16f, 0.05f), 2, taper);
        var body = MakeVineLine(name, width, new Color(0.20f, 0.58f, 0.16f), 3, taper);
        parent.AddChildSafely(shade);
        parent.AddChildSafely(body);
        _vines.Add(new PushVine
        {
            Shade = shade,
            Body = body,
            YFrac = along,
            RootPullPx = rootPull,
            SagScale = sagScale,
            Phase = phase,
            FromTop = fromTop,
            SagSign = sagSign,
        });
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

    /// <summary>咬中会把描边闪白。离场前收回绿边和黑底，残影才不会跟着发白。</summary>
    private void SettleFrameColors()
    {
        _borderFlash = 0f;
        if (_border != null && GodotObject.IsInstanceValid(_border))
            _border.DefaultColor = DanmakuArena.FrameGreen;
        if (_fill != null && GodotObject.IsInstanceValid(_fill))
            _fill.Color = DanmakuArena.FrameInteriorFill;
    }

    /// <param name="tension">0 松、下垂；1 绷直，只留一点弧和抖动。</param>
    /// <param name="retract">0 还顶在框上；1 已经收回屏幕外。</param>
    private void SyncVines(float tension, float retract = 0f)
    {
        if (_pushSpinning || _vinesRetracted || _vines.Count == 0 || !GodotObject.IsInstanceValid(_arena.Interior))
            return;

        tension = Mathf.Clamp(tension, 0f, 1f);
        retract = Mathf.Clamp(retract, 0f, 1f);
        var slack = 1f - tension;
        var interior = _arena.Interior;
        var global = interior.GetGlobalTransformWithCanvas();
        var toLocal = global.AffineInverse();
        var bounds = DanmakuVineShamblerChompGeometry.BoundsOf(_poly);
        var alpha = retract < 0.72f ? 1f : Mathf.Lerp(1f, 0f, (retract - 0.72f) / 0.28f);
        var modulate = new Color(1f, 1f, 1f, alpha);
        foreach (var vine in _vines)
        {
            if (!GodotObject.IsInstanceValid(vine.Body) || !GodotObject.IsInstanceValid(vine.Shade))
                continue;

            Vector2 contact;
            Vector2 root;
            Vector2 liveTip;
            Vector2 control;
            if (vine.FromTop)
            {
                var x = bounds.Size.X < 24f
                    ? bounds.GetCenter().X
                    : Mathf.Lerp(bounds.Position.X + 8f, bounds.End.X - 8f, vine.YFrac);
                contact = TopPointAtX(_poly, x);
                var contactGlobal = global * contact;
                root = toLocal * new Vector2(contactGlobal.X, -36f - vine.RootPullPx);
                liveTip = contact.Lerp(root + new Vector2(14f * vine.SagScale * vine.SagSign, -20f), retract);
                var droop = Mathf.Lerp(16f, 56f * vine.SagScale, slack);
                control = (root + liveTip) * 0.5f + new Vector2(droop * vine.SagSign, -28f * slack);
            }
            else
            {
                var y = bounds.Size.Y < 24f
                    ? bounds.GetCenter().Y
                    : Mathf.Lerp(bounds.Position.Y + 8f, bounds.End.Y - 8f, vine.YFrac);
                contact = LeftPointAtY(_poly, y);
                var contactGlobal = global * contact;
                root = toLocal * new Vector2(-36f - vine.RootPullPx, contactGlobal.Y);
                liveTip = contact.Lerp(root + new Vector2(-20f, 14f * vine.SagScale), retract);
                var droop = Mathf.Lerp(16f, 56f * vine.SagScale, slack);
                control = (root + liveTip) * 0.5f + new Vector2(-28f * slack, droop);
            }

            var baseSway = Mathf.Sin(_time * 1.65f + vine.Phase);
            var delayed = Mathf.Sin(_time * 1.65f + vine.Phase - 0.75f);
            var wobble = Mathf.Sin(_time * 13.5f + vine.Phase) * 2.6f * tension;
            const int count = 8;
            var body = new Vector2[count];
            var shade = new Vector2[count];
            for (var s = 0; s < count; s++)
            {
                var t = s / (float)(count - 1);
                var env = Mathf.Sin(t * Mathf.Pi);
                var sway = Mathf.Lerp(baseSway, delayed, t) * Mathf.Lerp(5f, 18f, slack);
                var wave = Mathf.Sin(_time * 5.8f - t * 4.8f + vine.Phase) * (3.4f + 5.5f * slack);
                var point = Quad(root, control, liveTip, t);
                var along = sway * env;
                var lateral = (wave + wobble) * env;
                point += vine.FromTop ? new Vector2(lateral, along) : new Vector2(along, lateral);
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

    private void BeginPushSpin(Vector2 pivot)
    {
        _spinPivot = pivot;
        if (_vinesRetracted || _vines.Count == 0)
            return;

        SyncVines(1f, 0f);
        _pushSpinBody = new Vector2[_vines.Count][];
        _pushSpinShade = new Vector2[_vines.Count][];
        for (var i = 0; i < _vines.Count; i++)
        {
            var vine = _vines[i];
            if (!GodotObject.IsInstanceValid(vine.Body) || !GodotObject.IsInstanceValid(vine.Shade))
                continue;

            _pushSpinBody[i] = CopyPoints(vine.Body.Points);
            _pushSpinShade[i] = CopyPoints(vine.Shade.Points);
        }

        _pushSpinning = true;
    }

    private void ApplyPushSpin(float ccwRadians)
    {
        if (!_pushSpinning || _pushSpinBody == null || _pushSpinShade == null)
            return;

        for (var i = 0; i < _vines.Count; i++)
        {
            var vine = _vines[i];
            if (_pushSpinBody[i] == null || _pushSpinShade[i] == null)
                continue;
            if (!GodotObject.IsInstanceValid(vine.Body) || !GodotObject.IsInstanceValid(vine.Shade))
                continue;

            vine.Body.Points = SpinPoints(_pushSpinBody[i], ccwRadians);
            vine.Shade.Points = SpinPoints(_pushSpinShade[i], ccwRadians);
        }
    }

    private static Vector2[] CopyPoints(Vector2[]? points)
    {
        if (points == null || points.Length == 0)
            return [];

        return (Vector2[])points.Clone();
    }

    private Vector2[] SpinPoints(Vector2[] source, float ccwRadians)
    {
        var spun = new Vector2[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            var point = _spinPivot + (source[i] - _spinPivot).Rotated(-ccwRadians);
            spun[i] = new Vector2(Mathf.Round(point.X), Mathf.Round(point.Y));
        }

        return spun;
    }

    private void EndPushSpin()
    {
        _pushSpinning = false;
        _pushSpinBody = null;
        _pushSpinShade = null;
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

    private static Vector2 TopPointAtX(IReadOnlyList<Vector2> polygon, float x)
    {
        var best = float.MaxValue;
        var found = false;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var span = b.X - a.X;
            if (Mathf.Abs(span) < 0.001f)
                continue;
            var t = (x - a.X) / span;
            if (t < 0f || t > 1f)
                continue;

            var y = Mathf.Lerp(a.Y, b.Y, t);
            if (y >= best)
                continue;

            best = y;
            found = true;
        }

        if (found)
            return new Vector2(x, best);

        var nearest = polygon.Count > 0 ? polygon[0] : new Vector2(x, 0f);
        var nearestScore = float.MaxValue;
        for (var i = 0; i < polygon.Count; i++)
        {
            var score = Mathf.Abs(polygon[i].X - x) * 8f + polygon[i].Y;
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

    private static readonly VineShape[] TopVineShapes =
    [
        new(0.28f, 36f, 1.05f, 13f, 0.8f),
        new(0.52f, 18f, 1.20f, 9f, 2.2f),
        new(0.74f, 52f, 0.90f, 15f, 3.7f),
    ];

    private sealed class PushVine
    {
        internal Line2D Shade = null!;

        internal Line2D Body = null!;

        internal float YFrac;

        internal float RootPullPx;

        internal float SagScale;

        internal float Phase;

        internal bool FromTop;

        internal float SagSign = 1f;
    }
}
