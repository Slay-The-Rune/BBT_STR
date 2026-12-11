using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

internal sealed class DanmakuTunnelerGround : IDisposable
{
    private const float TrailSeconds = 1f;
    private const float TrailFadeSeconds = 0.35f;
    private static readonly Vector2 TrailSize = new(70f, 36f);

    // Far edge was 52% of the near edge. Raising that convergence by 50% leaves the far edge at 28%.
    private const float FarEdgeRatio = 0.28f;

    private readonly DanmakuArena _arena;
    private readonly Rect2 _bounds;
    private readonly Node2D _floor;
    private readonly Node2D _mound;
    private readonly Sprite2D _eyes;
    private readonly Control? _border;
    private readonly ColorRect? _interiorFill;
    private readonly bool _borderVisible;
    private readonly Color _fillColor;
    private readonly List<TrailMark> _trail = [];
    private readonly Vector2[] _quad = new Vector2[4];

    private float _perspective;
    private Rect2? _danger;
    private float _warningStrength;
    private bool _striking;
    private static Texture2D? _warnRed;
    private static Texture2D? _warnYellow;

    internal DanmakuTunnelerGround(DanmakuArena arena, Rect2 bounds)
    {
        _arena = arena;
        _bounds = bounds;
        _border = arena.Node.GetNodeOrNull<Control>("Border");
        _borderVisible = _border?.Visible ?? false;
        _interiorFill = arena.Interior as ColorRect;
        _fillColor = _interiorFill?.Color ?? Colors.Transparent;

        _floor = new Node2D { Name = "TunnelerGround", ZIndex = -1 };
        _floor.Draw += DrawGround;
        arena.Interior.AddChild(_floor);

        _mound = new Node2D { Name = "TunnelerMound", ZAsRelative = false, Visible = false };
        _mound.AddChild(new Sprite2D { Texture = DanmakuTunnelerVisuals.DirtBack, Position = new Vector2(0, -5), Scale = new Vector2(0.32f, 0.32f) });
        _eyes = new Sprite2D { Texture = DanmakuTunnelerVisuals.Eyes, Position = new Vector2(0, -8), Scale = new Vector2(0.41f, 0.41f), Visible = false };
        _mound.AddChild(_eyes);
        _mound.AddChild(new Sprite2D { Texture = DanmakuTunnelerVisuals.DirtTop, Position = new Vector2(0, 4), Scale = new Vector2(0.32f, 0.32f) });
        arena.Interior.AddChild(_mound);

        arena.SetDefaultChromeVisible(false);
    }

    internal void SetPerspective(float amount)
    {
        _perspective = amount;
        Update();
    }

    internal Vector2 Project(Vector2 logical)
    {
        // Leave screen-space room for the heart's visible outline where perspective is strongest.
        var inset = new Vector2(13f, 15f) * _perspective;
        var unit = (logical - _bounds.Position) / _bounds.Size;
        return ProjectPlane(_bounds.Position + inset + unit * (_bounds.Size - inset * 2f));
    }

    // A homography with two horizontal edges. The two sloping edges meet above the frame.
    private Vector2 ProjectPlane(Vector2 logical)
    {
        var unit = (logical - _bounds.Position) / _bounds.Size;
        var width = PlaneWidth(unit.Y);
        return _bounds.Position + new Vector2(0.5f + (unit.X - 0.5f) * width, unit.Y * width) * _bounds.Size;
    }

    // Horizontal scale of the ground at this depth. Near edge is 1; far edge is FarEdgeRatio.
    private float PlaneWidth(float unitY)
    {
        var far = Mathf.Lerp(1f, FarEdgeRatio, _perspective);
        return far / (1f - (1f - far) * unitY);
    }

    internal float ScaleAt(Vector2 logical) => PlaneWidth(Depth(logical));

    internal int DrawDepth(Vector2 logical) => 10 + Mathf.RoundToInt(Depth(logical) * 500f);

    private float Depth(Vector2 logical) => Mathf.Clamp((logical.Y - _bounds.Position.Y) / _bounds.Size.Y, 0f, 1f);

    internal void SetMound(Vector2 logical, float shake = 0f, bool showEyes = false)
    {
        _mound.Position = Project(logical) + new Vector2(shake, 0f);
        _mound.Scale = Vector2.One * ScaleAt(logical);
        _mound.ZIndex = DrawDepth(logical);
        _eyes.Visible = showEyes;
        _mound.Show();
    }

    internal void HideMound() => _mound.Hide();

    internal bool HasTrail => _trail.Count > 0;

    internal void LeaveTrail(MonsterModel enemy, Vector2 logical, int damage)
    {
        var bullet = new DanmakuBullet
        {
            TypeId = "tunneler_trail",
            Position = logical - TrailSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = TrailSize,
            HitboxSize = TrailSize,
            TexturePath = string.Empty,
            Indestructible = true,
            Damage = damage,
            GrazePoints = 0f,
        };
        _trail.Add(new TrailMark
        {
            Logical = logical,
            BornMsec = Time.GetTicksMsec(),
            Hit = _arena.BulletField.Spawn(bullet, enemy, "tunneler.below.trail"),
        });
    }

    internal void SetDanger(Rect2? danger, float strength = 0f, bool striking = false)
    {
        _danger = danger;
        _warningStrength = strength;
        _striking = striking;
    }

    internal void Update()
    {
        var now = Time.GetTicksMsec();
        for (var i = _trail.Count - 1; i >= 0; i--)
        {
            _trail[i].Age = (now - _trail[i].BornMsec) / 1000f;
            if (_trail[i].Age < TrailSeconds)
                continue;

            RemoveTrailHit(_trail[i]);
            _trail.RemoveAt(i);
        }

        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            var center = soul.GetHitbox().GetCenter();
            soul.SetGroundProjection(Project(center), ScaleAt(center), DrawDepth(center) + 1);
        }

        _floor.QueueRedraw();
    }

    private void DrawGround()
    {
        var topLeft = ProjectPlane(_bounds.Position);
        var topRight = ProjectPlane(new Vector2(_bounds.End.X, _bounds.Position.Y));
        var bottom = ProjectPlane(_bounds.End);
        var bottomLeft = ProjectPlane(new Vector2(_bounds.Position.X, _bounds.End.Y));
        Vector2[] corners = [topLeft, topRight, bottom, bottomLeft];
        var tint = Colors.Black.Lerp(new Color(0.047f, 0.036f, 0.019f, 0.66f), _perspective);
        _floor.DrawColoredPolygon(corners, tint);

        var grid = new Color(0.72f, 0.48f, 0.29f, 0.12f * _perspective);
        for (var i = 1; i < 8; i++)
        {
            var offset = _bounds.Size * (i / 8f);
            _floor.DrawLine(ProjectPlane(_bounds.Position + new Vector2(offset.X, 0f)), ProjectPlane(new Vector2(_bounds.Position.X + offset.X, _bounds.End.Y)), grid, 1f, true);
            _floor.DrawLine(ProjectPlane(_bounds.Position + new Vector2(0f, offset.Y)), ProjectPlane(new Vector2(_bounds.End.X, _bounds.Position.Y + offset.Y)), grid, 1f, true);
        }

        _trail.Sort(static (a, b) => a.Logical.Y.CompareTo(b.Logical.Y));
        foreach (var mark in _trail)
        {
            var fade = Mathf.Clamp((TrailSeconds - mark.Age) / TrailFadeSeconds, 0f, 1f);
            var size = TrailSize * ScaleAt(mark.Logical);
            _floor.DrawTextureRect(
                DanmakuTunnelerVisuals.DirtBack,
                new Rect2(Project(mark.Logical) - size * 0.5f, size),
                false,
                new Color(1f, 1f, 1f, 0.92f * fade));
        }

        _floor.DrawPolyline([topLeft, topRight, bottom, bottomLeft, topLeft], DanmakuArena.FrameGreen, DanmakuArena.FrameBorderWidth, true);

        if (_danger is not { } danger)
            return;

        _quad[0] = Project(danger.Position);
        _quad[1] = Project(new Vector2(danger.End.X, danger.Position.Y));
        _quad[2] = Project(danger.End);
        _quad[3] = Project(new Vector2(danger.Position.X, danger.End.Y));
        var useRed = (Time.GetTicksMsec() / 100UL) % 2UL == 0;
        var fill = _striking
            ? new Color(1f, 0.30f, 0.16f, 0.45f)
            : WithAlpha(useRed ? DanmakuExclamationWarningAssets.Frame0Color : DanmakuExclamationWarningAssets.Frame1Color, useRed ? 0.34f : 0.28f);
        var edge = _striking
            ? new Color(1f, 0.79f, 0.53f)
            : useRed ? DanmakuExclamationWarningAssets.Frame0Color : DanmakuExclamationWarningAssets.Frame1Color;
        foreach (var polygon in Geometry2D.IntersectPolygons(_quad, corners))
        {
            _floor.DrawColoredPolygon(polygon, fill);
            _floor.DrawPolyline([.. polygon, polygon[0]], edge, DanmakuExclamationWarning.RedFrameBorderWidth, true);
        }

        if (_striking)
            return;

        var icon = WarnIcon(useRed);
        if (icon == null)
            return;

        var native = icon.GetSize();
        var longest = Mathf.Max(native.X, native.Y);
        if (longest <= 1f)
            return;

        var drawn = native * (28f * ScaleAt(danger.GetCenter()) / longest);
        _floor.DrawTextureRect(icon, new Rect2(Project(danger.GetCenter()) - drawn * 0.5f, drawn), false);
    }

    private static Texture2D? WarnIcon(bool red)
    {
        if (red)
            return _warnRed ??= LoadWarn(DanmakuExclamationWarningAssets.Frame0);
        return _warnYellow ??= LoadWarn(DanmakuExclamationWarningAssets.Frame1);
    }

    private static Texture2D? LoadWarn(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    private static Color WithAlpha(Color color, float alpha) => new(color.R, color.G, color.B, alpha);

    private void RemoveTrailHit(TrailMark mark)
    {
        if (mark.Hit == null)
            return;

        _arena.BulletField.RemoveBulletsWhere(bullet => ReferenceEquals(bullet, mark.Hit));
    }

    private sealed class TrailMark
    {
        internal required Vector2 Logical { get; init; }
        internal required ulong BornMsec { get; init; }
        internal float Age { get; set; }
        internal DanmakuBullet? Hit { get; init; }
    }

    public void Dispose()
    {
        foreach (var mark in _trail)
            RemoveTrailHit(mark);
        _trail.Clear();

        foreach (var soul in _arena.Souls)
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ClearGroundProjection();

        if (GodotObject.IsInstanceValid(_border))
            _border!.Visible = _borderVisible;
        if (GodotObject.IsInstanceValid(_interiorFill))
            _interiorFill!.Color = _fillColor;
        if (GodotObject.IsInstanceValid(_mound))
        {
            _mound.Hide();
            _mound.QueueFree();
        }
        if (GodotObject.IsInstanceValid(_floor))
        {
            _floor.Hide();
            _floor.QueueFree();
        }
    }
}
