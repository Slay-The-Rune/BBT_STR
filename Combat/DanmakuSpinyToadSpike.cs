using Godot;

namespace BBT_STR.Combat;

/// <summary>一段尖刺飞行。初爆抵墙后停驻，拔墙重射另行编号。</summary>
internal sealed class DanmakuSpinyToadSpike(
    Vector2 origin, Vector2 direction, float speed, float wallDistance, bool pinsToWall)
{
    internal const string TypeId = "spiny_toad_spike";
    private const float FadeSeconds = 0.16f;
    private const float PinShakeSeconds = 0.12f;

    private static Shader? _shader;
    private float _distance;
    private float _previousDistance;
    private float _pinnedSeconds;
    private float _alpha = 1f;
    private float? _warning;

    internal bool IsPinned => pinsToWall && _distance >= wallDistance;

    internal void Warn(float progress) => _warning = progress;

    internal bool Tick(DanmakuBullet bullet, float delta, Rect2 bounds)
    {
        _previousDistance = _distance;
        if (IsPinned)
        {
            _pinnedSeconds += delta;
            bullet.Damage = 0;
            bullet.GrazePoints = 0;
            return false;
        }

        _distance += speed * delta;
        if (pinsToWall)
            _distance = Mathf.Min(wallDistance, _distance);

        bullet.Position = Center - bullet.VisualSize * 0.5f;
        // 等刺尾完全穿过绿边后再淡出，避免边缘站位碰到已消失的刺。
        if (!pinsToWall && !bounds.Grow(bullet.VisualSize.Y * 0.5f).HasPoint(Center))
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

    private Vector2 Center => origin + direction * _distance;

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
            Material = new ShaderMaterial { Shader = _shader ??= MakeShader() },
        };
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
        var axis = direction.Rotated(tremble);
        var center = IsPinned ? Center + (direction - axis) * (bullet.VisualSize.Y * 0.5f) : Center;
        node.Position = center - node.PivotOffset;
        node.Rotation = axis.Angle() + Mathf.Pi * 0.5f;
        node.Modulate = new Color(1f, 1f, 1f, _alpha);
        ((ShaderMaterial)node.Material).SetShaderParameter("flash", flash);
    }

    private static Shader MakeShader() => new()
    {
        Code = """
            shader_type canvas_item;
            uniform float flash = 0.0;
            void fragment() {
                vec4 texel = texture(TEXTURE, UV);
                vec3 lit = mix(texel.rgb, vec3(0.88, 0.65, 0.37), 0.38);
                COLOR = vec4(mix(lit, vec3(1.0, 0.98, 0.9), flash), 1.0) * vec4(1.0, 1.0, 1.0, COLOR.a);
            }
            """,
    };
}
