using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SludgeSpinnerPattern
{
    private readonly Node2D _oil = new() { Name = "SpinnerOil" };
    private readonly Texture2D _dribble = GD.Load<Texture2D>(Particle);
    private readonly Texture2D _mist = GD.Load<Texture2D>(
        "res://images/vfx/monsters/sludge_spinner/sludge_spinner_drop_particle.png");
    private readonly List<Drip> _drips = [];
    private readonly List<Splash> _splashes = [];
    private float _nextDrip, _returnStart = float.PositiveInfinity;
    private int _burst;

    // These particles never enter the hit, graze or network lists. Advance
    // once per pose, not once per sub-frame sample of the rotating nozzle.
    private const float SpreadLife = .72f;
    private readonly record struct Drip(float Born, Vector2 Origin, Vector2 Speed, float Radius, bool Jet, float Life = .74f)
    {
        internal float Alpha(float age) => 1 - SpinnerPath.Smooth((age / Life - .5f) * 2);
    }
    private readonly record struct Splash(float Born, Vector2 At, Vector2 Tangent, float Radius, float Slide,
        float Force, float Alpha);

    private void TickResidue(float dt)
    {
        for (int i = _splashes.Count - 1; i >= 0; i--)
            if (_time - _splashes[i].Born >= SpreadLife) _splashes.RemoveAt(i);
        for (int i = _drips.Count - 1; i >= 0; i--)
        {
            var drip = _drips[i];
            float age = _time - drip.Born;
            var before = SpinnerPath.DropPosition(drip.Origin, drip.Speed, age - dt);
            var now = SpinnerPath.DropPosition(drip.Origin, drip.Speed, age);
            if (age >= drip.Life || SpreadAtWall(before, now, drip.Radius, dt, drip.Alpha(age)))
                _drips.RemoveAt(i);
        }

        bool jet = _shell != null;
        if (_actor.Spraying || _time >= _returnStart || _time < _nextDrip) return;
        var source = jet ? _actor.Mouth : _actor.Cheek;
        if (!arena.BulletCoordinateBounds.Grow(-4).HasPoint(source)) return;
        var outwards = (_actor.Mouth - _actor.Center).Normalized();
        float sway = MathF.Sin(2.4f * ++_burst);
        _nextDrip = _time + (jet ? .104f + .022f * sway : .27f + .075f * sway);
        for (int i = 0; i < (jet ? 3 : 2); i++)
        {
            var direction = outwards.Rotated((i - 1) * .52f + sway * .35f);
            var velocity = direction * (jet ? 155 - 28 * i : 65 - 20 * i) + Vector2.Up * (25 + 16 * sway);
            _drips.Add(new Drip(_time, source, velocity, i == 1 ? 5.6f : 3.7f, jet));
        }
    }

    private bool SpreadAtWall(Vector2 from, Vector2 to, float radius, float dt, float alpha = 1)
    {
        if (SpinnerPath.InkContact(_box, radius, from, to) is not { } hit) return false;
        var velocity = (to - from) / MathF.Max(dt, .0001f);
        var tangent = hit.Inward.Orthogonal();
        _splashes.Add(new Splash(_time - dt * (1 - hit.Fraction), hit.Point, tangent, radius,
            Math.Clamp(velocity.Dot(tangent) / 240, -1, 1),
            Math.Clamp(-velocity.Dot(hit.Inward) / 240, 0, 1), alpha));
        return true;
    }

    private void DrawResidue()
    {
        float fade = 1 - SpinnerPath.Smooth((_time - _returnStart - .28f) / .27f);
        foreach (var d in _drips)
        {
            float age = _time - d.Born;
            float r = d.Radius * (1 - .48f * age);
            var color = new Color(1.4f, 1.45f, 1.6f, fade * d.Alpha(age));
            var position = SpinnerPath.DropPosition(d.Origin, d.Speed, age);
            _oil.DrawSetTransform(position, d.Speed.Angle() - MathF.PI / 2);
            if (d.Jet) _oil.DrawTextureRect(_mist, new(-r, -3.3f * r, 2 * r, 4.3f * r), false, color);
            if (d.Radius >= 9)
                _oil.DrawTextureRect(_blob, new(-r, -r, 2 * r, 2 * r), false, color);
            else
                _oil.DrawTextureRect(_dribble, new(-1.65f * r, -1.65f * r, 3.3f * r, 3.3f * r), false, color);
        }
        foreach (var s in _splashes)
        {
            float age = _time - s.Born;
            float squeeze = SpinnerPath.Smooth(age / .115f);
            float run = 1 - MathF.Exp(-7 * age);
            float width = s.Radius * (1 + squeeze * (.7f + .7f * s.Force) + run);
            float height = s.Radius * (2 - .92f * squeeze - .32f * run);
            float along = s.Slide * run * s.Radius * 2.1f;
            float opacity = s.Alpha * fade * (1 - SpinnerPath.Smooth((age - .21f) / (SpreadLife - .21f)));
            var color = new Color(1.35f, 1.4f, 1.5f, opacity);
            // Local X follows the wall and local Y points back into the box.
            _oil.DrawSetTransform(s.At, s.Tangent.Angle());
            _oil.DrawTextureRect(_blob, new(along - width, 0, width * 2, height), false, color);
            for (int i = 0; i < (s.Radius < 6 ? 2 : 5); i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                float x = along + side * s.Radius * run * (2.1f + .85f * i);
                float y = s.Radius * (.75f + s.Force) * run * (i % 3 + .7f);
                float r = s.Radius * (.54f - .053f * i) * (1 - age);
                _oil.DrawTextureRect(_blob, new(x - r, y - r, 2 * r, 2 * r), false, color);
            }
        }
        _oil.DrawSetTransform(Vector2.Zero);
    }
}
