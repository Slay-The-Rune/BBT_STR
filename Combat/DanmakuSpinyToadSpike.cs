using Godot;

namespace BBT_STR.Combat;

/// <summary>一段尖刺飞行。初爆抵墙后停驻，拔墙重射另行编号。</summary>
internal sealed class DanmakuSpinyToadSpike(
    Vector2 origin, Vector2 direction, float speed, float? wallDistance, Vector2 anchor, int index)
{
    internal const string TypeId = "spiny_toad_spike";
    private const float FadeSeconds = 0.16f;
    private const float PinShakeSeconds = 0.12f;

    private static Shader? _shader;
    private float _distance;
    private float _previousDistance;
    private float _pinnedSeconds = speed == 0f ? PinShakeSeconds : 0f;
    private Vector2? _anchoredCenter;
    private Vector2 _pinAxis;
    private Line2D? _trail;
    private Vector2 _launchAxis;
    private readonly bool _secondWave = (index & 1) != 0;
    private float _alpha = 1f;
    private float? _warning;

    internal bool IsPinned => wallDistance is { } wall && _distance >= wall;

    // 由方框压成竖框时，上下两排刺逐渐转向墙面法线，避免钉在相邻位置的弯刺穿插。
    internal static Vector2 PinAxis(Rect2 bounds, Vector2 anchor, Vector2 outward)
    {
        if (anchor.Y is > 0.001f and < 0.999f || bounds.Size.Y <= bounds.Size.X)
            return outward;
        var normal = anchor.Y < 0.5f ? Vector2.Up : Vector2.Down;
        return outward.Slerp(normal, 1f - bounds.Size.X / bounds.Size.Y);
    }

    internal void Warn(float progress, Vector2 launchAxis)
    {
        _warning = progress;
        _launchAxis = launchAxis;
    }

    internal bool Tick(DanmakuBullet bullet, float delta, Rect2 bounds)
    {
        _previousDistance = _distance;
        if (IsPinned)
        {
            _pinnedSeconds += delta;
            _pinAxis = PinAxis(bounds, anchor, direction);
            _anchoredCenter = bounds.Position + anchor * bounds.Size - _pinAxis * (bullet.VisualSize.Y * 0.5f - 2f);
            bullet.Position = Center - bullet.VisualSize * 0.5f;
            bullet.Damage = 0;
            bullet.GrazePoints = 0;
            return false;
        }

        _distance += speed * delta;
        if (wallDistance is { } wall)
            _distance = Mathf.Min(wall, _distance);

        bullet.Position = Center - bullet.VisualSize * 0.5f;
        // 等刺尾完全穿过绿边后再淡出，避免边缘站位碰到已消失的刺。
        if (wallDistance == null && !bounds.Grow(bullet.VisualSize.Y * 0.5f).HasPoint(Center))
        {
            if (_alpha < 1f)
            {
                bullet.Damage = 0;
                bullet.GrazePoints = 0;
            }

            _alpha = Mathf.Max(0f, _alpha - delta / FadeSeconds);
        }

        return _alpha <= 0f;
    }

    private Vector2 Center => _anchoredCenter ?? origin + direction * _distance;

    internal (Vector2 Center, Vector2 Size, float Angle) GetSweptHitbox(DanmakuBullet bullet)
    {
        // 帧间只沿刺身长轴平移，两帧之间的整个窄矩形可以一次精确测完。
        var travel = _distance - _previousDistance;
        return (Center - direction * (travel * 0.5f),
            bullet.HitboxSize + new Vector2(travel, 0f), direction.Angle());
    }

    internal Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var (center, size, angle) = GetSweptHitbox(bullet);
        return DanmakuRotatedHitbox.GetEnclosingAabb(center, size, angle);
    }

    internal bool Touches(DanmakuBullet bullet, Rect2 rect)
    {
        var (center, size, angle) = GetSweptHitbox(bullet);
        return DanmakuRotatedHitbox.IntersectsAabb(center, size, angle, rect);
    }

    internal Control CreateVisual(DanmakuBullet bullet)
    {
        var visual = new TextureRect
        {
            Name = "SpinyToadSpike",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = bullet.TextureOverride,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = bullet.VisualSize,
            PivotOffset = bullet.VisualSize * 0.5f,
            ZIndex = 1,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Material = new ShaderMaterial { Shader = _shader ??= MakeShader() },
        };
        var color = _secondWave ? new Color("86f9e0") : new Color("ffb45c");
        ((ShaderMaterial)visual.Material).SetShaderParameter("rim", color);
        if (speed > 0f)
        {
            var tail = bullet.VisualSize * new Vector2(0.5f, 0.76f);
            _trail = new Line2D
            {
                Points = [tail, tail + Vector2.Down * 18f, tail + Vector2.Down * 46f],
                Width = 8f,
                Gradient = new Gradient { Colors = [new Color(color, 0.68f), new Color(color, 0f)] },
                ShowBehindParent = true,
                Antialiased = true,
            };
            visual.AddChild(_trail);
        }
        SyncVisual(visual, bullet);
        return visual;
    }

    internal void SyncVisual(Control node, DanmakuBullet bullet)
    {
        var tremble = 0f;
        var flash = 0f;
        if (_warning is float warning)
        {
            tremble = Mathf.Sin(warning * Mathf.Tau * 12f) * (0.035f + 0.09f * warning);
            flash = 0.25f + 0.75f * Mathf.Pow(Mathf.Sin(warning * Mathf.Pi * 5f), 2f);
        }
        else if (IsPinned && _pinnedSeconds < PinShakeSeconds)
        {
            var t = _pinnedSeconds / PinShakeSeconds;
            tremble = Mathf.Sin(t * Mathf.Tau * 3f) * (1f - t) * 0.11f;
            flash = (1f - t) * 0.8f;
        }

        // 以钉住的刺尖为支点抖动。
        var flight = Mathf.Min(1f, _distance / 140f);
        if (!IsPinned && wallDistance != null)
            tremble += (_secondWave ? -1f : 1f) * (1f - flight) * 0.42f;

        var pull = _warning is { } tWarn ? Mathf.SmoothStep(0.64f, 1f, tWarn) : 0f;
        var rest = _anchoredCenter.HasValue ? _pinAxis : direction;
        var wobble = rest.Rotated(tremble * (1f - pull));
        var axis = pull > 0f ? wobble.Slerp(_launchAxis, pull) : wobble;
        var center = IsPinned ? Center + (rest - wobble) * (bullet.VisualSize.Y * 0.5f) : Center;
        node.Position = center - node.PivotOffset;
        node.Rotation = axis.Angle() + Mathf.Pi * 0.5f;
        if (_trail != null)
            _trail.Visible = !IsPinned;
        var stretch = IsPinned ? 0f : 0.16f * Mathf.Sin(Mathf.Pi * flight);
        node.Scale = new Vector2(1f - stretch, 1f + stretch);
        node.Modulate = new Color(1f, 1f, 1f, _alpha);
        ((ShaderMaterial)node.Material).SetShaderParameter("flash", flash);
    }

    private static Shader MakeShader() => new()
    {
        Code = """
            shader_type canvas_item;
            uniform float flash = 0.0;
            uniform vec4 rim : source_color;
            void fragment() {
                vec4 texel = texture(TEXTURE, UV);
                vec2 d = TEXTURE_PIXEL_SIZE * vec2(2.5, 2.5);
                float inner = min(min(texture(TEXTURE, UV + vec2(d.x, 0.0)).a, texture(TEXTURE, UV - vec2(d.x, 0.0)).a),
                                  min(texture(TEXTURE, UV + vec2(0.0, d.y)).a, texture(TEXTURE, UV - vec2(0.0, d.y)).a));
                vec3 face = mix(texel.rgb * 1.3, rim.rgb, 0.24 + 0.37 * (1.0 - UV.y));
                vec3 lit = mix(rim.rgb, face, inner);
                COLOR = vec4(mix(lit, vec3(1.0, 0.98, 0.9), flash), COLOR.a);
            }
            """,
    };
}
