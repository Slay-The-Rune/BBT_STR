using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 橙魂撞上敌人的打击特效，照原作 <c>obj_orangeheart_hazard_Create_0</c> 的 <c>do_hit_event</c>：
/// <list type="bullet">
/// <item>斩痕 <c>spr_thrash_slash</c>：alpha 0.8，缩放 (0.65, 6)，强冲刺（|fakecamxspeedadditional| &gt; 13）翻倍，2 帧内纵向缩到 0。</item>
/// <item>冲击波 <c>spr_explosive_shockwave</c> 第 0 帧：alpha 0.8，缩放 2 → 0，2 帧。</item>
/// <item>两道竖着的冲击波残影（第 2 帧起，角度 90/270）：第 6 帧才出现，6 / 12 帧内放大到 (6, 1.5)、帧推到 5、淡出；第二道往右漂 12/帧。</item>
/// <item>第 6 帧撒 6 个白像素：2 或 4 像素，随机方向 12~24/帧（横向 ×0.35 再 +6），8~24 帧内减速、淡出。</item>
/// </list>
/// 时间按原作 30 帧走、吃真实时间；DR 像素乘 <see cref="DanmakuOrangeSoulAssets.PixelScale"/>。
/// </summary>
internal sealed class DanmakuCeremonialBeastHitFx
{
    private const float Step = 1f / DanmakuOrangeSoulGameplay.LogicFps;

    private const float Px = DanmakuOrangeSoulAssets.PixelScale;

    private readonly List<Piece> _pieces = [];

    private readonly RandomNumberGenerator _rng = new();

    private Node? _parent;

    private Vector2 _hit;

    private int _baseZ;

    private float _accum;

    private int _frame;

    private bool _active;

    internal bool Busy => _active;

    internal void Play(Node parent, Vector2 hitGlobal, bool strong, int baseZ)
    {
        Clear();
        _rng.Randomize();
        _parent = parent;
        _hit = hitGlobal;
        _baseZ = baseZ;
        _accum = 0f;
        _frame = 0;
        _active = true;
        SpawnSlash(strong);
        SpawnShockwave();
        SpawnAfterimage(lerpFrames: 6, driftPerFrame: 0f);
        SpawnAfterimage(lerpFrames: 12, driftPerFrame: 12f * Px);
    }

    internal void Tick(float dt)
    {
        if (!_active)
            return;

        _accum += dt;
        while (_accum >= Step && _active)
        {
            _accum -= Step;
            StepFrame();
        }
    }

    internal void Clear()
    {
        foreach (var piece in _pieces)
            piece.Free();

        _pieces.Clear();
        _active = false;
    }

    private void StepFrame()
    {
        _frame++;
        if (_frame == 6)
            SpawnPixels();

        for (var i = _pieces.Count - 1; i >= 0; i--)
        {
            if (_pieces[i].Tick())
                continue;

            _pieces[i].Free();
            _pieces.RemoveAt(i);
        }

        if (_pieces.Count == 0 && _frame > 6)
            _active = false;
    }

    private void SpawnSlash(bool strong)
    {
        var texture = DanmakuOrangeSoulAssets.ThrashSlash(0);
        if (texture == null)
            return;

        var mul = strong ? 2f : 1f;
        var sprite = Make(texture, _hit, _baseZ + 4);
        sprite.RotationDegrees = _rng.Randf() < 0.5f ? 5f + _rng.Randf() * 25f : -5f - _rng.Randf() * 25f;
        sprite.Modulate = Colors.White with { A = 0.8f };
        var scale = new Vector2(0.65f, 6f) * mul;
        _pieces.Add(new Piece(sprite, 2, age =>
        {
            var t = Mathf.Clamp(age / 2f, 0f, 1f);
            sprite.Scale = new Vector2(scale.X, Mathf.Lerp(scale.Y, 0f, t)) * Px;
        }));
    }

    private void SpawnShockwave()
    {
        var texture = DanmakuOrangeSoulAssets.ExplosiveShockwave(0);
        if (texture == null)
            return;

        var sprite = Make(texture, _hit, _baseZ + 3);
        sprite.Modulate = Colors.White with { A = 0.8f };
        _pieces.Add(new Piece(sprite, 2, age =>
        {
            var t = Mathf.Clamp(age / 2f, 0f, 1f);
            sprite.Scale = Vector2.One * Mathf.Lerp(2f, 0f, t) * Px;
        }));
    }

    /// <summary><c>scr_afterimage</c>：先藏 6 帧，再在 <paramref name="lerpFrames"/> 帧内放大、换帧、淡出。</summary>
    private void SpawnAfterimage(int lerpFrames, float driftPerFrame)
    {
        if (DanmakuOrangeSoulAssets.ExplosiveShockwave(2) is not { } texture)
            return;

        var sprite = Make(texture, _hit, _baseZ + 2);
        sprite.RotationDegrees = _rng.Randf() < 0.5f ? 90f : 270f;
        sprite.Modulate = Colors.White with { A = 0.85f };
        sprite.Scale = new Vector2(2.5f, 0.75f) * Px;
        sprite.Visible = false;
        const int delay = 6;
        _pieces.Add(new Piece(sprite, delay + lerpFrames, age =>
        {
            if (age < delay)
                return;

            sprite.Visible = true;
            var t = Mathf.Clamp((age - delay) / (float)lerpFrames, 0f, 1f);
            sprite.Modulate = Colors.White with { A = Mathf.Lerp(0.85f, 0f, t) };
            sprite.Texture = DanmakuOrangeSoulAssets.ExplosiveShockwave((int)Mathf.Lerp(2f, 5f, t)) ?? sprite.Texture;
            sprite.Scale = new Vector2(Mathf.Lerp(2.5f, 6f, t), Mathf.Lerp(0.75f, 1.5f, t)) * Px;
            if (age > delay)
                sprite.GlobalPosition += new Vector2(driftPerFrame, 0f);
        }));
    }

    private void SpawnPixels()
    {
        if (DanmakuOrangeSoulAssets.Pixel is not { } texture)
            return;

        for (var a = 0; a < 6; a++)
        {
            var size = _rng.RandiRange(0, 2) != 0 ? 2f : 4f;
            var direction = _rng.RandiRange(0, 360);
            var speed = 12f + _rng.Randf() * 12f;
            // GameMaker 的 direction 逆时针、屏幕 Y 朝下。
            var velocity = new Vector2(Mathf.Cos(Mathf.DegToRad(direction)), -Mathf.Sin(Mathf.DegToRad(direction))) * speed;
            velocity.X *= 0.35f;
            var start = _hit + velocity * 2f * Px;
            velocity.X += 6f;
            var life = 8 + _rng.RandiRange(0, 16);
            var speedFrom = velocity.Length();
            var speedTo = _rng.Randf() * 2f;
            var speedFrames = Math.Max(1, life - _rng.RandiRange(0, 2));
            var heading = speedFrom > 0.001f ? velocity / speedFrom : Vector2.Right;

            var sprite = Make(texture, start, _baseZ + 1);
            sprite.RotationDegrees = -direction;
            sprite.Modulate = Colors.White with { A = 0.85f };
            sprite.Scale = Vector2.One * size * Px;
            _pieces.Add(new Piece(sprite, life, age =>
            {
                var su = Mathf.Clamp(age / (float)speedFrames, 0f, 1f);
                var currentSpeed = Mathf.Lerp(speedFrom, speedTo, 1f - (1f - su) * (1f - su));
                sprite.GlobalPosition += heading * currentSpeed * Px;
                if (size > 2f)
                {
                    var xu = Mathf.Clamp(age / (float)Math.Max(1, life - 2), 0f, 1f);
                    sprite.Scale = new Vector2(Mathf.Lerp(size, 2f, xu), size) * Px;
                }

                sprite.Modulate = Colors.White with { A = Mathf.Lerp(0.85f, 0f, Mathf.Clamp(age / (float)life, 0f, 1f)) };
            }));
        }
    }

    private Sprite2D Make(Texture2D texture, Vector2 global, int z)
    {
        var sprite = new Sprite2D
        {
            Name = "OrangeHitFx",
            Texture = texture,
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZAsRelative = false,
            ZIndex = z,
        };
        _parent?.AddChildSafely(sprite);
        sprite.GlobalPosition = global;
        return sprite;
    }

    /// <summary>一个特效块：活 <c>life</c> 帧，每帧调一次 <c>step(age)</c>。</summary>
    private sealed class Piece
    {
        private readonly Sprite2D _sprite;

        private readonly int _life;

        private readonly Action<int> _step;

        private int _age;

        internal Piece(Sprite2D sprite, int life, Action<int> step)
        {
            _sprite = sprite;
            _life = Math.Max(1, life);
            _step = step;
            _step(0);
        }

        internal bool Tick()
        {
            if (!GodotObject.IsInstanceValid(_sprite))
                return false;

            _age++;
            _step(_age);
            return _age < _life;
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_sprite))
                _sprite.QueueFree();
        }
    }
}