using Godot;
using static BBT_STR.Combat.Patterns.LivingFogPlan;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class LivingFogCast
{
    private static readonly Color Ink = new("090818");
    private static readonly Color Shell = new("55406c");
    private static readonly Color Pearl = new("fff6df");
    private static readonly Color Poison = new("e6fd90");
    private static readonly Color Fuse = new("ff835c");
    private static readonly Color Ice = new("95f7fc");

    private void Draw()
    {
        switch (_move)
        {
            case Breath: DrawBreath(); break;
            case Ram: DrawDive(); break;
            default: DrawVolley(); break;
        }
    }

    private void DrawBreath()
    {
        var age = Time - BreathRelease;
        var axis = Vector2.One.Normalized();
        var side = new Vector2(axis.Y, -axis.X);
        if (age < 0)
        {
            if (Time < .60f) return;
            var alpha = Mathf.SmoothStep(.6f, 1.25f, Time);
            for (var i = 0; i < 10; i++)
            {
                var off = axis * ((i + 1) * 26f - (Time * 50f % 26f));
                var p = Corner - off;
                _art.DrawLine(p, p - axis * 12f, new Color(Poison, alpha * .8f), 2f);
            }
            _art.DrawArc(Corner, BreathRadius - age * 16f, Mathf.Pi, 1.5f * Mathf.Pi, 24, Poison, 3f);
            return;
        }

        // Thin out behind the harmful leading curl. Only its bright crest has a hitbox.
        var fade = 1f - Mathf.SmoothStep(1.48f, 2.12f, age);
        if (fade <= 0f) return;
        for (var i = 0; i < 48; i++)
        {
            var a = (age + i * .036f) % 1.728f;
            if (a > age) continue;
            var sway = Mathf.Sin(i * 2.4f + a * 5.2f);
            var p = BreathHead(a) + side * (sway * (4f + 18f * a));
            var opacity = (.49f - .23f * a) * fade;
            var r = (7f + 10f * a) * (.8f + .24f * Mathf.Cos(i * 7f + age));
            _art.DrawCircle(p, r, new Color(i % 3 == 0 ? Ink : Shell, opacity));
            if (i % 3 == 1) _art.DrawCircle(p + side * 5f, 1.6f, new Color(Poison, opacity));
        }
        var head = BreathHead(age);
        if (head.X < -BreathRadius) return;
        _art.DrawCircle(head, BreathRadius + 1.5f, Poison);
        _art.DrawCircle(head, BreathRadius - 1f, Ink);
        for (var i = 0; i < 3; i++)
        {
            var curl = head + Vector2.FromAngle(i * Mathf.Tau / 3f + age * 4) * 5.5f;
            _art.DrawArc(curl, 6f, age * 6f + i * 2f, age * 6f + i * 2f + 4f, 12, Poison, 2f);
        }
    }

    private void DrawDive()
    {
        if (Time >= ImpactTime) return;
        var alpha = Mathf.SmoothStep(.02f, .32f, Time);
        var t = Time / ImpactTime;
        var warning = new Color(Fuse.Lerp(Pearl, .5f + .5f * Mathf.Sin(Time * 23f)), alpha);
        for (var i = 0; i < 12; i++)
        {
            var a = (.5f + i / 12f) * Mathf.Pi;
            _art.DrawArc(Impact, RamRadius, a, a + .17f, 5, warning, 2.5f);
        }
        _art.DrawCircle(Impact, RamRadius, new Color(Fuse, .15f * t));
        _art.DrawArc(Impact, RamRadius * (1f - t), .5f * Mathf.Pi, 1.5f * Mathf.Pi, 30, warning, 4f);
        for (var i = -1; i <= 1; i++)
        {
            var p = Impact + new Vector2(-9f, i * 12f);
            _art.DrawLine(p, p + new Vector2(6f, -4f), warning, 3f);
            _art.DrawLine(p, p + new Vector2(6f, 4f), warning, 3f);
        }
        if (_actor == null)
        {
            var dive = Mathf.Clamp((Time - .62f) / (ImpactTime - .62f), 0f, 1f);
            DrawBomb(Impact + Vector2.Right * ((1f - dive * dive) * RamRunUp), 17f, true, t);
        }
    }

    private void DrawVolley()
    {
        var heavy = _move == Blast;
        var accent = heavy ? Fuse : Poison;
        if (_bulge > .03f)
        {
            var n = _vent.Inward;
            var across = _vent.Across;
            var p = _vent.Point + n * (11f + _bulge * 16f);
            var active = Mathf.Clamp(_bulge, 0f, 1f);
            for (var i = -4; i <= 4; i++)
            {
                float offset = i * 7.6f;
                var start = p + across * offset - n * (i * i * 1.1f);
                var streak = (Time * 1.9f + i * .17f + 2f) % 1f;
                _art.DrawLine(start + n * (8f + streak * 14f), start + n * (4f + streak * 10f),
                    new Color(accent, (1f - streak) * active), 2f);
            }
            if (_locked && _launched == 0)
            {
                var origin = _vent.Mouth(0, heavy);
                var dir = (heavy ? _aim - origin : _aim - p).Normalized();
                var start = heavy ? origin : p;
                var warn = new Color(accent, .6f + .34f * Mathf.Cos(Time * 23f));
                for (var d = 16f; d < start.DistanceTo(_aim); d += 13f)
                    _art.DrawLine(start + dir * d, start + dir * (d + 6f), warn, heavy ? 2f : 1.5f);
                if (heavy) _art.DrawArc(_aim, 14f, 0f, Mathf.Tau, 24, warn, 2f);
            }
            var count = heavy ? 1 : SmallCount;
            for (var i = _launched; i < count; ++i)
            {
                var bud = p + across * (heavy ? 0f : (i - 1.5f) * 12f);
                DrawBomb(bud, (heavy ? 12f : 5f) * active, heavy, 0f);
            }
        }

        foreach (var (flight, _, lane) in _shots)
        {
            var p = flight.Center;
            var dir = flight.Velocity.Normalized();
            var across = new Vector2(-dir.Y, dir.X);
            var radius = flight.Radius;
            for (var i = 1; i <= 5; i++)
            {
                var trail = p - dir * ((i * .53f + .36f) * radius)
                    + across * (Mathf.Sin(Time * 14f + lane + i) * i * .8f);
                _art.DrawCircle(trail, radius * (1f - i * .15f), new Color(Shell, .84f - i * .12f));
            }
            if (flight.Bend > .01f)
            {
                var radial = p - Focus;
                var a = radial.Angle();
                _art.DrawArc(Focus, radial.Length() - radius, a - .56f, a + .56f, 18,
                    new Color(Ice, flight.Bend), 2.7f);
            }
            // The light reveals the face and rim. Keep a silhouette and eyes outside it.
            var light = 1f - Mathf.SmoothStep(LightRadius, LightRadius + 31f, p.DistanceTo(Focus) - radius);
            DrawBomb(p, radius, heavy, flight.Pressure, light);
        }
    }

    private void DrawBomb(Vector2 p, float radius, bool heavy, float pressure, float light = 1f)
    {
        if (radius < 2f) return;
        var accent = heavy ? Fuse.Lerp(Pearl, pressure) : Poison;
        var pulse = .5f + .5f * Mathf.Sin(Time * (heavy ? 19f : 11f));
        var edge = Shell.Lerp(heavy ? Fuse.Lerp(Pearl, pulse) : Pearl, .43f + .57f * light);
        var r = radius * (1f + .06f * pulse);
        _art.DrawCircle(p, r * 1.48f, new Color(accent, .13f));
        for (var layer = 0; layer < 2; layer++)
        {
            for (var i = 0; i < 7; i++)
            {
                var dir = Vector2.FromAngle(i * Mathf.Tau / 7f + Time * 1.64f);
                var puff = p + dir * (.68f * r);
                _art.DrawCircle(puff, .44f * r + (layer == 0 ? 1.5f : 0f), layer == 0 ? edge : Shell);
            }
        }
        _art.DrawCircle(p, .85f * r, Ink);
        for (var i = -1; i <= 1; i += 2)
        {
            _art.DrawLine(p + new Vector2(.53f * i, -.31f) * r, p + new Vector2(.16f * i, -.05f) * r, accent, Mathf.Max(1.7f, .29f * r));
            if (heavy)
                _art.DrawLine(p + new Vector2(.4f * i, .47f) * r, p + new Vector2(0f, .26f) * r, Pearl, .14f * r);
        }
        if (heavy)
        {
            var spark = p + Vector2.Up * r * 1.5f;
            _art.DrawLine(p + Vector2.Up * r, spark, Pearl, 2.5f);
            _art.DrawLine(spark + Vector2.Left * 5f, spark + Vector2.Right * 5f, accent, 2.5f);
            _art.DrawLine(spark + Vector2.Up * 5f, spark + Vector2.Down * 5f, accent, 2.5f);
        }
    }
}
