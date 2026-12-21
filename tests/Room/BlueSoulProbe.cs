using BBT_STR.Combat;
using Godot;
using Blue = BBT_STR.Combat.DanmakuBlueSoulGameplay;
using Solids = BBT_STR.Combat.DanmakuParkourSolids;

internal static class BlueSoulProbe
{
    internal static void Run(Action<bool, string> check)
    {
        var cases = 0;
        var bad = 0;
        foreach (var fps in new[] { 30, 60, 100, 144 })
        foreach (var scale in new[] { 1f, 2f, 2.5f })
        foreach (var dir in new[] { 1, -1 })
        foreach (var gap in new[] { 0f, 0.01f, 0.4f, 0.99f })
        {
            // As on the long wall in A, grip without snapping the center into contact.
            var soul = Start(scale, fps, dir, gap, 0);
            var climbed = false;
            for (var t = 0; t < fps * 4; t++)
            {
                Blue.Tick(soul, 1d / fps);
                if (Blue.IsClimbing && soul.Node.Position.Y < 200 * scale)
                    climbed = true;
            }
            if (!climbed || DanmakuBlueSoulSounds.Jumps != 0 || Blue.IsClimbing || Blue.PhysicsSpeed.Y <= 0)
                bad++;
            cases++;
        }
        check(bad == 0, $"gripping a flat wall never auto-hops and runs out of stamina ({bad}/{cases} failed)");

        foreach (var dir in new[] { 1, -1 })
        {
            var soul = Start(2.5f, 60, dir, 0.4f, 192);
            for (var t = 0; t < 120; t++)
                Blue.Tick(soul, 1d / 60);
            var feet = soul.Node.Position / Blue.WorldScale;
            check(DanmakuBlueSoulSounds.Jumps == 1 && Math.Abs(feet.Y - 192) < 1
                && (feet.X - 216) * dir > 0, $"mantle once at a real ledge, side {dir}, feet {feet}");
        }
        Blue.Reset();
        Solids.Clear();
        DanmakuInput.Direction = Vector2.Zero;
        DanmakuInput.Grab = false;
    }

    private static DanmakuSoul Start(float scale, int fps, int dir, float gap, int top)
    {
        Solids.Clear();
        Blue.Reset();
        Blue.SetWorldScale(scale);
        Blue.IgnoreArenaBounds = true;
        var soul = new DanmakuSoul();
        DanmakuInput.Grab = false;
        DanmakuInput.Direction = new Vector2(dir, 0);
        Blue.Tick(soul, 1d / fps);
        Blue.PhysicsSpeed = Vector2.Zero;
        Solids.Add(new Rect2((dir > 0 ? 216 : 160) * scale, top * scale, 56 * scale, 600 * scale));
        soul.Node.Position = new Vector2(216 - dir * (4 + gap), 248) * scale;
        DanmakuBlueSoulSounds.Jumps = 0;
        DanmakuInput.Direction = new Vector2(dir, -1);
        DanmakuInput.Grab = true;
        return soul;
    }
}
