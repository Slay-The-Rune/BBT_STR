using BBT_STR.Combat;
using Godot;
using Blue = BBT_STR.Combat.DanmakuBlueSoulGameplay;

internal static class Planner
{
    internal record Sample(float X, float Y, string Keys, bool Ground, int Dashes, int Stomps, int Springs,
        int Drops, float[][] Birds, float[] Platforms);
    internal record Segment(string Keys, int Frames);
    internal record Window(int Frame, string Before, string After, string[] Results, int[] Until);
    internal record Trial(string Outcome, int Frame, float X, float Y);
    internal record Rest(int Frame, float X, float Y, string Outcome, int Held);
    internal record Result(string Outcome, int Expanded, Segment[] Inputs, Sample[] Trace, Window[] Windows,
        Trial[] Perturbations, Rest[] RestChecks, Dictionary<string, int> Rejected);

    // Empty-space distance is only a heuristic. Never declare a route from it.
    private sealed class Guide
    {
        private readonly int[,] _distance;
        private readonly int _w, _h;
        private readonly Vector2 _goal;
        internal Guide(Course course)
        {
            _w = course.Room.TileColumns;
            _h = course.Room.TileRows;
            _goal = course.Goal;
            _distance = new int[_w, _h];
            var queue = new Queue<(int X, int Y)>();
            float best = float.MaxValue;
            (int X, int Y) target = default;
            for (var y = 0; y < _h; y++)
            for (var x = 0; x < _w; x++)
            {
                var p = new Vector2(x, y) * 8 + Vector2.One * 4;
                if (course.Room.Solids[x, y] || course.Hazard(new Rect2((p - Vector2.One * 2) * Course.Scale,
                        Vector2.One * 4 * Course.Scale)) != null)
                {
                    _distance[x, y] = -1;
                    continue;
                }
                var d = p.DistanceSquaredTo(_goal);
                if (d >= best) continue;
                best = d;
                target = (x, y);
            }
            queue.Enqueue(target);
            _distance[target.X, target.Y] = 1;
            while (queue.TryDequeue(out var a))
            {
                Visit(a.X + 1, a.Y); Visit(a.X - 1, a.Y);
                Visit(a.X, a.Y + 1); Visit(a.X, a.Y - 1);
                void Visit(int x, int y)
                {
                    if (x < 0 || y < 0 || x >= _w || y >= _h || _distance[x, y] != 0) return;
                    _distance[x, y] = _distance[a.X, a.Y] + 1;
                    queue.Enqueue((x, y));
                }
            }
        }

        internal float Cost(Vector2 feet)
        {
            var p = feet - Vector2.Down * 5;
            int x = Math.Clamp((int)p.X / 8, 0, _w - 1), y = Math.Clamp((int)p.Y / 8, 0, _h - 1);
            int steps = _distance[x, y];
            return steps > 0 ? 8 * steps + 0.18f * p.DistanceTo(_goal) : p.DistanceTo(_goal) * 1.18f + 32;
        }
    }

    private record Node(Node? Parent, string Keys, int Frames, Course.Snapshot State, float Cost, int Changes);
    private static readonly string[] Moves =
        ["R","L","-","RJ","LJ","J","RUG","LUG","RX","RUX","UX","LUX","LX","RDX","LDX","DX"];

    internal static Result Search(Course c, int width, int seconds, Segment[]? script, bool basic)
    {
        using var scope = c.Enter();
        c.Reset();
        var rejects = new Dictionary<string, int>();
        if (script != null) return Replay(c, script, 0, rejects);
        var guide = new Guide(c);
        var root = new Node(null, "-", 0, c.Save(), guide.Cost(c.Feet), 0);
        var best = root;
        List<Node> beam = [root];
        int expanded = 0;
        var seen = new Dictionary<(int, int, int, int, int, bool), int>();
        const int stride = 6;
        for (int step = 0; step < seconds * 60 / stride && beam.Count > 0; step++)
        {
            var unique = new Dictionary<(int, int, int, int, int, bool), Node>();
            foreach (var node in beam)
            foreach (var keys in Moves)
            {
                if (node == root && keys.Contains('J')) continue;
                if (keys.Contains('X') && node.Keys.Contains('X')) continue;
                if (basic && keys.Contains('D')) continue;
                c.Restore(node.State);
                if (basic && keys.Contains('J') && !node.Keys.Contains('J')
                    && (!node.State.Ground || Blue.IsClimbing || Blue.IsDashAttacking || Blue.IsDashing)) continue;
                if (keys.Contains('X') && (Blue.Dashes == 0 || Blue.IsDashing)) continue;
                expanded++;
                string? outcome = null;
                int n = 0;
                while (n < stride && outcome == null) { n++; outcome = c.Step(keys); }
                if (outcome == "goal")
                {
                    var path = Segments(new(node, keys, n, c.Save(), 0, 0));
                    var replay = Replay(c, path, expanded, rejects);
                    if (replay.Outcome != "goal") throw new InvalidOperationException("Search/replay mismatch.");
                    return replay;
                }
                if (outcome != null)
                {
                    rejects[outcome] = rejects.GetValueOrDefault(outcome) + 1;
                    continue;
                }

                var p = c.Feet;
                var v = Blue.PhysicsSpeed / Course.Scale;
                int changes = node.Changes + (node.Keys == keys ? 0 : 1);
                var key = ((int)p.X / 6, (int)p.Y / 6, Math.Sign(v.X),
                    (int)Math.Round(v.Y / 65), Blue.Dashes, Blue.IsClimbing);
                float cost = guide.Cost(p) + changes * 0.9f - Blue.Dashes * 7
                    - (c.Grounded ? 6 : 0) + (v.Y > 85 ? 9 : 0);
                if (unique.TryGetValue(key, out var prev) && prev.Cost <= cost) continue;
                unique[key] = new(node, keys, n, c.Save(), cost, changes);
            }
            var ordered = unique.OrderBy(pair => pair.Value.Cost + 20 * seen.GetValueOrDefault(pair.Key)).ToList();
            beam.Clear();
            foreach (var pair in ordered)
            {
                var n = pair.Value;
                if (n.Cost < best.Cost) best = n;
                beam.Add(n);
                seen[pair.Key] = seen.GetValueOrDefault(pair.Key) + 1;
                if (beam.Count >= width) break;
            }
        }
        // Return a trace of the best prefix. A failed search is inconclusive.
        return Replay(c, Segments(best), expanded, rejects);
    }

    private static Segment[] Segments(Node node)
    {
        var path = new List<Segment>();
        for (var n = node; n.Parent != null; n = n.Parent)
        {
            if (path.Count != 0 && path[^1].Keys == n.Keys)
                path[^1] = new(n.Keys, path[^1].Frames + n.Frames);
            else path.Add(new(n.Keys, n.Frames));
        }
        path.Reverse();
        return [..path];
    }

    private static Result Replay(Course c, Segment[] script, int expanded, Dictionary<string, int> rejects)
    {
        c.Reset();
        var trace = new List<Sample>();
        var windows = new List<Window>();
        var trials = new List<Trial>();
        var starts = new List<Course.Snapshot>();
        var outcome = "budget";
        foreach (var segment in script)
        {
            starts.Add(c.Save());
            c.Restore(starts[^1]);
            for (int i = 0; i < segment.Frames; i++)
            {
                var end = c.Step(segment.Keys);
                trace.Add(new(c.Feet.X, c.Feet.Y, segment.Keys, c.Grounded, Blue.Dashes,
                    DanmakuBlueSoulSounds.Stomps, c.Springs, c.Drops, c.BirdPositions(), c.PlatformOffsets()));
                if (end == null) continue;
                outcome = end;
                break;
            }
            if (outcome != "budget") break;
        }
        if (outcome == "goal")
        {
            // Shift one boundary at a time. Preserve subsequent absolute times,
            // allow 12 extra frames of the final held input on perturbed runs.
            for (int i = 1; i < starts.Count; i++)
            {
                var results = new List<string>();
                var until = new List<int>();
                for (int delta = -3; delta <= 3; delta++)
                {
                    if (delta == 0) { results.Add("goal"); until.Add(trace.Count); continue; }
                    if (script[i - 1].Frames + delta <= 0 ||
                        (i < script.Length - 1 && script[i].Frames - delta <= 0))
                    { results.Add("skip"); until.Add(0); continue; }
                    c.Restore(starts[i - 1]);
                    string? reason = null;
                    for (int j = i - 1; j < script.Length && reason == null; j++)
                    {
                        int frames = script[j].Frames + (j == i - 1 ? delta : j == i ? -delta : 0)
                            + (j == script.Length - 1 ? 12 : 0);
                        for (int t = 0; t < frames && reason == null; t++) reason = c.Step(script[j].Keys);
                    }
                    reason ??= "short";
                    results.Add(reason);
                    until.Add(c.Frame);
                    trials.Add(new(reason, c.Frame, c.Feet.X, c.Feet.Y));
                }
                windows.Add(new(starts[i].Frame, script[i - 1].Keys, script[i].Keys, [..results], [..until]));
            }
        }
        return new(outcome, expanded, script, [..trace], [..windows], [..trials],
            CheckRests(c, trace, starts, script), rejects);
    }

    // Test the first grounded frame and every six frames on long landings.
    // Reconstruct from the last input boundary, including the bird's velocity.
    private static Rest[] CheckRests(Course c, List<Sample> trace, List<Course.Snapshot> starts, Segment[] script)
    {
        var spots = new List<Rest>();
        int segment = 0, last = -6;
        for (int i = 0; i < trace.Count - 1; i++)
        {
            if (!trace[i].Ground || (i > 0 && trace[i-1].Ground && i - last < 6)) continue;
            last = i;
            while (segment + 1 < starts.Count && starts[segment + 1].Frame <= i) segment++;
            c.Restore(starts[segment]);
            while (c.Frame <= i) c.Step(script[segment].Keys);
            int held = 0;
            string reason = "rest";
            while (held < 60)
            {
                var end = c.Step("-");
                if (end != null || !c.Grounded) { reason = end ?? "air"; break; }
                held++;
            }
            spots.Add(new(i + 1, trace[i].X, trace[i].Y, reason, held));
        }
        return [..spots];
    }
}
