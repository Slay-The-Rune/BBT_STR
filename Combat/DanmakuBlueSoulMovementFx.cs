using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>Local, world-space pixel effects. One canvas per simulation, no combat RNG.</summary>
internal sealed class DanmakuBlueSoulMovementFx
{
    private enum Kind { Dust, Sweat, Chip }
    private record struct Particle(Kind Kind, Vector2 Origin, Vector2 Speed, float Lifetime, float Size)
    {
        internal float Age;
    }

    private static DanmakuBlueSoulMovementFx Current => SoulSimulation.State<DanmakuBlueSoulMovementFx>();
    private readonly Particle[] _particles = new Particle[72];
    private int _count;
    private float _scale, _sweatWait;
    private int _beat;
    private Control? _canvas;

    internal static void Reset()
    {
        var fx = Current;
        if (GodotObject.IsInstanceValid(fx._canvas))
        {
            fx._canvas!.Draw -= fx.Draw;
            fx._canvas.QueueFree();
        }
        fx._canvas = null;
        fx._count = fx._beat = 0;
        fx._sweatWait = 0;
    }

    private static DanmakuBlueSoulMovementFx? At(DanmakuSoul soul)
    {
        if (!GodotObject.IsInstanceValid(soul.Node) || soul.Node.GetParent() is not Control parent)
            return null;
        var fx = Current;
        if (!GodotObject.IsInstanceValid(fx._canvas) || fx._canvas!.GetParent() != parent)
        {
            Reset();
            fx._scale = DanmakuBlueSoulGameplay.WorldScale;
            fx._canvas = new Control
            {
                Name = "BlueMovementFx", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 11,
            };
            fx._canvas.Draw += fx.Draw;
            parent.AddChildSafely(fx._canvas);
        }
        // The room origin can move outside the viewport. Anchor the canvas at
        // the latest burst while retaining world coordinates for older particles.
        fx._canvas.Position = soul.GetMovementWorldRect().GetCenter().Round();
        return fx;
    }

    private void Add(Kind kind, Vector2 at, float vx, float vy, float life, float size)
    {
        if (_count == _particles.Length) return;
        _particles[_count++] = new Particle(kind, at, new Vector2(vx, vy), life, size);
        _canvas!.QueueRedraw();
    }

    internal static void Tick(float dt, bool climbing)
    {
        var fx = Current;
        if (!climbing) fx._sweatWait = 0;
        if (fx._count == 0) return;
        if (!GodotObject.IsInstanceValid(fx._canvas)) { Reset(); return; }
        for (int i = fx._count - 1; i >= 0; i--)
        {
            ref var p = ref fx._particles[i];
            p.Age += dt;
            if (p.Age >= p.Lifetime) p = fx._particles[--fx._count];
        }
        fx._canvas!.QueueRedraw();
    }

    internal static void Jump(DanmakuSoul soul, int away = 0)
    {
        if (At(soul) is not { } fx) return;
        var body = soul.GetMovementWorldRect();
        var origin = away == 0 ? new Vector2(body.GetCenter().X, body.End.Y)
            : body.GetCenter() - Vector2.Right * (away * body.Size.X / 2);
        for (int i = 0; i < 4; i++)
        {
            int sign = (i & 1) == 0 ? -1 : 1;
            var start = away == 0 ? new Vector2(sign * (2 + i / 2), -1) : new Vector2(away, sign * (1 + i / 2));
            fx.Add(Kind.Dust, origin + start * fx._scale, (away == 0 ? sign : away) * (16 + i * 7),
                away == 0 ? -29 + i * 7 : -28 + i * 14, 0.34f - i * 0.024f, i < 2 ? 4f : 3f);
        }
    }

    internal static void Sweat(DanmakuSoul soul, int facing, bool climbingUp, bool tired, float dt)
    {
        var fx = Current;
        float interval = tired ? 0.085f : climbingUp ? 0.14f : 0.36f;
        fx._sweatWait = Mathf.Min(fx._sweatWait, interval) - dt;
        if (fx._sweatWait > 0 || At(soul) == null) return;
        fx._sweatWait = interval;
        int beat = fx._beat++ % 3;
        var at = soul.GetMovementWorldRect().GetCenter() + new Vector2(-facing * 7, -5 + beat) * fx._scale;
        fx.Add(Kind.Sweat, at, -facing * (15 + beat * 5), -24 + beat * 4, 0.38f, 1f);
    }

    internal static void GripJump(DanmakuSoul soul, int facing)
    {
        if (At(soul) is not { } fx) return;
        var at = soul.GetMovementWorldRect().GetCenter() + new Vector2(-facing * 7, -5) * fx._scale;
        for (int i = 0; i < 3; i++)
            fx.Add(Kind.Sweat, at, -facing * (15 + 21 * i), -77 + 32 * i, 0.39f - 0.025f * i, 1.15f);
        fx._sweatWait = 0.16f;
    }

    internal static void Debris(DanmakuSoul soul, Rect2 box)
    {
        if (At(soul) is not { } fx) return;
        for (int i = 0; (i + 0.5f) * 8 * fx._scale < box.Size.X; i++)
        {
            int dir = (i & 1) == 0 ? 1 : -1;
            var at = box.Position + new Vector2(i * 8 + 4, 7) * fx._scale;
            fx.Add(Kind.Chip, at, dir * 9, 7 + i % 3 * 5, 0.31f, 1.5f);
            fx.Add(Kind.Chip, at, -dir * 16, -12, 0.24f, 1f);
        }
    }

    private void Draw()
    {
        for (int i = 0; i < _count; i++)
        {
            ref var p = ref _particles[i];
            float t = p.Age, u = t / p.Lifetime;
            float gravity = p.Kind == Kind.Dust ? 70f : 205f;
            var pos = (p.Origin + (p.Speed * t + Vector2.Down * (gravity * t * t * 0.5f)) * _scale).Round()
                - _canvas!.Position;
            float alpha = Mathf.Clamp((1f - u) * 2.4f, 0f, 1f);
            if (p.Kind == Kind.Sweat)
            {
                var pixel = Vector2.One * (_scale * p.Size);
                _canvas!.DrawRect(new Rect2(pos, pixel * 2), new Color(0.18f, 0.80f, 1f, alpha));
                _canvas.DrawRect(new Rect2(pos + new Vector2(0, -pixel.Y), pixel), new Color(0.64f, 0.96f, 1f, alpha));
                _canvas.DrawRect(new Rect2(pos + new Vector2(pixel.X, 2 * pixel.Y), pixel), new Color(0.12f, 0.55f, 0.96f, alpha));
                _canvas.DrawRect(new Rect2(pos, pixel), new Color(1f, 1f, 1f, alpha));
            }
            else
            {
                var size = Vector2.One * (Mathf.Max(1f, Mathf.Round(p.Size * (1f - u))) * _scale);
                var tint = p.Kind == Kind.Chip ? new Color(0.65f, 0.70f, 0.81f, alpha)
                    : new Color(0.95f, 0.92f, 0.82f, alpha * 0.88f);
                if (p.Kind == Kind.Dust && u < 0.6f)
                {
                    var shade = new Color(0.63f, 0.61f, 0.58f, alpha * (0.6f - u));
                    _canvas!.DrawRect(new Rect2(pos - size * 0.75f, size * 1.5f), shade);
                }
                _canvas!.DrawRect(new Rect2(pos - size * 0.5f, size), tint);
            }
        }
    }
}
