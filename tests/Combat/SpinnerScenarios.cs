using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using Godot;

internal static class SpinnerScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var box = SpinnerPath.Frame - Vector2.One * 24;
        var slam = SpinnerPath.First(box, 112, false);
        check(slam.At(.5f).Y == 112 && slam.At(1).IsEqualApprox(slam.End)
            && SpinnerPath.Wall(box, slam) == new Vector2(0, 112), "lock Y and strike the left inner wall");
        float released = SpinnerPath.SprayStart / 15;
        check(slam.Rebound(0) == slam.End && slam.Rebound(released).X > SpinnerPath.Radius * 2 &&
            slam.Rebound(released).X < box.X * .33f && slam.Rebound(released).Y == 112,
            "oil starts on the rebound with enough room to turn");
        check(slam.Rebound(.2f).X - slam.Rebound(.1f).X < slam.Rebound(.1f).X - slam.End.X &&
            SpinnerPath.First(box, 112, true).Rebound(.1f).X > slam.Rebound(.1f).X,
            "water damps recoil and preserves relative impact speeds");
        var random = new Random(341);
        for (int i = 0; i < 3000; i++)
        {
            var run = SpinnerPath.First(box, random.Next((int)box.Y), true);
            for (int k = 0; k < 2; k++)
            {
                var target = i % 11 == 0 ? run.End : new Vector2(random.Next((int)box.X), random.Next((int)box.Y));
                var next = SpinnerPath.Next(box, run.End, target);
                var contact = SpinnerPath.Wall(box, next);
                if (next.Start != run.End || next.Start.DistanceTo(next.End) < 1 || !next.End.IsFinite()
                    || !Mathf.IsEqualApprox(next.End.DistanceTo(contact), SpinnerPath.Radius)
                    || !new Rect2(Vector2.Zero, box).Grow(.1f - SpinnerPath.Radius).HasPoint(next.End))
                    throw new Exception($"rage {i}/{k}: {next.Start} to {next.End}, target {target}, wall {contact}");
                run = next;
            }
        }
        check(true, "3,000 rage chains leave from the last impact, including wall and corner aims");
        foreach (var inward in new[] { Vector2.Up, Vector2.Down, Vector2.Right, Vector2.Left })
        {
            Vector2 wall = box / 2 - inward * box / 2;
            Vector2 tangent = inward.Orthogonal();
            var wet = SpinnerPath.InkContact(box, 10, wall + inward * 16, wall + inward * 4 + tangent * 8);
            check(wet is { } hit && hit.Inward == inward && hit.Fraction == .5f &&
                hit.Point == wall + tangent * 4 && tangent.Rotated(MathF.PI / 2).IsEqualApprox(inward),
                $"ink flattens on contact and spreads into the arena, normal {inward}");
        }
        check(SpinnerPath.InkContact(box, 4, new(24, 16), new(0, -8)) is { } corner &&
            corner.Inward == Vector2.Down && corner.Point == new Vector2(12, 0),
            "a fast oil drop crossing a corner splashes on the first wall");
        check(SpinnerPath.InkContact(box, 4, new(10, 5), new(10, 21)) == null,
            "an oil drop leaving a wall does not splash on empty water");
        foreach (float h in new[] { 64f, 213.6f, 336f, 720f })
        {
            float gap = UnderdocksFlow.Surface(36, h, 1, .2f);
            check(gap > 0 && gap < .2f * h && UnderdocksFlow.Drag(new(36, h / 2), h, 1, .2f) == .8f
                && UnderdocksFlow.Drag(new(36, 0), h, 1, .2f) > .9f, $"shallow air gap and water drag at height {h}");
        }
    }
}
