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
        foreach (float h in new[] { 64f, 213.6f, 336f, 720f })
        {
            float gap = UnderdocksFlow.Surface(36, h, 1, .2f);
            check(gap > 0 && gap < .2f * h && UnderdocksFlow.Drag(new(36, h / 2), h, 1, .2f) == .8f
                && UnderdocksFlow.Drag(new(36, 0), h, 1, .2f) > .9f, $"shallow air gap and water drag at height {h}");
        }
    }
}
