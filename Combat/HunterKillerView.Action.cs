using BBT_STR.Combat.Celeste;
using BBT_STR.Combat.Patterns;
using Godot;

namespace BBT_STR.Combat;

internal sealed partial class HunterKillerView
{
    private void DrawAction()
    {
        if (_room < 0) return;
        var n = _action;
        for (var i = 0; i < 28; i++)
        {
            var x = (i * 97 + _room * 11) % 320 + MathF.Sin(Time * 1.5f + i) * 3;
            var y = (i * 29 + 195 - Time * (3 + i % 6)) % 192;
            var p = new Vector2(x, y);
            if (!_map.Clear(p + Origin, 2, _solid)) continue;
            n.DrawRect(new Rect2(p, Vector2.One * (i % 3 == 0 ? 1.4f : 0.8f)),
                Accent with { A = 0.23f + 0.12f * MathF.Sin(Time * 3 + i) });
        }
        foreach (var door in _map.Doors)
        {
            var other = door.Other(_room);
            if (other < 0) continue;
            var center = door.Center - Origin;
            var axis = (HunterKillerMaze.Origin(other) - Origin).Normalized();
            var side = axis.Orthogonal();
            var hot = Danger(door);
            var tint = hot ? (int)(Time * 9) % 2 == 0 ? Rust : Gold : Mint;
            if (hot)
            {
                n.DrawLine(center + side * 19 - axis * 2, center - side * 19 - axis * 2, tint, 3);
                n.DrawLine(center + side * 17 - axis * 7, center - side * 17 - axis * 7, tint with { A = 0.24f }, 8);
            }
            for (var i = 0; i < 2; i++)
            {
                var p = center - axis * (3 + 5 * i + 1.4f * Mathf.Sin(Time * 6));
                n.DrawPolyline([p - axis * 3 - side * 4, p, p - axis * 3 + side * 4], tint, hot ? 2 : 1.3f);
            }
        }
        if (_room == 1) DrawBridge(n);
        if (_room == _frame.Room)
        {
            DrawAttack(n);
            DrawHunter(n);
        }
    }

    private void DrawBridge(Node2D n)
    {
        var start = _map.Bridge.Position - Origin;
        var age = _frame.BridgeAge;
        for (var i = 0; i < _map.Bridge.Size.X / 8; i++)
        {
            var p = start + Vector2.Right * (8 * i);
            if (!_solid)
            {
                n.DrawRect(new Rect2(p + new Vector2(0, 1), new Vector2(7, 5)), Gold with { A = 0.24f }, false, 0.65f);
                var fall = (age - HunterFrame.Shake - i * 1.4f) / 14f;
                if (fall >= 1 || age < 0) continue;
                p.Y += Math.Max(0, fall) * Math.Max(0, fall) * 19;
            }
            else if (age >= 0) p.Y += MathF.Sin(i + 3 * age);
            var c = age >= 0 && _solid ? Rust : Gold;
            n.DrawRect(new Rect2(p, new Vector2(7.7f, 7)), c.Darkened(0.57f));
            n.DrawRect(new Rect2(p, new Vector2(7.7f, 1.6f)), c);
            n.DrawPolyline([p + new Vector2(2, 0), p + new Vector2(5, 3), p + new Vector2(3, 5), p + new Vector2(4, 7)], Ink, 1);
        }
    }

    private void DrawAttack(Node2D n)
    {
        var f = _frame;
        var from = f.From - Origin;
        var to = f.Aim - Origin;
        var direction = (to - from).Normalized();
        var side = direction.Orthogonal();
        var goop = _move == HunterKillerChase.Goop;
        var bite = _move == HunterKillerChase.Bite;
        var color = goop ? new Color("d6fd54") : new Color("ff684a");
        var radius = goop ? 6 : bite ? 10 : 4;
        if (f.Warning)
        {
            var locked = f.Stage == HunterStage.Locked;
            var cue = locked ? color : White;
            var gap = locked ? 1f - (float)f.Age / HunterKillerChase.LockTime(_move) : 1;
            n.DrawLine(from, to, cue with { A = locked ? 0.17f : 0.08f }, radius * 2);
            if (locked) n.DrawLine(from, to, color, 1.1f);
            else n.DrawDashedLine(from, to, White, 0.8f, 4);
            foreach (var sign in new[] { -1, 1 })
            {
                var edge = side * (sign * radius);
                n.DrawDashedLine(from + edge, to + edge, cue with { A = 0.75f }, 0.7f, 3f);
                var jaw = to + side * sign * (radius + gap * 4);
                n.DrawPolyline([jaw - direction * 9, jaw + direction * 1, jaw + direction * 4 - side * sign * 4],
                    cue, bite ? 2.8f : 1.5f);
            }
            n.DrawArc(to, 4 + gap * 6, -Mathf.Pi * 0.5f, Mathf.Pi * 1.5f, 24, cue, 0.85f);
        }
        if (f.Stage != HunterStage.Strike) return;
        var point = HunterKillerChase.Tip(f, _move) - Origin;
        var trail = point.MoveToward(from, 32);
        n.DrawLine(trail, point, color with { A = 0.35f }, radius * 1.5f);
        n.DrawLine(trail, point, White, 1.5f);
        if (goop)
        {
            n.DrawCircle(point, 6f, color);
            n.DrawCircle(point + new Vector2(-1, 1), 4, new Color("74b928"));
            n.DrawCircle(point + new Vector2(2, -2), 1.5f, White);
            for (var i = 1; i <= 3; i++)
                n.DrawCircle(point - direction * i * 4f + side * Mathf.Sin(i + Time * 27) * 2, 2.6f - i * 0.65f, color);
        }
        else if (bite)
            n.DrawCircle(point, 10f, Rust with { A = 0.55f });
        else if (direction.LengthSquared() > 0.5f)
            n.DrawColoredPolygon([point + direction * 4, point - direction * 10 + side * 4,
                point - direction * 10 - side * 4], White);
    }

    // Original chitin silhouette. The luminous dorsal plate corresponds to the stomp rectangle.
    private void DrawHunter(Node2D n)
    {
        var f = _frame;
        var stunned = f.Stage == HunterStage.Stunned;
        var locked = f.Stage is HunterStage.Locked or HunterStage.Strike;
        var center = (f.Position - Origin).Round();
        var shell = stunned ? Lavender : locked ? new Color("ff4e36") : new Color("dd5433");
        var wing = Mathf.Sin(Time * 36) * (stunned ? 0 : 3);
        var jaw = f.Stage == HunterStage.Strike ? 0 : f.Warning ? 3 : 1;
        n.DrawSetTransform(center, 0, new Vector2(_facing, stunned ? 0.75f : 1));
        n.DrawCircle(Vector2.Zero, 12, shell with { A = 0.09f });
        for (var j = 0; j < 2; j++)
        {
            var sign = j == 0 ? 1 : -1;
            var tip = new Vector2(-15, sign * (7 + wing));
            n.DrawColoredPolygon([new(-4, sign), tip, new(-10, sign)], new Color("af7297"));
            n.DrawLine(new Vector2(-6, sign * 2), tip, new Color("ffc58b"), 0.85f);
            n.DrawColoredPolygon([new(-7, 0), new(-12, sign * 2), new(-17, 0)], Rust.Darkened(0.2f));
            n.DrawPolyline([new(-3, sign * 3), new(-6, sign * 7), new(-9, sign * 7)], Rust, 1.4f);
            n.DrawPolyline([new(5, sign * 3), new(10, sign * (4 + jaw)), new(15, sign * (1 + jaw))], Gold, 2.1f);
            n.DrawLine(new Vector2(15, sign * (1 + jaw)), new Vector2(12, sign * 2), White, 1.2f);
        }
        n.DrawColoredPolygon([new(-12, 0), new(-7, -5), new(0, -7), new(6, -5), new(10, 0), new(6, 5), new(-5, 6)], Ink);
        n.DrawColoredPolygon([new(-10, -1), new(-6, -5), new(0, -6), new(7, -4), new(9, 0), new(4, 3), new(-4, 3)], shell);
        n.DrawLine(new(-5, -4), new(-3, 3), new Color("872e3c"), 2);
        n.DrawLine(new(-1, -5), new(1, 3), new Color("872e3c"), 2);
        n.DrawPolyline([new(-9, -4), new(-4, -7), new(3, -7), new(8, -4)], stunned ? Lavender : White, 1.8f);
        n.DrawRect(new Rect2(3, -3, 5, 4), Ink);
        n.DrawRect(new Rect2(4, -2, 3f, stunned ? 1 : 2), locked ? Gold : White);
        if (stunned)
        {
            for (int i = 0; i < 3; i++)
            {
                var a = i * Mathf.Tau / 3 + Time * 7;
                var p = new Vector2(Mathf.Cos(a) * 9, -14 + Mathf.Sin(a) * 3);
                n.DrawLine(p - Vector2.Right * 2, p + Vector2.Right * 2, Gold, 1.5f);
                n.DrawLine(p - Vector2.Up * 2, p + Vector2.Up * 2, Gold, 1.5f);
            }
        }
        n.DrawSetTransform(Vector2.Zero);
    }
}
