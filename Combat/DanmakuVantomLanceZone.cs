using Godot;

namespace BBT_STR.Combat;

/// <summary>一框一波的放射预警和墨水触手，可保留安全圈或追踪半魂。</summary>
internal sealed class DanmakuVantomLanceZone
{
    internal enum Motion { Fixed, Drifting, Tracking }

    internal const string TypeId = "vantom_lance_zone";
    internal const float WarningSeconds = 0.5f;
    private const float ExtendSeconds = 0.14f;
    private const float HoldSeconds = 0.3f;
    private const float RetractSeconds = 0.2f;
    internal const float ContactSeconds = WarningSeconds + ExtendSeconds;
    private const float RetractStart = ContactSeconds + HoldSeconds;
    internal const float TotalSeconds = RetractStart + RetractSeconds;

    private const int RayCount = 14;
    private const int Segments = 16;
    private const float RimGap = 2f;
    private const float MoveSpeedPxPerSec = 52f;
    private static readonly float Radius = DanmakuVantomInkArena.CircleRadiusPx * Mathf.Sqrt(0.75f);
    private static readonly Color SafeRim = new(0.40f, 1f, 0.72f, 0.97f);
    private static readonly Color Ink = new("0c0712");
    private static readonly Color InkEdge = new("644164");
    private static readonly Color InkShine = new("321c36");
    private static Shader? _zoneShader;

    private const string ZoneShaderCode = """
        shader_type canvas_item;
        uniform vec2 box_size;
        uniform vec2 circle_center;
        uniform float circle_radius;
        uniform bool has_safe_circle;
        uniform vec4 rim_color;
        uniform float warning;
        uniform float ink;
        uniform float opacity;

        void fragment() {
            float d = length(UV * box_size - circle_center) - circle_radius;
            float outside = smoothstep(0.0, 1.5, d);
            float rim = 1.0 - smoothstep(1.0, 3.0, abs(d));
            vec4 tint = mix(vec4(0.67, 0.09, 0.19, warning), vec4(0.26, 0.12, 0.29, ink), step(0.001, ink));
            if (has_safe_circle) {
                tint.a *= outside;
                tint = mix(tint, rim_color, rim);
            }
            COLOR = tint;
            COLOR.a *= opacity;
        }
        """;

    private readonly Rect2 _bounds;
    private readonly Vector2 _startCenter;
    private readonly Vector2 _velocity;
    private readonly DanmakuSoul? _target;
    private readonly Ray[] _rays = new Ray[RayCount];
    private readonly Vector2 _warningRoot;
    private readonly Vector2[] _silhouette = new Vector2[Segments * 2 + 1];
    private readonly Vector2[] _shine = new Vector2[Segments];
    private Control? _artwork;
    private ShaderMaterial? _material;
    private Texture2D? _warningRed;
    private Texture2D? _warningYellow;
    private Vector2 _targetPoint;

    internal float Elapsed { get; private set; }
    internal bool HasSafeCircle { get; }
    private Vector2 Center => HasSafeCircle
        ? _startCenter + _velocity * Mathf.Min(Elapsed, TotalSeconds) : _targetPoint;
    private float TipClearance => HasSafeCircle ? Radius + RimGap : 0f;

    internal DanmakuVantomLanceZone(Rect2 bounds, float centerAngle, Random random, Motion motion, DanmakuSoul? target)
    {
        _bounds = bounds;
        HasSafeCircle = motion != Motion.Tracking;
        _target = target;
        // 中心最多偏移 74px，正常移速在下一次 0.5s 预警内能走过两次选区的最大中心距。
        var roam = Mathf.Min(74f, Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.5f - Radius - 16f);
        var offsetRadius = Mathf.Max(0f, roam) * Mathf.Lerp(0.85f, 1f, random.NextSingle());
        _startCenter = bounds.GetCenter() + Vector2.FromAngle(centerAngle) * (HasSafeCircle ? offsetRadius : 0f);
        _targetPoint = _startCenter;
        if (motion == Motion.Drifting)
        {
            // 朝框中央斜移，整波保持同一速度。最多走初始偏移半径的距离，给圆周留出框内余量。
            var heading = centerAngle + Mathf.Pi + Mathf.Lerp(-Mathf.Pi / 4f, Mathf.Pi / 4f, random.NextSingle());
            _velocity = Vector2.FromAngle(heading) * Mathf.Min(MoveSpeedPxPerSec, offsetRadius / TotalSeconds);
        }

        var offset = random.NextSingle() * Mathf.Tau;
        var localCenter = _startCenter - bounds.Position;
        for (var i = 0; i < _rays.Length; i++)
        {
            var angle = offset + (i + Mathf.Lerp(-0.15f, 0.15f, random.NextSingle())) * Mathf.Tau / RayCount;
            var direction = Vector2.FromAngle(angle);
            _rays[i] = new Ray(localCenter + direction * DistanceToEdge(direction), random.NextSingle() * Mathf.Tau);
        }

        _warningRoot = _rays.MaxBy(ray => ray.Root.DistanceSquaredTo(localCenter)).Root;
    }

    internal DanmakuBullet CreateBullet(int damage) => new()
    {
        TypeId = TypeId,
        Position = _bounds.Position,
        Velocity = Vector2.Zero,
        VisualSize = _bounds.Size,
        HitboxSize = _bounds.Size,
        TexturePath = string.Empty,
        Damage = damage,
        GrazePoints = DanmakuVantomLanceBullet.GrazePoints,
        Indestructible = true,
        VantomLanceZone = this,
    };

    internal bool CanHit => Elapsed >= ContactSeconds && Elapsed < RetractStart;

    internal bool TouchesDanger(Rect2 rect)
    {
        if (!CanHit || !_bounds.Intersects(rect))
            return false;
        if (!HasSafeCircle)
            return true;

        var overlap = _bounds.Intersection(rect);
        var center = Center;
        var start = (overlap.Position - center).Abs();
        var end = (overlap.End - center).Abs();
        var farthestCorner = new Vector2(Mathf.Max(start.X, end.X), Mathf.Max(start.Y, end.Y));
        return farthestCorner.LengthSquared() > Radius * Radius;
    }

    internal Control CreateVisual()
    {
        _zoneShader ??= new Shader { Code = ZoneShaderCode };
        _material = new ShaderMaterial { Shader = _zoneShader };
        _material.SetShaderParameter("box_size", _bounds.Size);
        _material.SetShaderParameter("circle_radius", Radius);
        _material.SetShaderParameter("has_safe_circle", HasSafeCircle);

        var node = new Control
        {
            Name = "VantomLanceZone",
            Position = _bounds.Position,
            Size = _bounds.Size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
        };
        node.AddChild(new ColorRect
        {
            Size = _bounds.Size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _material,
        });
        if (ResourceLoader.Exists(DanmakuExclamationWarningAssets.Frame0))
            _warningRed = GD.Load<Texture2D>(DanmakuExclamationWarningAssets.Frame0);
        if (ResourceLoader.Exists(DanmakuExclamationWarningAssets.Frame1))
            _warningYellow = GD.Load<Texture2D>(DanmakuExclamationWarningAssets.Frame1);

        var artwork = new Control { Size = _bounds.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        artwork.Draw += () => Draw(artwork);
        node.AddChild(artwork);
        _artwork = artwork;
        SetElapsed(Elapsed);
        return node;
    }

    internal void SetElapsed(float elapsed)
    {
        Elapsed = elapsed;
        if (_target is { ParticipatesInDanmaku: true } target && GodotObject.IsInstanceValid(target.Node) && target.Node.IsInsideTree())
            _targetPoint = target.GetHitbox().GetCenter().Clamp(_bounds.Position, _bounds.End);

        if (_artwork == null || !GodotObject.IsInstanceValid(_artwork))
            return;

        var extend = Mathf.Clamp((Elapsed - WarningSeconds) / ExtendSeconds, 0f, 1f);
        var fade = 1f - Mathf.Clamp((Elapsed - RetractStart) / RetractSeconds, 0f, 1f);
        var isWarning = Elapsed < WarningSeconds;
        _material!.SetShaderParameter("circle_center", Center - _bounds.Position);
        _material.SetShaderParameter("rim_color", isWarning ? WarningColor : SafeRim);
        _material.SetShaderParameter("warning", isWarning ? (Flash ? 0.29f : 0.18f) : 0f);
        _material.SetShaderParameter("ink", 0.82f * extend);
        _material.SetShaderParameter("opacity", fade);
        _artwork.Modulate = Colors.White with { A = fade };
        _artwork.QueueRedraw();
    }

    private bool Flash => (int)(Elapsed / DanmakuExclamationWarning.BlinkIntervalSeconds) % 2 == 0;
    private Color WarningColor => Flash ? DanmakuExclamationWarningAssets.Frame0Color : DanmakuExclamationWarningAssets.Frame1Color;

    private void Draw(Control canvas)
    {
        var center = Center - _bounds.Position;
        if (Elapsed < WarningSeconds)
        {
            var color = Flash ? new Color("ff6177") : new Color("be334a");
            foreach (var ray in _rays)
            {
                var direction = (ray.Root - center).Normalized();
                canvas.DrawLine(center + direction * TipClearance, ray.Root, color, 2f, true);
            }

            var warningMark = (center + (_warningRoot - center).Normalized() * TipClearance).Lerp(_warningRoot, 0.57f);
            if ((Flash ? _warningRed : _warningYellow) is { } icon)
            {
                var size = icon.GetSize();
                canvas.DrawTextureRect(icon, new Rect2(warningMark - size * 0.5f, size), false);
            }
            else
            {
                canvas.DrawLine(warningMark + Vector2.Up * 11f, warningMark + Vector2.Down * 3f, WarningColor, 5f, true);
                canvas.DrawCircle(warningMark + Vector2.Down * 10f, 2.5f, WarningColor);
            }
            return;
        }

        var extend = Mathf.Clamp((Elapsed - WarningSeconds) / ExtendSeconds, 0f, 1f);
        var retract = Mathf.Clamp((Elapsed - RetractStart) / RetractSeconds, 0f, 1f);
        var reach = (1f - Mathf.Pow(1f - extend, 3f)) * (1f - retract * retract);
        foreach (var ray in _rays)
            DrawTentacle(canvas, center, ray, reach);
    }

    private void DrawTentacle(Control canvas, Vector2 center, Ray ray, float reach)
    {
        var outward = ray.Root - center;
        var distance = outward.Length();
        var length = (distance - TipClearance) * reach;
        if (length < 3f)
            return;

        var direction = outward / distance;
        var across = direction.Orthogonal();
        var phase = Elapsed * 21f + ray.Phase;
        var baseWidth = Mathf.Min(length * 0.32f, 13f + 3f * Mathf.Sin(phase));
        for (var i = 0; i < Segments; i++)
        {
            var t = (float)i / Segments;
            var radius = distance - length * t;
            var sway = Mathf.Sin(t * Mathf.Pi) * (Mathf.Sin(phase - t * 9f) * 10f + Mathf.Sin(phase * 1.4f + t * 13f) * 3f);
            var width = baseWidth * Mathf.Pow(1f - t, 0.62f) * (0.89f + 0.11f * Mathf.Sin(phase + t * 18f));
            var spine = center + direction * radius + across * sway;
            _silhouette[i] = spine - across * width;
            _silhouette[^(i + 1)] = spine + across * width;
            _shine[i] = spine - across * (width * 0.36f);
        }

        _silhouette[Segments] = center + direction * (distance - length);
        canvas.DrawColoredPolygon(_silhouette, Ink);
        canvas.DrawPolyline(_silhouette, InkEdge, 1.6f, true);
        canvas.DrawPolyline(_shine, InkShine, 2.5f, true);
    }

    private float DistanceToEdge(Vector2 direction)
    {
        var edge = new Vector2(direction.X < 0f ? _bounds.Position.X : _bounds.End.X,
            direction.Y < 0f ? _bounds.Position.Y : _bounds.End.Y);
        var offset = (edge - _startCenter).Abs();
        var dx = offset.X / Mathf.Max(Mathf.Abs(direction.X), 0.0001f);
        var dy = offset.Y / Mathf.Max(Mathf.Abs(direction.Y), 0.0001f);
        return Mathf.Min(dx, dy);
    }

    private readonly record struct Ray(Vector2 Root, float Phase);
}
