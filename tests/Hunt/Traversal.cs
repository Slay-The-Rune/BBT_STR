using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using Godot;
using Blue = BBT_STR.Combat.DanmakuBlueSoulGameplay;
using Solids = BBT_STR.Combat.DanmakuParkourSolids;

internal static class Traversal
{
    // A jump or a delayed dash frame can move farther than the collider's width. In F
    // this used to skip the right wall completely and strand the soul outside the world.
    internal static void WallContacts(HunterKillerMaze map)
    {
        var cases = 0;
        foreach (var scale in new[] { 1f, 1.5f, 2f, 2.5f })
        {
            Solids.Clear();
            foreach (var rect in CelesteMap.MeshSolids(map.World.Solids, 8 * scale)) Solids.Add(rect);
            foreach (var (x, y, dir) in new[] { (940, 312, 1), (20, 112, -1) })
            foreach (var fps in new[] { 10, 15, 24, 30, 60, 144 })
            {
                Blue.Reset();
                Blue.SetWorldScale(scale);
                Blue.SetMaxDashes(1);
                Blue.IgnoreArenaBounds = true;
                var soul = new DanmakuSoul();
                soul.Node.Position = new Vector2(x, y) * scale;
                DanmakuInput.Grab = DanmakuInput.Jump = false;
                DanmakuInput.Direction = new Vector2(dir, 0);
                for (var tick = 0; tick < fps; tick++)
                {
                    DanmakuInput.Dash = tick == 1;
                    Blue.Tick(soul, 1d / fps);
                    var p = soul.Node.Position / scale;
                    if (Math.Abs(p.X - x) > 0.01f || Solids.IntersectsMovement(soul.Node.Position, soul.GetMovementBoundsInNode()))
                        throw new Exception($"Crossed wall from ({x},{y}) at {fps} Hz, scale {scale}, tick {tick}, ended at {p}");
                }
                cases++;
            }
            // A high-speed step must still pass through the A/B opening.
            var speed = 240f * scale;
            var left = false;
            var right = false;
            var to = Solids.ResolveX(310 * scale, 334 * scale, 128 * scale, new Rect2(-4 * scale, -11 * scale, 8 * scale, 11 * scale),
                ref speed, ref left, ref right);
            if (to != 334 * scale || left || right) throw new Exception("Internal passage was sealed");
        }
        Console.WriteLine($"PASS {cases} outer-wall dashes, both directions and open internal seams");

        // At the lip of D, a 6px crouching body fits below the overhang. Growing it to
        // 11px during a wall grab used to force the center into the left perimeter.
        foreach (var scale in new[] { 1f, 1.5f, 2f, 2.5f })
        {
            Solids.Clear();
            foreach (var rect in CelesteMap.MeshSolids(map.World.Solids, 8 * scale)) Solids.Add(rect);
            Blue.Reset();
            Blue.SetWorldScale(scale);
            Blue.IgnoreArenaBounds = true;
            var soul = new DanmakuSoul();
            soul.Node.Position = new Vector2(44.02336f, 230.19879f) * scale;
            soul.SetPhysicsDucking(true);
            DanmakuInput.Direction = Vector2.Up;
            DanmakuInput.Grab = true;
            DanmakuInput.Dash = DanmakuInput.Jump = false;
            Blue.Tick(soul, 1d / 60);
            if (Solids.IntersectsMovement(soul.Node.Position, soul.GetMovementBoundsInNode())
                || soul.Node.Position.X < 44f * scale || soul.GetMovementBoundsInNode().Size.Y > 6.1f * scale)
                throw new Exception("A low overhang forced the heart through the wall");
            DanmakuInput.Grab = false;
            DanmakuInput.Direction = Vector2.Zero;
            for (var tick = 0; tick < 30; tick++) Blue.Tick(soul, 1d / 60);
            if (soul.GetMovementBoundsInNode().Size.Y < 10f * scale) throw new Exception("Crouch did not release");
        }
        Console.WriteLine("PASS a low ceiling defers standing until the full heart fits");

        Solids.Clear();
        foreach (var rect in CelesteMap.MeshSolids(map.World.Solids, 8)) Solids.Add(rect);
        foreach (var e in map.World.Entities.Where(e => e.Name == "jumpThru"))
            Solids.AddJumpThru(new Rect2(e.X, e.Y, e.Width, 8));
        var standing = new Rect2(-4, -11, 8, 11);
        foreach (var x in new[] { 766f, 774f })
        {
            var speed = 1f;
            var floor = false;
            var roof = false;
            var y = Solids.ResolveY(75, 75.1f, x, standing, ref speed, ref floor, ref roof);
            if (Solids.IntersectsMovement(new Vector2(x, y), standing) || floor != (x == 774))
                throw new Exception($"Jump-through snap under the C overhang at {x}");
        }
        Console.WriteLine("PASS a one-way landing under the C overhang checks headroom");
    }

    // Each replay starts at the real A spawn. No teleport, room reset, dash or wall grab.
    // RJ25/30 means hold right for 25 ticks, jump for 0.23s and advance 30 ticks in total.
    private const string Tour = "ABCFEDADEBEFCBA";
    internal static void Run(HunterKillerMaze map)
    {
        Replay(map, 30, false,
        [
            "Rw25/30 RJ25/30 RJ25/30 RJ25/30", // A->B
            "RJ25/30 RJ25/30 RJ25/30 RJ25/30", // B->C
            "Rw25/56", // C->F
            "Lw25/35 LJ14/19", // F->E
            "Lw10/15 Lw25/30 LJ14/20 LJ25/31 LJ25/28 LJ25/30 LJ3/21", // E->D
            "LJ25/49 LJ10/16 LJ25/32 LJ7/16 RJ0/32", // D->A
            "RJ7/39", // A->D
            "RJ25/31 RJ25/40 RJ19/24", // D->E
            "RJ14/17 RJ0/16 RJ25/34 RJ14/20 RJ0/32", // E->B
            "RJ10/49", // B->E
            "Rw25/30 RJ10/18 RJ25/30", // E->F
            "RJ10/17 RJ3/18 LJ3/16 RJ3/16 RJ0/29", // F->C
            "LJ7/16 LJ25/30 LJ3/21", // C->B
            "Lw7/14 LJ25/31 LJ25/30 LJ14/20 LJ25/30 LJ3/21", // B->A
        ]);
        Replay(map, 60, true,
        [
            "Rw50/58 RJ50/58 RJ50/58 RJ50/58", // A->B
            "RJ50/58 RJ50/58 RJ38/46 RJ50/58 RJ6/38", // B->C
            "RJ50/110", // C->F
            "Lw50/67 LJ29/37", // F->E
            "Lw13/21 Lw6/14 Lw50/58 LJ20/32 LJ50/59 LJ29/38 LJ29/33 LJ50/58 LJ6/38", // E->D
            "LJ50/98 LJ20/28 LJ50/61 LJ13/28 RJ0/61", // D->A
            "RJ13/74", // A->D
            "RJ50/59 RJ50/77 RJ38/46", // D->E
            "RJ29/32 RJ0/28 RJ50/65 RJ29/37 RJ0/61", // E->B
            "RJ20/95", // B->E
            "Rw50/58 RJ20/32 RJ50/58", // E->F
            "RJ20/30 RJ6/32 LJ6/28 RJ6/28 RJ0/61", // F->C
            "LJ6/32 RJ0/28 LJ50/58 LJ6/38", // C->B
            "Lw13/25 LJ50/60 LJ50/58 LJ29/38 LJ50/58 LJ6/38", // B->A
        ]);
    }

    private static void Replay(HunterKillerMaze map, int fps, bool bridge, string[] legs)
    {
        const float scale = 2.5f;
        var room = map.World;
        var dt = 1f / fps;
        var springs = new List<Rect2>();
        Solids.Clear();
        foreach (var rect in CelesteMap.MeshSolids(room.Solids, 8 * scale)) Solids.Add(rect);
        foreach (var e in room.Entities)
        {
            var point = new Vector2(e.X, e.Y) * scale;
            if (e.Name == "jumpThru") Solids.AddJumpThru(new Rect2(point, new Vector2(e.Width, 8) * scale));
            if (e.Name == "spring") springs.Add(new Rect2(point - new Vector2(8, 6) * scale, new Vector2(16, 6) * scale));
            if (bridge && e.Name == "crumbleBlock")
                Solids.SetDynamic(e.Id, new Rect2(point, new Vector2(e.Width, 8) * scale));
        }
        Blue.Reset();
        Blue.SetWorldScale(scale);
        Blue.SetMaxDashes(1);
        Blue.IgnoreArenaBounds = true;
        DanmakuInput.Dash = DanmakuInput.Grab = false;
        var soul = new DanmakuSoul();
        soul.Node.Position = (map.Spawn + Vector2.Down * 5.5f) * scale;
        var springLock = 0f;
        void Advance(int dir, bool jump)
        {
            DanmakuInput.Direction = new Vector2(dir, 0);
            DanmakuInput.Jump = jump;
            Blue.Tick(soul, dt);
            var body = soul.GetMovementBoundsInNode();
            var pos = soul.Node.Position;
            if (Solids.IntersectsMovement(pos, body)) throw new Exception("Entered a wall.");
            springLock -= dt;
            if (springLock > 0 || Blue.PhysicsSpeed.Y < 0) return;
            foreach (var spring in springs)
            {
                if (!spring.Intersects(new Rect2(pos + body.Position, body.Size), includeBorders: true)) continue;
                soul.Node.Position = new Vector2(pos.X, spring.Position.Y);
                Blue.SuperBounce();
                springLock = 0.12f;
                break;
            }
        }
        for (int n = 0; n < 3; n++) Advance(0, false);
        for (int i = 0; i < legs.Length; i++)
        {
            foreach (var action in legs[i].Split(' '))
            {
                var ticks = action[2..].Split('/');
                var hold = int.Parse(ticks[0]);
                var duration = int.Parse(ticks[1]);
                for (int n = 0; n < duration; n++)
                    Advance(n < hold ? (action[0] == 'L' ? -1 : 1) : 0, action[1] == 'J' && n < fps * 0.23f);
            }
            var center = soul.Node.Position / scale - Vector2.Down * 5.5f;
            if (HunterKillerMaze.Room(center) != Tour[i + 1] - 'A')
                throw new Exception($"Missed {Tour[i]} to {Tour[i + 1]} at {fps} Hz, ended at {center}");
        }
        Console.WriteLine($"PASS {Tour} in one continuous {fps} Hz replay, bridge present = {bridge}");
    }
}
