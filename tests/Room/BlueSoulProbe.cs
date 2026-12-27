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
            // Fractional gaps on A's long wall must not look like real ledges.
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
        TestRepeatedClimbJump(check);
        TestMovementFx(check);
        TestDashWalls(check);
    }

    private static void TestRepeatedClimbJump(Action<bool, string> check)
    {
        using var scope = new SoulSimulation().Enter();
        int cases = 0;
        foreach (int dir in new[] { 1, -1 })
        foreach (int fps in new[] { 60, 30, 100, 144 })
        foreach (float scale in new[] { 1f, 1.65f, 2.5f })
        foreach (float gap in new[] { 0f, 0.4f, 1.55f })
        foreach (bool toward in new[] { false, true })
        {
            DanmakuInput.Jump = false;
            var soul = Start(scale, fps, dir, gap, 0);
            DanmakuInput.Direction = new Vector2(toward ? dir : 0, -1);
            Blue.Tick(soul, 1d / fps);
            for (int jump = 1; jump <= 4; jump++)
            {
                for (int frame = 0; frame < fps / 6; frame++)
                {
                    DanmakuInput.Jump = frame < fps / 6 - 1;
                    Blue.Tick(soul, 1d / fps);
                }
                float x = soul.Node.Position.X / scale;
                if (DanmakuBlueSoulMovementFx.GripBursts != jump || Math.Abs(x - (216 - dir * 4)) > 1.001f
                    || Blue.PhysicsSpeed.Y >= 0)
                    throw new InvalidOperationException($"Climb jump #{jump} dir={dir} fps={fps} scale={scale} gap={gap} toward={toward} x={x} speed={Blue.PhysicsSpeed / scale}");
            }
            cases++;
        }
        check(cases == 144, "four successive climb jumps while rising, with and without wall input (144 cases)");
        foreach (int dir in new[] { -1, 1 })
        {
            var soul = Start(1, 60, dir, 0, 0);
            DanmakuInput.Direction = Vector2.Up;
            Blue.Tick(soul, 1d / 60);
            DanmakuInput.Jump = true;
            Blue.Tick(soul, 1d / 60);
            check(Blue.PhysicsSpeed.IsEqualApprox(new(0, -105)), "vertical grip jump has no outward bias");
            DanmakuInput.Jump = false;
            DanmakuInput.Direction = new(-dir, 0);
            Blue.Tick(soul, 1d / 60);
            check(Blue.PhysicsSpeed.X * -dir > 100, "deliberate reversal inside boost window kicks away");
            soul = Start(1, 60, dir, 0, 0);
            DanmakuInput.Direction = Vector2.Up;
            DanmakuInput.Grab = false;
            Blue.PhysicsSpeed = Vector2.Up * 40;
            DanmakuInput.Jump = true;
            Blue.Tick(soul, 1d / 60);
            check(Blue.PhysicsSpeed.X == -dir * 130 && DanmakuBlueSoulMovementFx.GripBursts == 0,
                "releasing grab still allows neutral wall jumps");
            DanmakuInput.Jump = false;
        }
        DanmakuInput.Jump = false;
        DanmakuInput.Direction = Vector2.Zero;
        DanmakuInput.Grab = false;
    }

    private static void TestMovementFx(Action<bool, string> check)
    {
        using var scope = new SoulSimulation().Enter();
        foreach (int dir in new[] { -1, 1 })
        {
            var soul = Start(2.5f, 60, dir, 0.4f, 0);
            for (int i = 0; i < 12; i++) Blue.Tick(soul, 1d / 60);
            check(Blue.IsClimbing && DanmakuBlueSoulMovementFx.SweatTicks > 0, "active climb produces sweat");
            DanmakuInput.Jump = true;
            Blue.Tick(soul, 1d / 60);
            check(DanmakuBlueSoulMovementFx.GripBursts == 1 && DanmakuBlueSoulMovementFx.Dust == 1,
                "grip jump releases sweat and wall dust once");
            DanmakuInput.Jump = false;
        }
        Blue.Reset();
        Solids.Clear();
        DanmakuInput.Grab = false;
        DanmakuInput.Direction = Vector2.Zero;
        Blue.IgnoreArenaBounds = true;
        var runner = new DanmakuSoul();
        Solids.Add(new Rect2(-20, 0, 40, 80));
        for (int i = 0; i < 3; i++) Blue.Tick(runner, 1d / 60);
        DanmakuInput.Jump = true;
        for (int i = 0; i < 12; i++) Blue.Tick(runner, 1d / 60);
        check(DanmakuBlueSoulMovementFx.Dust == 1 && DanmakuBlueSoulMovementFx.GripBursts == 0,
            "held ground jump emits a single dust burst without sweat");
        DanmakuInput.Jump = false;
    }

    private static void TestDashWalls(Action<bool, string> check)
    {
        using var scope = new SoulSimulation().Enter();
        int cases = 0;
        foreach (float scale in new[] { 1f, 2f, 2.5f })
        foreach (int fps in new[] { 30, 60, 120, 144 })
        foreach (var direction in new[] { Vector2.Right, Vector2.Left, Vector2.Up, Vector2.Down })
        foreach (bool dash in new[] { true, false })
        {
            Blue.Reset();
            Blue.IgnoreArenaBounds = true;
            Blue.SetWorldScale(scale);
            Blue.SetMaxDashes(1);
            Solids.Clear();
            Solids.SetDashWall(240, new Rect2(600 * scale, 136 * scale, 24 * scale, 32 * scale));
            var soul = new DanmakuSoul();
            soul.SetMovementFeet((direction.X == 0 ? new Vector2(612, direction.Y < 0 ? 190 : 124)
                : new Vector2(direction.X > 0 ? 576 : 648, 151)) * scale);
            DanmakuInput.Direction = direction;
            DanmakuInput.Jump = DanmakuInput.Dash = false;
            Blue.Tick(soul, 1d / fps);
            DanmakuInput.Dash = dash;
            bool broke = false;
            for (int i = 0; i < fps / 2; i++)
            {
                Blue.Tick(soul, 1d / fps);
                if (!Solids.TakeDashImpact(out var id)) continue;
                if (id != 240 || broke || Blue.Dashes != 1 || Blue.IsDashing ||
                    Blue.PhysicsSpeed.Y >= 0 || direction.X * Blue.PhysicsSpeed.X > 0)
                    throw new InvalidOperationException("Bad dash wall rebound or duplicate hit");
                broke = true;
            }
            if (broke != dash || Solids.TryGetDynamic(240, out _) == dash)
                throw new InvalidOperationException($"Wall mismatch scale={scale} fps={fps} dir={direction} dash={dash}");
            cases++;
        }
        check(cases == 96, "dash-only contact, recoil and removal on four faces at 3 scales and 4 frame rates");
        Solids.SetDashWall(10, new Rect2(80, 0, 8, 24));
        check(!Solids.TryDashImpact(new Rect2(72, 0, 8, 11), Vector2.Left)
            && !Solids.TryDashImpact(new Rect2(72, 24, 8, 11), Vector2.Right),
            "moving away and corner-only contact cannot break a wall");
        Solids.Clear();
        DanmakuInput.Direction = Vector2.Zero;
        DanmakuInput.Dash = false;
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
