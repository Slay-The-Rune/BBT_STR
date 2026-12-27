using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using Godot;
using Blue = BBT_STR.Combat.DanmakuBlueSoulGameplay;
using Solids = BBT_STR.Combat.DanmakuParkourSolids;

internal static class CelesteTimingProbe
{
    internal static void Run(Action<bool, string> check)
    {
        using var scope = new SoulSimulation().Enter();
        foreach (int fps in new[] { 30, 60, 100, 144 })
        {
            float dt = 1f / fps;
            var eggs = new EggCollectionClock[4];
            var paid = new List<float>();
            for (int i = 1; i <= 2 * fps && paid.Count < 4; i++)
            {
                int first = paid.Count;
                for (int j = first; j < eggs.Length; j++)
                    if (eggs[j].Advance(dt, j == first, true)) paid.Add(i * dt);
            }
            check(paid.Count == 4 && Math.Abs(paid[0] - 0.45f) <= dt + 0.001f
                && paid.Zip(paid.Skip(1), (a, b) => b - a).All(t => Math.Abs(t - 0.3f) <= dt + 0.001f),
                $"egg delay, single reward and follower spacing at {fps} Hz");
            var delayed = new EggCollectionClock();
            bool early = false;
            for (int i = 0; i < fps; i++) early |= delayed.Advance(dt, true, false);
            for (int i = 0; i < fps / 10; i++) early |= delayed.Advance(dt, true, true);
            early |= delayed.Advance(dt, true, false);
            for (int i = 0; i < fps / 10; i++) early |= delayed.Advance(dt, true, true);
            bool settled = false;
            for (int i = 0; i < fps / 10; i++) settled |= delayed.Advance(dt, true, true);
            check(!early && settled, $"unsafe ground clears partial credit at {fps} Hz");
        }

        Blue.Reset();
        Blue.SetWorldScale(1f);
        Solids.Clear();
        var runner = new DanmakuSoul();
        Blue.IgnoreArenaBounds = true;
        Solids.Add(new Rect2(-20, 50, 80, 16));
        runner.SetMovementFeet(new(8, 50));
        Blue.PhysicsSpeed = new(0, -23);
        Blue.Tick(runner, 0.01);
        check(Blue.PhysicsSpeed.Y < 0, "subpixel step still ascending");
        Blue.Tick(runner, 0.01);
        check(Blue.PhysicsSpeed.Y > -14, "nearby floor cannot freeze upward velocity");
        Solids.Clear();
        Blue.PhysicsSpeed = Vector2.Zero;
        var block = new FallingPlatform();
        var box = new Rect2(0, 80, 16, 16);
        Solids.Add(new Rect2(-20, 200, 80, 16));
        runner.SetMovementFeet(new(8, 80));
        void Step()
        {
            float delta = block.Advance(9, box, true, runner, 1, 1f / 60);
            box.Position += Vector2.Down * delta;
            Solids.SetDynamic(9, box);
        }
        for (int i = 0; i < 36; i++) Step();
        check(block.Shaking && box.Position.Y == 80, "falling block waits for a standing player");
        for (int i = 0; i < 20; i++) Step();
        check(block.Speed == 160 && box.Position.Y > 80 && runner.Node.Position.Y == box.Position.Y,
            "falling block carries its rider and caps speed at 160");
        for (int i = 0; i < 60; i++) Step();
        check(block.Safe && Math.Abs(box.End.Y - 200) < 0.001f, "landed block is safe after its final shake");
        Solids.Clear();
        var spike = new CelesteSpike(new Rect2(20, 20, 3, 8), DanmakuCelesteSpikeDir.Left);
        Solids.RegisterSpike(spike);
        check(spike.FacesMotion(Vector2.Right, 28) && !spike.FacesMotion(Vector2.Left, 28)
            && Solids.SpikesBeside(new Rect2(8, 20, 8, 11), 1, 5), "side spikes block extended wall jumps only on their active face");
        Solids.AddJumpThru(new Rect2(0, 50, 16, 8));
        check(Solids.JumpThruNudge(new Rect2(4, 45, 8, 11), 6) == 6
            && Solids.JumpThruNudge(new Rect2(4, 46, 8, 11), 6) == 0, "six-pixel horizontal dash assist");
        Solids.Clear();
        Blue.SeekerPointBounce(Vector2.Zero, Vector2.Right);
        check(Blue.PhysicsSpeed.IsEqualApprox(new(330, -44)), "stunned bird sends lateral contact upward");
        Blue.SeekerPointBounce(Vector2.Zero, Vector2.Up);
        check(Blue.PhysicsSpeed.IsEqualApprox(new(-100, -220)), "vertical contact kicks against facing");
        foreach (bool red in new[] { false, true })
        {
            Blue.Reset();
            Blue.SetWorldScale(1f);
            Blue.IgnoreArenaBounds = true;
            DanmakuInput.Direction = Vector2.Right;
            DanmakuInput.Jump = DanmakuInput.Grab = DanmakuInput.Dash = false;
            runner.SetMovementFeet(new(20, 50));
            Blue.EnterBooster(new(26, 48), red);
            for (int i = 0; i < 14; i++) Blue.Tick(runner, 1d / 60);
            check(Blue.InBooster && Blue.PhysicsSpeed == Vector2.Zero, "booster holds before quarter second release");
            for (int i = 0; i < 24; i++) Blue.Tick(runner, 1d / 60);
            check(Blue.IsDashing == red && (!red || Blue.PhysicsSpeed.X == 240) && Blue.Dashes == 2,
                "red flight persists, green flight ends, both preserve the refill");
        }
        DanmakuInput.Direction = Vector2.Zero;
    }
}
