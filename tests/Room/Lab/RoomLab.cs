using System.Globalization;
using System.Reflection;
using System.Text.Json;
using BBT_STR.Combat;
using BBT_STR.Combat.Celeste;
using Godot;

internal static class RoomLab
{
    internal static CelesteMap Read(Stream stream, string name) =>
        CelesteMap.FromRoot(CelesteBinaryPacker.Read(stream), name);

    private static Vector2? Point(string? value)
    {
        if (value == null) return null;
        if (value.Split(',') is [var x, var y])
        {
            var p = new Vector2(float.Parse(x, CultureInfo.InvariantCulture), float.Parse(y, CultureInfo.InvariantCulture));
            if (p.IsFinite()) return p;
        }
        throw new ArgumentException("Expected x,y in local pixels");
    }

    private static Planner.Segment[] Parse(string input)
    {
        var segments = input.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            if (part.Split(':') is not [var keys, var size] || !int.TryParse(size, out var frames) ||
                frames is < 1 or > 3600 || keys.Length == 0 || !keys.All(k => "LRUDJXG-".Contains(k)) ||
                (keys.Length > 1 && keys.Contains('-')) || keys.Contains('L') && keys.Contains('R') ||
                keys.Contains('U') && keys.Contains('D')) throw new ArgumentException("Invalid input: " + part);
            return new Planner.Segment(keys, frames);
        }).ToArray();
        if (segments.Length == 0 || segments.Sum(s => s.Frames) > 3600)
            throw new ArgumentException("Use 1..3600 frames.");
        return segments;
    }

    internal static int Run(string[] args)
    {
        try
        {
            var opts = new Dictionary<string, string>();
            for (int i = 0; i < args.Length; i += 2)
            {
                if (args[i] is not ("--out" or "--map" or "--room" or "--goal" or "--start" or "--to" or
                    "--width" or "--seconds" or "--input" or "--base" or "--jam" or "--mode") || i + 1 == args.Length)
                    throw new ArgumentException("Unknown option or missing value: " + args[i]);
                opts.Add(args[i], args[i + 1]);
            }
            string? Opt(string k) => opts.GetValueOrDefault("--" + k);
            var output = Opt("out") ?? throw new ArgumentException("Pass --out OUTPUT_DIRECTORY");
            int width = int.Parse(Opt("width") ?? "24"), seconds = int.Parse(Opt("seconds") ?? "10");
            if (width is < 1 or > 500 || seconds is < 1 or > 60) throw new ArgumentException("Invalid search limits.");
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = Opt("map") is { } path ? File.OpenRead(path) : assembly.GetManifestResourceStream("A.bin")!;
            var map = Read(stream, Path.GetFileName(Opt("map") ?? "A.bin"));
            var rooms = Opt("room") is { } name ? new[] { map.FindRoom(name) ??
                throw new ArgumentException("Unknown room " + name) } : map.Rooms.ToArray();
            if (rooms.Length != 1 && new[] { "start", "goal", "to", "input" }.Any(k => Opt(k) != null))
                throw new ArgumentException("Select one --room when specifying a route.");
            if (Opt("goal") != null && Opt("to") != null) throw new ArgumentException("Use one of --goal or --to.");
            var data = new List<object>();
            string mode = Opt("mode") ?? "both";
            if (mode is not ("basic" or "free" or "both")) throw new ArgumentException("Expected basic/free/both");
            var script = Opt("input") is { } text ? Parse(text) : null;
            if (script != null) mode = "script";
            var reference = ReferenceStudy.Scan(Opt("base"), Opt("jam"));
            foreach (var room in rooms)
            {
                var c = new Course(map, room, Point(Opt("start")), Point(Opt("goal")), Opt("to"));
                var runs = new Dictionary<string, Planner.Result>();
                foreach (string profile in mode == "both" ? new[] { "basic", "free" } : new[] { mode })
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var result = Planner.Search(c, width, seconds, script, profile == "basic");
                    runs.Add(profile, result);
                    var trials = result.Perturbations;
                    Console.WriteLine($"{room.Name} {profile} {result.Outcome} {result.Trace.Length}f " +
                        $"{trials.Count(t => t.Outcome == "goal")}/{trials.Length} {result.Expanded} branches " +
                        $"{watch.Elapsed.TotalSeconds:F2}s  " +
                        string.Join(' ', result.Inputs.Select(s => $"{s.Keys}:{s.Frames}")));
                }
                data.Add(new
                {
                    room.Name, room.Width, room.Height, c.Omitted, Runs = runs,
                    Profile = ReferenceStudy.Measure("目标", map.SourceName, room),
                    Start = new[] { c.Start.X, c.Start.Y }, Goal = new[] { c.Goal.X, c.Goal.Y },
                    EggFields = room.EggBlockFields.Select(r => new[] { r.Position.X, r.Position.Y, r.Size.X, r.Size.Y }),
                    Terrain = CelesteMap.MeshSolids(room.Solids, 8)
                        .Select(r => new[] { r.Position.X, r.Position.Y, r.Size.X, r.Size.Y }),
                    Entities = room.Entities.Concat(room.Triggers).Select(e => new { e.Name, e.X, e.Y, e.Width, e.Height })
                });
            }
            var json = JsonSerializer.Serialize(new { map.SourceName, Width = width, Seconds = seconds,
                Rooms = data, Reference = reference });
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "report.json"), json);
            using var template = new StreamReader(assembly.GetManifestResourceStream("RoomLab.html")!);
            File.WriteAllText(Path.Combine(output, "index.html"), template.ReadToEnd().Replace("/*DATA*/", json));
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
        finally { DanmakuCelesteRoomHost.Active = null; }
    }
}
