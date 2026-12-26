using BBT_STR.Combat.Celeste;
using System.IO.Compression;

// Store aggregate features only. No tile strings, scripts, artwork or entity
// positions from the reference games go into the report.
internal static class ReferenceStudy
{
    internal record Profile(string Group, string Map, string Room, bool Spawn, int Columns, int Rows,
        int Wide, int Narrow, int Longest, int NearestWide, int Berries, int Springs, int Refills,
        int Crumbles, int MinCrumble, int Seekers, int Spikes, int Spinners, int SingleWay,
        int CustomTypes, string[] Mechanics);

    internal static Profile Measure(string group, string map, CelesteRoom room)
    {
        int Count(string name) => room.Entities.Count(e => e.Name == name);
        var spinners = room.Entities.Where(e => e.Name.Contains("spinner", StringComparison.OrdinalIgnoreCase)).ToList();
        var spikes = room.Entities.Where(e => e.Name.Contains("spikes", StringComparison.OrdinalIgnoreCase)).ToList();
        var top = spikes.Where(e => e.Name.EndsWith("Up", StringComparison.OrdinalIgnoreCase)).ToList();
        var spawn = room.FirstPlayer();
        int w = room.TileColumns, h = room.TileRows, longest = 0, narrow = 0, wide = 0, nearest = int.MaxValue;
        // Two tiles of headroom. Exclude top spikes and nearby spinner centres.
        // Never treat this static screen as evidence that a ledge can be reached.
        for (int y = 2; y < h; y++)
        {
            int run = 0;
            for (int x = 0; x <= w; x++)
            {
                int px = x * 8 + 4, py = y * 8;
                if (x < w && room.Solids[x, y] && !room.Solids[x, y - 1] && !room.Solids[x, y - 2] &&
                    !top.Any(e => e.Y == py && px >= e.X && px < e.X + Math.Max(8, e.Width)) &&
                    !spinners.Any(e => Math.Abs(e.X - px) < 11 && e.Y > py - 17 && e.Y < py + 4))
                { run++; continue; }
                if (run == 0) continue;
                if (run >= 4)
                {
                    wide++;
                    if (spawn != null)
                    {
                        float dx = Math.Clamp(spawn.X, 8 * (x - run), 8 * x) - spawn.X;
                        float dy = py - spawn.Y;
                        nearest = Math.Min(nearest, (int)Math.Round(Math.Sqrt(dx * dx + dy * dy) / 8));
                    }
                }
                if (run <= 2) narrow++;
                longest = Math.Max(longest, run);
                run = 0;
            }
        }
        var crumbles = room.Entities.Where(e => e.Name == "crumbleBlock").ToArray();
        int berries = Count("strawberry"), springs = Count("spring") + Count("wallSpringLeft") + Count("wallSpringRight");
        int refills = Count("refill"), birds = Count("seeker"), oneWay = Count("jumpThru");
        var types = room.Entities.Select(e => e.Name).Distinct().ToList();
        var tags = new List<string>();
        void Tag(bool yes, string label) { if (yes) tags.Add(label); }
        Tag(birds > 0, "追鸟");
        Tag(types.Any(n => n.Contains("CustomSeeker") && !n.Contains("Barrier")), "自定义鸟");
        Tag(springs > 0, "弹簧");
        Tag(crumbles.Length > 0, "碎台");
        Tag(berries > 0, "草莓");
        Tag(room.Entities.Any(e => e.Name == "strawberry" && e.Raw.AttrBool("winged")), "飞莓");
        Tag(refills > 0, "补充冲刺");
        Tag(oneWay > 0, "单向平台");
        Tag(Count("fallingBlock") > 0, "落块");
        Tag(Count("zipMover") > 0 || Count("moveBlock") > 0, "移动块");
        Tag(Count("dreamBlock") > 0, "梦境块");
        Tag(Count("booster") > 0, "泡泡");
        Tag(spikes.Count > 0, "尖刺");
        Tag(spinners.Count > 0, "圆刺");
        Tag(wide == 0, "无宽台");
        return new(group, map, room.Name, spawn != null, w, h, wide, narrow, longest,
            nearest == int.MaxValue ? -1 : nearest, berries, springs, refills, crumbles.Length,
            crumbles.Length == 0 ? 0 : (int)(crumbles.Min(e => Math.Max(8, e.Width)) / 8),
            birds, spikes.Count, spinners.Count, oneWay, types.Count(t => t.Contains('/')), [..tags]);
    }

    private static string Chapter(string name)
    {
        var prefix = name.Split('-')[0];
        if (prefix.EndsWith('H')) return "原版 B 面";
        if (prefix.EndsWith('X')) return "原版 C 面";
        return prefix switch
        {
            "1" => "1A 遗弃都市", "2" => "2A 旧址", "5" => "5A 镜之寺",
            "0" or "8" => "序章与尾声", "LostLevels" => "告别", _ => "其他 A 面"
        };
    }

    internal static List<Profile> Scan(string? basePath, string? jam)
    {
        var result = new List<Profile>();
        void Collect(Stream stream, string name, string group)
        {
            var map = RoomLab.Read(stream, name);
            result.AddRange(map.Rooms.Select(r => Measure(group, name, r)));
        }
        if (basePath != null)
        {
            foreach (var file in Directory.EnumerateFiles(basePath, "*.bin").Order(StringComparer.Ordinal))
            {
                using var f = File.OpenRead(file);
                var name = Path.GetFileNameWithoutExtension(file);
                Collect(f, name, Chapter(name));
            }
            if (result.Count == 0) throw new InvalidDataException("No .bin maps under --base.");
        }
        if (jam != null)
        {
            using var zip = ZipFile.OpenRead(jam);
            const string begin = "Maps/StrawberryJam2021/1-Beginner/";
            int before = result.Count;
            foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(begin, StringComparison.Ordinal)
                         && e.Name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                using var f = entry.Open();
                var name = Path.GetFileNameWithoutExtension(entry.Name);
                Collect(f, name, name == "ZZ-HeartSide" ? "初级红心" : "草莓酱初级");
            }
            if (result.Count == before) throw new InvalidDataException("No Beginner maps in --jam.");
        }
        foreach (var g in result.GroupBy(p => p.Group))
            Console.WriteLine($"{g.Key}  {g.Select(p => p.Map).Distinct().Count()} maps, " +
                $"{g.Count()} records, {g.Count(p => p.Spawn)} with spawns");
        return result;
    }
}
