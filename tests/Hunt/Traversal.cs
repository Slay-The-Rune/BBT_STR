using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using Godot;
using Blue = BBT_STR.Combat.DanmakuBlueSoulGameplay;
using Solids = BBT_STR.Combat.DanmakuParkourSolids;

internal static class Traversal
{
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
