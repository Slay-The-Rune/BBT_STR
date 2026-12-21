using BBT_STR.Combat;
using Godot;

internal static class TouchPadScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var pad = new DanmakuTouchPad();
        foreach (var size in new Vector2[] { new(1920, 1080), new(1080, 810), new(2400, 1080), new(680, 900) })
        {
            var area = new Rect2(new Vector2(65, 31), size);
            pad.SetArea(area);
            var layout = pad.Layout;
            var safe = area.Grow(-layout.KeyRadius * 1.16f);
            check(area.Grow(-layout.StickRadius * 1.16f).HasPoint(layout.Stick)
                && new[] { TouchKey.Z, TouchKey.X, TouchKey.C }.All(k => safe.HasPoint(layout.Center(k))
                    && layout.HitKey(layout.Center(k)) == k), $"touch controls fit inset viewport {size}");
        }

        var stick = pad.Layout.Stick;
        var radius = pad.Layout.StickRadius;
        var z = pad.Layout.Center(TouchKey.Z);
        var x = pad.Layout.Center(TouchKey.X);
        var c = pad.Layout.Center(TouchKey.C);
        check(!pad.Press(3, pad.Layout.Area.GetCenter()) && !pad.Drag(3, z) && !pad.Release(3, false),
            "touch outside the pad remains unclaimed even when dragged onto Z");
        check(pad.Press(1, stick + Vector2.Right * (radius * 0.1f)) && pad.Direction == Vector2.Zero,
            "stick dead zone prevents drift");
        pad.Press(6, stick + Vector2.Left * radius);
        pad.Drag(6, stick + Vector2.Down * radius);
        check(pad.Direction == Vector2.Zero && pad.Drag(1, stick + new Vector2(3, -3) * radius)
            && pad.Direction == new Vector2(1, -1) && pad.ThumbOffset.Length() < radius,
            "stick keeps its original finger and clamps diagonal drags outside the base");
        pad.Press(7, z);
        pad.Press(9, x);
        pad.BeginFrame();
        check(pad.IsDown(TouchKey.Z) && pad.IsDown(TouchKey.X) && !pad.IsDown(TouchKey.C)
            && pad.Direction == new Vector2(1, -1), "move, jump and grab at the same time");
        pad.Drag(7, c);
        check(pad.Held == (TouchKey.C | TouchKey.X), "sliding from jump to dash releases jump");
        pad.Press(4, c);
        pad.Release(7, true);
        pad.Drag(9, stick);
        check(pad.Held == TouchKey.C && pad.Direction == new Vector2(1, -1),
            "two fingers on C release independently and a button drag cannot take over movement");
        pad.Drag(1, stick + new Vector2(-1, 0.15f) * radius);
        check(pad.Direction == Vector2.Left && pad.Release(1, false) && pad.Direction == Vector2.Zero
            && !pad.StickDown && pad.IsDown(TouchKey.C), "lift recenters the stick without releasing dash");
        pad.Reset();
        pad.Press(7, z);
        pad.Release(7, false);
        pad.BeginFrame();
        check(pad.IsDown(TouchKey.Z), "short tap survives until the soul polls");
        pad.BeginFrame();
        pad.Press(8, c);
        pad.Release(8, true);
        check(!pad.IsDown(TouchKey.Z | TouchKey.C), "no repeat after tap or canceled press");
        pad.Press(2, stick + Vector2.Up * radius);
        pad.Press(1, x);
        pad.SetArea(new Rect2(0, 0, 960, 540));
        check(!pad.StickDown && !pad.IsDown(TouchKey.X) && !pad.Drag(2, z) && !pad.Drag(1, c),
            "resize and teardown forget all pointers including delayed drags");
    }
}
