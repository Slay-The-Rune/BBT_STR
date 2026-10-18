using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// <c>obj_orangeheart_hazard</c> 的 <c>do_hit_event</c>：斩痕、冲击波、白块。
/// 缩放是 DR 的 <c>image_xscale</c>，画到屏幕上再乘 <see cref="DanmakuOrangeSoulAssets.PixelScale"/>。
/// </summary>
internal sealed class DanmakuCeremonialBeastHitFx
{
    private const float Step = 1f / DanmakuOrangeSoulGameplay.LogicFps;

    private readonly List<Piece> _pieces = [];

    private readonly RandomNumberGenerator _rng = new();

    private float _accum;

    private int _frames = -1;

    private bool _spawned;

    private Vector2 _hit;

    private bool _strong;

    internal bool Busy => _spawned && _pieces.Count > 0;

    internal void Play(Node parent, Vector2 hitGlobal, bool strong)
    {
        Clear();
        _hit = hitGlobal;
        _strong = strong;
        _frames = 0;
        _spawned = true;
        _accum = 0f;
        SpawnImpact(parent);
    }

    internal void Tick(Node parent, float dt)
    {
        if (!_spawned)
            return;

        _accum += dt;
        while (_accum >= Step)
        {
            _accum -= Step;
            StepFrame(parent);
        }
    }

    internal void Clear()
    {
        foreach (var piece in _pieces)
            piece.Free();
        _pieces.Clear();
        _spawned = false;
        _frames = -1;
    }

    private void StepFrame(Node parent)
    {
        _frames++;
        if (_frames == 6)
            SpawnDelayed(parent);

        for (var i = _pieces.Count - 1; i >= 0; i--)
        {
            if (!_pieces[i].Tick())
            {
                _pieces[i].Free();
                _pieces.RemoveAt(i);
            }
        }
    }

    private void SpawnImpact(Node parent)
    {
        var slash = DanmakuOrangeSoulAssets.ThrashSlash(0);
        if (slash != null)
        {
            var angle = _rng.Randf() < 0.5f
                ? Mathf.DegToRad(5f + _rng.Randf() * 25f)
                : Mathf.DegToRad(-(5f + _rng.Randf() * 25f));
            var mul = _strong ? 2f : 1f;
            var sprite = Make(parent, slash, _hit, 96);
            sprite.Rotation = angle;
            sprite.Modulate = Colors.White with { A = 0.8f };
            _pieces.Add(Piece.Scale(sprite, new Vector2(0.65f * mul, 6f * mul), new Vector2(0.65f * mul, 0f), 2));
        }

        var wave = DanmakuOrangeSoulAssets.ExplosiveShockwave(0);
        if (wave != null)
        {
            var sprite = Make(parent, wave, _hit, 95);
            sprite.Modulate = Colors.White with { A = 0.8f };
            _pieces.Add(Piece.Scale(sprite, new Vector2(2f, 2f), Vector2.Zero, 2));
        }
    }

    private void SpawnDelayed(Node parent)
    {
        var wave = DanmakuOrangeSoulAssets.ExplosiveShockwave(2);
        if (wave != null)
        {
            for (var i = 0; i < 2; i++)
            {
                var sprite = Make(parent, wave, _hit, 94);
                sprite.RotationDegrees = _rng.Randf() < 0.5f ? 90f : 270f;
                sprite.Modulate = Colors.White with { A = 0.85f };
                var frames = i == 0 ? 6 : 12;
                var drift = i == 0 ? 0f : 12f * DanmakuOrangeSoulAssets.PixelScale;
                _pieces.Add(Piece.Wave(sprite, frames, drift));
            }
        }

        var pixel = DanmakuOrangeSoulAssets.Pixel;
        if (pixel == null)
            return;

        for (var i = 0; i < 6; i++)
        {
            var big = _rng.RandiRange(0, 2) == 0;
            var size = big ? 4f : 2f;
            var sprite = Make(parent, pixel, _hit, 93);
            var direction = _rng.Randf() * Mathf.Tau;
            var speed = (12f + _rng.Randf() * 12f) * DanmakuOrangeSoulAssets.PixelScale;
            var velocity = Vector2.FromAngle(direction) * speed;
            velocity.X *= 0.35f;
            velocity.X += 6f * DanmakuOrangeSoulAssets.PixelScale;
            sprite.GlobalPosition += velocity * 2f;
            sprite.Rotation = direction;
            var life = 8 + _rng.RandiRange(0, 16);
            _pieces.Add(Piece.Mote(sprite, size, big ? 2f : size, velocity, life));
        }
    }

    internal void PlayHurtMotes(Node parent, Vector2 heartGlobal)
    {
        var pixel = DanmakuOrangeSoulAssets.Pixel;
        if (pixel == null)
            return;

        if (!_spawned)
        {
            _spawned = true;
            _frames = 0;
            _accum = 0f;
        }

        var origin = heartGlobal + new Vector2(-40f, 0f) * DanmakuOrangeSoulAssets.PixelScale;
        for (var a = 0; a < 6; a++)
        {
            var big = _rng.RandiRange(0, 2) == 0;
            var size = big ? 5f : 3f;
            var sprite = Make(parent, pixel, origin, 93);
            sprite.Modulate = DanmakuOrangeSoulAssets.GmOrange with { A = 0.85f };
            var direction = Mathf.DegToRad(135f + _rng.Randf() * 90f);
            var speed = (1f + 3f * a) * DanmakuOrangeSoulAssets.PixelScale;
            var velocity = Vector2.FromAngle(direction) * speed;
            velocity.X *= 0.75f;
            velocity.Y *= 0.35f;
            velocity.X += 6f * DanmakuOrangeSoulAssets.PixelScale;
            sprite.Rotation = direction;
            var life = 20 - (1 + a * 3);
            _pieces.Add(Piece.Mote(sprite, size, big ? 2f : size, velocity, life));
        }
    }

    private static Sprite2D Make(Node parent, Texture2D texture, Vector2 global, int z)
    {
        var sprite = new Sprite2D
        {
            Texture = texture,
            Centered = true,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZAsRelative = false,
            ZIndex = z,
        };
        parent.AddChildSafely(sprite);
        sprite.GlobalPosition = global;
        return sprite;
    }

    private sealed class Piece
    {
        private readonly Sprite2D _sprite;

        private readonly int _life;

        private readonly Vector2 _fromScale;

        private readonly Vector2 _toScale;

        private readonly float _drift;

        private readonly bool _frameWave;

        private Vector2 _velocity;

        private readonly float _endSize;

        private readonly bool _mote;

        private int _age;

        private Piece(Sprite2D sprite, int life, Vector2 from, Vector2 to, float drift, bool wave, Vector2 velocity, float endSize, bool mote)
        {
            _sprite = sprite;
            _life = Math.Max(1, life);
            _fromScale = from;
            _toScale = to;
            _drift = drift;
            _frameWave = wave;
            _velocity = velocity;
            _endSize = endSize;
            _mote = mote;
            ApplyScale(0f);
        }

        internal static Piece Scale(Sprite2D sprite, Vector2 fromGm, Vector2 toGm, int life) =>
            new(sprite, life, Gm(fromGm), Gm(toGm), 0f, false, Vector2.Zero, 0f, false);

        internal static Piece Wave(Sprite2D sprite, int life, float drift) =>
            new(
                sprite,
                life,
                Gm(new Vector2(2.5f, 0.75f)),
                Gm(new Vector2(6f, 1.5f)),
                drift,
                true,
                Vector2.Zero,
                0f,
                false);

        internal static Piece Mote(Sprite2D sprite, float size, float endSize, Vector2 velocity, int life) =>
            new(sprite, life, Vector2.One * size * DanmakuOrangeSoulAssets.PixelScale, Vector2.One * endSize * DanmakuOrangeSoulAssets.PixelScale, 0f, false, velocity, endSize, true);

        internal bool Tick()
        {
            _age++;
            var t = Mathf.Clamp(_age / (float)_life, 0f, 1f);
            if (_frameWave)
            {
                var frame = 2f + t * 3f;
                var texture = DanmakuOrangeSoulAssets.ExplosiveShockwave((int)frame);
                if (texture != null)
                    _sprite.Texture = texture;
            }

            ApplyScale(t);
            _sprite.GlobalPosition += new Vector2(_drift, 0f) + (_mote ? _velocity : Vector2.Zero);
            if (_mote)
            {
                var speed = _velocity.Length();
                var next = Mathf.Lerp(speed, _endSize, t);
                if (speed > 0.001f)
                    _velocity = _velocity / speed * next;
            }

            var alpha = Mathf.Lerp(_sprite.Modulate.A == 0f ? 0.85f : _sprite.Modulate.A, 0f, _mote || _frameWave ? t : 0f);
            if (!_mote && !_frameWave)
                alpha = 0.8f * (1f - t);
            _sprite.Modulate = _sprite.Modulate with { A = alpha };
            return _age < _life;
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_sprite))
                _sprite.QueueFree();
        }

        private void ApplyScale(float t)
        {
            _sprite.Scale = _fromScale.Lerp(_toScale, t);
        }

        private static Vector2 Gm(Vector2 scale) => scale * DanmakuOrangeSoulAssets.PixelScale;
    }
}
