using Godot;

namespace BBT_STR.Combat;

/// <summary>一框一波的安全圈、放射预警和墨水触手，共用同一条时间轴。</summary>
internal sealed class DanmakuVantomLanceZone
{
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
    private static readonly float Radius = DanmakuVantomInkArena.CircleRadiusPx * Mathf.Sqrt(0.75f);
    private static readonly Color Ink = new("0c0712");
    private static readonly Color InkEdge = new("644164");
    private static readonly Color InkShine = new("321c36");
    private static Shader? _zoneShader;

    private const string ZoneShaderCode = """
        shader_type canvas_item;
        uniform vec2 box_size;
        uniform vec2 circle_center;
        uniform float circle_radius;
        uniform float warning;
        uniform float ink;
        uniform float opacity;

        void fragment() {
            float d = length(UV * box_size - circle_center) - circle_radius;
            float outside = smoothstep(0.0, 1.5, d);
            float rim = 1.0 - smoothstep(1.0, 3.0, abs(d));
            vec4 tint = mix(vec4(0.67, 0.09, 0.19, warning), vec4(0.26, 0.12, 0.29, ink), step(0.001, ink));
            tint.a *= outside;
            COLOR = mix(tint, vec4(0.40, 1.0, 0.72, 0.97), rim);
            COLOR.a *= opacity;
        }
        """;

    private readonly Rect2 _bounds;
    private readonly Vector2 _center;
    private readonly Ray[] _rays = new Ray[RayCount];
    private readonly Vector2 _warningMark;
    private readonly Vector2[] _silhouette = new Vector2[Segments * 2 + 1];
    private readonly Vector2[] _shine = new Vector2[Segments];
    private Control? _artwork;
    private ShaderMaterial? _material;
    private Texture2D? _warningRed;
    private Texture2D? _warningYellow;

    internal float Elapsed { get; private set; }

    internal DanmakuVantomLanceZone(Rect2 bounds, float centerAngle, Random random)
    {
        _bounds = bounds;
        // 中心最多偏移 74px，正常移速在下一次 0.5s 预警内能走过两次选区的最大中心距。
        var roam = Mathf.Min(74f, Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.5f - Radius - 16f);
        var offsetRadius = Mathf.Max(0f, roam) * Mathf.Lerp(0.85f, 1f, random.NextSingle());
        _center = bounds.GetCenter() + Vector2.FromAngle(centerAngle) * offsetRadius;

        var offset = random.NextSingle() * Mathf.Tau;
        for (var i = 0; i < _rays.Length; i++)
        {
            var angle = offset + (i + Mathf.Lerp(-0.15f, 0.15f, random.NextSingle())) * Mathf.Tau / RayCount;
            _rays[i] = new Ray(angle, DistanceToEdge(Vector2.FromAngle(angle)), random.NextSingle() * Mathf.Tau);
        }

        var longest = _rays.MaxBy(ray => ray.Length);
        _warningMark = _center - bounds.Position + Vector2.FromAngle(longest.Angle) * Mathf.Lerp(Radius, longest.Length, 0.57f);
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

        var overlap = _bounds.Intersection(rect);
        var start = (overlap.Position - _center).Abs();
        var end = (overlap.End - _center).Abs();
        var farthestCorner = new Vector2(Mathf.Max(start.X, end.X), Mathf.Max(start.Y, end.Y));
        return farthestCorner.LengthSquared() > Radius * Radius;
    }

    internal Control CreateVisual()
    {
        var center = _center - _bounds.Position;
        _zoneShader ??= new Shader { Code = ZoneShaderCode };
        _material = new ShaderMaterial { Shader = _zoneShader };
        _material.SetShaderParameter("box_size", _bounds.Size);
        _material.SetShaderParameter("circle_center", center);
        _material.SetShaderParameter("circle_radius", Radius);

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
        artwork.Draw += () => Draw(artwork, center);
        node.AddChild(artwork);
        _artwork = artwork;
        SetElapsed(Elapsed);
        return node;
    }

    internal void SetElapsed(float elapsed)
    {
        Elapsed = elapsed;
        if (_artwork == null || !GodotObject.IsInstanceValid(_artwork))
            return;

        var extend = Mathf.Clamp((Elapsed - WarningSeconds) / ExtendSeconds, 0f, 1f);
        var fade = 1f - Mathf.Clamp((Elapsed - RetractStart) / RetractSeconds, 0f, 1f);
        _material!.SetShaderParameter("warning", Elapsed < WarningSeconds ? (Flash ? 0.29f : 0.18f) : 0f);
        _material.SetShaderParameter("ink", 0.82f * extend);
        _material.SetShaderParameter("opacity", fade);
        _artwork.Modulate = Colors.White with { A = fade };
        _artwork.QueueRedraw();
    }

    private bool Flash => (int)(Elapsed / DanmakuExclamationWarning.BlinkIntervalSeconds) % 2 == 0;

    private void Draw(Control canvas, Vector2 center)
    {
        if (Elapsed < WarningSeconds)
        {
            var color = Flash ? new Color("ff6177") : new Color("be334a");
            foreach (var ray in _rays)
            {
                var direction = Vector2.FromAngle(ray.Angle);
                canvas.DrawLine(center + direction * (Radius + RimGap), center + direction * ray.Length, color, 2f, true);
            }

            if ((Flash ? _warningRed : _warningYellow) is { } icon)
            {
                var size = icon.GetSize();
                canvas.DrawTextureRect(icon, new Rect2(_warningMark - size * 0.5f, size), false);
            }
            else
            {
                canvas.DrawLine(_warningMark + Vector2.Up * 11f, _warningMark + Vector2.Down * 3f, color, 5f, true);
                canvas.DrawCircle(_warningMark + Vector2.Down * 10f, 2.5f, color);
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
        var length = (ray.Length - Radius - RimGap) * reach;
        if (length < 3f)
            return;

        var direction = Vector2.FromAngle(ray.Angle);
        var across = direction.Orthogonal();
        var phase = Elapsed * 21f + ray.Phase;
        var baseWidth = Mathf.Min(length * 0.32f, 13f + 3f * Mathf.Sin(phase));
        for (var i = 0; i < Segments; i++)
        {
            var t = (float)i / Segments;
            var radius = ray.Length - length * t;
            var sway = Mathf.Sin(t * Mathf.Pi) * (Mathf.Sin(phase - t * 9f) * 10f + Mathf.Sin(phase * 1.4f + t * 13f) * 3f);
            var width = baseWidth * Mathf.Pow(1f - t, 0.62f) * (0.89f + 0.11f * Mathf.Sin(phase + t * 18f));
            var spine = center + direction * radius + across * sway;
            _silhouette[i] = spine - across * width;
            _silhouette[^(i + 1)] = spine + across * width;
            _shine[i] = spine - across * (width * 0.36f);
        }

        _silhouette[Segments] = center + direction * (ray.Length - length);
        canvas.DrawColoredPolygon(_silhouette, Ink);
        canvas.DrawPolyline(_silhouette, InkEdge, 1.6f, true);
        canvas.DrawPolyline(_shine, InkShine, 2.5f, true);
    }

    private float DistanceToEdge(Vector2 direction)
    {
        var edge = new Vector2(direction.X < 0f ? _bounds.Position.X : _bounds.End.X,
            direction.Y < 0f ? _bounds.Position.Y : _bounds.End.Y);
        var offset = (edge - _center).Abs();
        var dx = offset.X / Mathf.Max(Mathf.Abs(direction.X), 0.0001f);
        var dy = offset.Y / Mathf.Max(Mathf.Abs(direction.Y), 0.0001f);
        return Mathf.Min(dx, dy);
    }

    private readonly record struct Ray(float Angle, float Length, float Phase);
}
