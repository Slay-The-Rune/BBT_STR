using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using Godot;

internal static class LabProbe
{
    internal static void Run(Action<bool, string> check)
    {
        try
        {
            var floor = new bool[24, 16];
            for (int x = 0; x < 24; x++) floor[x, 12] = true;
            static CelesteEntity Entity(string name, int id, int x, int y, int width = 8) =>
                new() { Name = name, Id = id, X = x, Y = y, Width = width, Raw = new() };
            var a = new CelesteRoom
            {
                Name = "A", Width = 192, Height = 128, Solids = floor,
                Entities = [Entity("player", 1, 24, 96), Entity("spring", 2, 128, 96)], Triggers = []
            };
            var b = new CelesteRoom
            {
                Name = "B", X = 192, Width = 192, Height = 128, Solids = new bool[24, 16],
                Entities = [Entity("player", 3, 32, 80), Entity("crumbleBlock", 4, 16, 80, 32),
                    Entity("seeker", 5, 144, 24), Entity("spinner", 6, 112, 88)], Triggers = []
            };
            var maps = new CelesteMap { Rooms = [a, b], SourceName = "fixture" };
            var profile = ReferenceStudy.Measure("test", "map", b);
            check(profile.Spawn && profile.Crumbles == 1 && profile.MinCrumble == 4 && profile.Seekers == 1,
                "reference inventory separates static support, crumbles and birds");

            var small = new Course(maps, a, null, new Vector2(63, 92), null);
            var route = Planner.Search(small, 4, 1, null, true);
            check(route.Outcome == "goal" && route.Trace.Length > 0,
                "a short basic route is replayable from rest");
            var wall = new Course(maps, a, null, new Vector2(8, 115), null);
            check(Planner.Search(wall, 2, 1, null, true).Outcome == "budget",
                "search budget exhaustion does not claim success");
            var replay = Planner.Search(small, 1, 1, [new("-", 6), new("R", 42)], false);
            check(replay.Outcome == "goal" && replay.Windows.Length == 1 && replay.Perturbations.Length == 6
                && replay.Windows[0].Results[3] == "goal", "timing sweep excludes the unshifted control");
            check(replay.RestChecks.Any(x => x.Held == 60), "stable floor supports a one-second input pause");
            var spring = new Course(maps, a, new Vector2(128, 80), new Vector2(128, 50), null);
            var bounce = Planner.Search(spring, 1, 1, [new("-", 60)], false);
            check(bounce.Outcome == "goal" && bounce.Trace[^1].Springs == 1, "floor springs restore vertical motion");

            var block = b.Entities.First(e => e.Name == "crumbleBlock");
            var c = new Course(maps, b, null, new Vector2(160, 10), null);
            var wait = Planner.Search(c, 1, 1, [new("-", 6)], false);
            check(wait.RestChecks[0] is { Held: >= 20 and <= 25, Outcome: "air" },
                "crumbling ground cannot be labelled as a rest");
            using var scope = c.Enter();
            c.Reset();
            var initial = c.Save();
            Vector2 Drop()
            {
                c.Restore(initial);
                for (int i = 0; i < 32; i++) c.Step("-");
                return c.Feet;
            }
            var firstDrop = Drop();
            var firstBird = c.BirdPositions()[0];
            check(c.Drops == 1 && firstDrop.Y > block.Y && c.PlatformOffsets()[0] == -1,
                "standing on a crumble block removes its collision after the warning");
            check(Drop() == firstDrop && firstBird.SequenceEqual(c.BirdPositions()[0]) && c.Drops == 1,
                "forked bird and platform states replay without contaminating one another");
            var spinner = b.Entities.First(e => e.Name == "spinner");
            var pos = new Vector2(spinner.X, spinner.Y) * Course.Scale;
            check(c.Hazard(new Rect2(pos + Vector2.Right * 7 * Course.Scale, Vector2.One)) == "spinner",
                "spinners include the horizontal strip beyond the circular core");
        }
        finally
        {
            DanmakuCelesteRoomHost.Active = null;
            DanmakuInput.Direction = Vector2.Zero;
            DanmakuInput.Jump = DanmakuInput.Dash = DanmakuInput.Grab = false;
        }
    }
}
