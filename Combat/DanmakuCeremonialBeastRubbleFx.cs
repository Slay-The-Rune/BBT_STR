using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>踩踏扬尘与冲刺碎屑。无伤害；由招式推进，跟随滚屏，顿帧时一起停。</summary>
internal sealed class DanmakuCeremonialBeastRubbleFx(Node2D parent, bool followsWorld = true)
{
    private const string SmokePath = "res://images/vfx/vfx_rock_shatter/vfx_rock_shatter_smoke.png";
    private static readonly AtlasTexture?[] SmokeFrames = new AtlasTexture?[6];
    private static ShaderMaterial? _dustMaterial;
    private readonly RandomNumberGenerator _rng = NewRng();
    private readonly List<Piece> _pieces = [];
    private float _camera = DanmakuOrangeSoulGameplay.VisualFakeCamXDr;

    private sealed class Piece
    {
        internal required Sprite2D Sprite { get; init; }
        internal Vector2 Velocity;
        internal float Age;
        internal float Lifetime;
        internal float Gravity;
        internal float Drag;
        internal float Spin;
        internal Vector2 Scale;
        internal float Alpha;
        internal bool Dust;
        internal float? Floor;
        internal bool Bounced;
    }

    /// <summary>框边受力：小碎屑先弹起再掉回边沿，尘土沿边铺开。</summary>
    internal void EdgeBurst(Vector2 at, bool ceiling, float strength = 1f)
    {
        var inward = ceiling ? 1f : -1f;
        for (var i = 0; i < Math.Max(3, Mathf.RoundToInt(11f * strength)); i++)
        {
            var velocity = new Vector2(_rng.RandfRange(-145f, 145f), inward * _rng.RandfRange(100f, 290f)) * strength;
            Add(at + new Vector2(_rng.RandfRange(-17f, 17f), inward * 3f), velocity,
                _rng.RandfRange(3f, 8f), _rng.RandfRange(0.3f, 0.55f),
                gravity: 1050f, dust: false, floor: ceiling ? null : at.Y);
        }

        for (var i = 0; i < Math.Max(1, Mathf.RoundToInt(5f * strength)); i++)
        {
            var side = i % 2 == 0 ? -1f : 1f;
            Add(at + new Vector2(_rng.RandfRange(-12f, 12f), inward * 7f),
                new Vector2(side * _rng.RandfRange(65f, 155f), inward * _rng.RandfRange(15f, 55f)) * strength,
                _rng.RandfRange(30f, 50f), _rng.RandfRange(0.32f, 0.5f), gravity: 0f, dust: true);
        }
    }

    /// <summary>紧凑的侧向冲击锥：中心小碎片快，外缘碎片慢，随后自转、下坠。</summary>
    internal void DashBurst(Vector2 at, Vector2 direction, float strength = 1f)
    {
        direction = direction.LengthSquared() > 0.01f ? direction.Normalized() : Vector2.Right;
        var tangent = new Vector2(-direction.Y, direction.X);
        // 魂在滚屏框里靠镜头前进：碎屑继承撞击瞬间的前冲惯性，
        // 否则高速滚屏会吞掉整个侧向冲击锥，让碎片看起来全被吸向身后。
        var carried = followsWorld ? new Vector2(-DanmakuOrangeSoulGameplay.CameraSpeedDr
            * DanmakuOrangeSoulAssets.PixelScale * DanmakuOrangeSoulGameplay.LogicFps
            * DanmakuOrangeSoulGameplay.WorldTimeScale, 0f) : Vector2.Zero;
        for (var i = 0; i < 22; i++)
        {
            // 两次随机相加让碎片集中在冲击轴附近，不等角度撒成伞形。
            var spread = (_rng.Randf() + _rng.Randf() - 1f) * 0.8f;
            var core = 1f - Mathf.Abs(spread) / 0.8f;
            var speed = Mathf.Lerp(230f, 640f, core) * _rng.RandfRange(0.8f, 1.15f) * strength;
            Add(at + tangent * _rng.RandfRange(-7f, 7f), direction.Rotated(spread) * speed + carried,
                _rng.RandfRange(3f, 9f), _rng.RandfRange(0.24f, 0.48f), gravity: 850f, dust: false);
        }

        for (var i = 0; i < 4; i++)
        {
            Add(at + tangent * _rng.RandfRange(-5f, 5f),
                direction.Rotated(_rng.RandfRange(-0.22f, 0.22f)) * _rng.RandfRange(90f, 230f) * strength + carried,
                _rng.RandfRange(22f, 36f), _rng.RandfRange(0.22f, 0.36f), gravity: 0f, dust: true,
                angle: direction.Angle());
        }
    }

    internal void Tick(float dt)
    {
        var camera = DanmakuOrangeSoulGameplay.VisualFakeCamXDr;
        var scroll = followsWorld ? (camera - _camera) * DanmakuOrangeSoulAssets.PixelScale : 0f;
        _camera = camera;
        for (var i = _pieces.Count - 1; i >= 0; i--)
        {
            var p = _pieces[i];
            if (!GodotObject.IsInstanceValid(p.Sprite))
            {
                _pieces.RemoveAt(i);
                continue;
            }

            p.Age += dt;
            if (p.Age >= p.Lifetime)
            {
                p.Sprite.QueueFree();
                _pieces.RemoveAt(i);
                continue;
            }

            var before = p.Velocity;
            p.Velocity *= Mathf.Exp(-p.Drag * dt);
            p.Velocity.Y += p.Gravity * dt;
            p.Sprite.Position += (before + p.Velocity) * (dt * 0.5f) + new Vector2(scroll, 0f);
            if (p.Floor is float floor && p.Sprite.Position.Y >= floor && p.Velocity.Y > 0f)
            {
                p.Sprite.Position = new Vector2(p.Sprite.Position.X, floor);
                p.Velocity = new Vector2(p.Velocity.X * 0.55f, p.Bounced ? 0f : -p.Velocity.Y * 0.28f);
                p.Bounced = true;
                p.Spin *= 0.5f;
            }

            p.Sprite.Rotation += p.Spin * dt;
            var t = p.Age / p.Lifetime;
            var fade = 1f - Mathf.SmoothStep(0.45f, 1f, t);
            p.Sprite.Modulate = p.Sprite.Modulate with { A = p.Alpha * fade };
            if (p.Dust)
            {
                p.Sprite.Texture = SmokeFrame(Mathf.Min(5, (int)(t * 6f)));
                p.Sprite.Scale = p.Scale * Mathf.Lerp(0.65f, 1.5f, t);
            }
        }
    }

    internal void ShiftY(float dy)
    {
        foreach (var piece in _pieces)
        {
            if (GodotObject.IsInstanceValid(piece.Sprite))
                piece.Sprite.Position += new Vector2(0f, dy);
            if (piece.Floor is float floor)
                piece.Floor = floor + dy;
        }
    }

    private void Add(Vector2 at, Vector2 velocity, float size, float lifetime, float gravity, bool dust,
        float? floor = null, float angle = 0f)
    {
        var texture = dust ? SmokeFrame(0) : DanmakuCeremonialBeastRubbleBullet.FrameTexture(_rng.RandiRange(0, 3));
        if (texture == null || !GodotObject.IsInstanceValid(parent))
            return;

        var scale = size / Mathf.Max(1f, texture.GetSize().X);
        var spriteScale = new Vector2(scale * (dust ? 1.8f : 1f), scale * (dust ? 0.65f : _rng.RandfRange(0.65f, 1f)));
        var sprite = new Sprite2D
        {
            Name = dust ? "RubbleDust" : "RubbleChip",
            Texture = texture,
            Position = at,
            Scale = spriteScale,
            Rotation = dust ? angle : _rng.RandfRange(-Mathf.Pi, Mathf.Pi),
            Modulate = dust ? new Color(0.68f, 0.62f, 0.54f, 0.38f) : Colors.White,
            Material = dust ? DustMaterial() : null,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            ZIndex = dust ? 0 : 1,
        };
        parent.AddChildSafely(sprite);
        _pieces.Add(new Piece
        {
            Sprite = sprite, Velocity = velocity, Lifetime = lifetime, Gravity = gravity,
            Drag = dust ? 4f : 1.2f, Spin = dust ? _rng.RandfRange(-0.4f, 0.4f) : _rng.RandfRange(-13f, 13f),
            Scale = spriteScale, Alpha = sprite.Modulate.A, Dust = dust, Floor = floor,
        });
    }

    private static AtlasTexture? SmokeFrame(int frame)
    {
        if (SmokeFrames[frame] is { } cached && GodotObject.IsInstanceValid(cached))
            return cached;
        if (!ResourceLoader.Exists(SmokePath) || GD.Load<Texture2D>(SmokePath) is not { } atlas)
            return null;
        var size = atlas.GetSize();
        return SmokeFrames[frame] = new AtlasTexture
        {
            Atlas = atlas,
            Region = new Rect2(frame * size.X / 6f, 0f, size.X / 6f, size.Y),
        };
    }

    private static RandomNumberGenerator NewRng()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        return rng;
    }

    private static ShaderMaterial DustMaterial()
    {
        if (_dustMaterial != null && GodotObject.IsInstanceValid(_dustMaterial))
            return _dustMaterial;

        // 原版烟贴图接近黑色；保留动画的透明轮廓，改用尘土色，黑色战斗框里也能读出来。
        return _dustMaterial = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type canvas_item;
                    render_mode unshaded;
                    varying vec4 particle_tint;
                    void vertex() { particle_tint = COLOR; }
                    void fragment() {
                        COLOR = vec4(particle_tint.rgb, texture(TEXTURE, UV).a * particle_tint.a);
                    }
                    """,
            },
        };
    }
}
