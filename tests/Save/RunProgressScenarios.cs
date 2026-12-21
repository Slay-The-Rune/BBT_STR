using System.Text.Json.Nodes;
using BBT_STR.Persistence;
using MegaCrit.Sts2.Core.Runs;

internal static class RunProgressScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var warnings = new List<string>();
        var old = JsonNode.Parse("""
        {
          "version": 1, "run_saved_data": {
            "BBT_STR": {
              "moss_room":{"schema":1, "kind":"run", "data":{
                "EggTreeUnlocked":true, "EggTreePianoBgmLocked":true, "EggTreeBgmRollIndex":7, "AwaitingChoice":true}},
              "soul_equipment":{"schema":1, "kind":"run", "data":{
                "EliteKind":"Yellow","RestKind":"Cyan","ChestKind":"Blue","CollectedKinds":["Blue","Orange","Green"],
                "ArchitectCgUnlocked":true,"SeekUsed":true}}
            }
          }
        }
        """)!.AsObject();
        var before = old.ToJsonString();
        var progress = RunProgress.Read(null, old, warnings.Add);
        check(progress.Moss is { EggTreeUnlocked: true, EggTreePianoBgmLocked: true, EggTreeBgmRollIndex: 7, AwaitingChoice: true }
            && progress.Equipment is { EliteKind: "Yellow", RestKind: "Cyan", ChestKind: "Blue", ArchitectCgUnlocked: true, SeekUsed: true }
            && progress.Equipment.CollectedKinds.SequenceEqual(["Blue", "Orange", "Green"]), "read both legacy slots in order");
        check(old.ToJsonString() == before && progress.RemainingLegacyData() == null, "legacy source stays intact");
        var native = progress.ToJson();
        native["extra"] = "private";
        native["moss_room"]!["extension"] = 18;
        old["run_saved_data"]!["unrelated"] = JsonNode.Parse("""{"custom":{"next":12}}""");
        old["run_saved_data"]!["BBT_STR"]!["other"] = true;
        old["run_saved_data"]!["BBT_STR"]!["moss_room"]!["data"]!["EggTreeBgmRollIndex"] = 97;
        var mixed = RunProgress.Read(native, old, warnings.Add);
        check(mixed.Moss.EggTreeBgmRollIndex == 7, "new save beats stale legacy values");
        var saved = mixed.Copy().ToJson();
        check(saved["extra"]!.GetValue<string>() == "private" && saved["moss_room"]!["extension"]!.GetValue<int>() == 18,
            "additive native fields survive another save");
        check(mixed.Copy(includePrivate: false).ToJson()["extra"] == null,
            "unexpected extensions not included in anonymous copies");
        var foreign = mixed.RemainingLegacyData()!["run_saved_data"]!;
        check(foreign["unrelated"]!["custom"]!["next"]!.GetValue<int>() == 12 &&
            foreign["BBT_STR"]!["other"]!.GetValue<bool>(), "unrelated slots survive migration");
        check(mixed.Copy(includePrivate: false).RemainingLegacyData() == null, "anonymous copy does not carry private metadata");
        var a = new RunState();
        var b = new RunState();
        RunProgress.Restore(a, mixed);
        RunProgress.Restore(b, mixed);
        RunProgress.For(a).Equipment.CollectedKinds.Clear();
        RunProgress.For(a).Moss.AwaitingChoice = false;
        check(RunProgress.For(b).Equipment.CollectedKinds.Count == 3 && RunProgress.For(b).Moss.AwaitingChoice &&
            mixed.Equipment.CollectedKinds.Count == 3, "preview and retry have detached snapshots");
        check(RunProgress.For(new RunState()).Equipment.CollectedKinds.Count == 0, "new runs cannot inherit progress");
        var future = JsonNode.Parse("""{"schema":99,"unrecognized":{"x":123}}""")!.AsObject();
        check(JsonNode.DeepEquals(RunProgress.Read(future, old, warnings.Add).ToJson(), future),
            "leave newer schemas intact");
        var damaged = native.DeepClone().AsObject();
        damaged["soul_equipment"] = "not an object";
        old["run_saved_data"]!["BBT_STR"]!["soul_equipment"]!["data"]!["FutureField"] = 42;
        var recovered = RunProgress.Read(damaged, old, warnings.Add);
        check(recovered.Moss.EggTreeBgmRollIndex == 7 && recovered.Equipment.SeekUsed &&
            recovered.Equipment.CollectedKinds.SequenceEqual(["Blue", "Orange", "Green"]),
            "a damaged slot falls back to legacy without rolling back the healthy one");
        check(recovered.ToJson()["soul_equipment"]!["FutureField"]!.GetValue<int>() == 42 &&
            recovered.Copy(includePrivate: false).ToJson()["soul_equipment"]!["FutureField"] == null,
            "newer legacy DTO fields survive locally and stay out of public snapshots");
        damaged.Remove("soul_equipment");
        check(RunProgress.Read(damaged, old, warnings.Add).Equipment.ArchitectCgUnlocked &&
            damaged["soul_equipment"] == null, "recover partial progress without editing the source");
        native["soul_equipment"]!["CollectedKinds"] = JsonNode.Parse("""["green",null,"Blue","Green","Bad","1"]""");
        native["soul_equipment"]!["EliteKind"] = "Blue";
        native["moss_room"]!["EggTreeBgmRollIndex"] = -1;
        var cleaned = RunProgress.Read(native, null, warnings.Add);
        check(cleaned.Equipment.CollectedKinds.SequenceEqual(["Green", "Blue"]) && cleaned.Moss.EggTreeBgmRollIndex == 0
            && cleaned.Equipment.EliteKind == "", "invalid colors, duplicates and out-of-range counters are isolated");
        native["soul_equipment"] = "bad";
        check(RunProgress.Read(native, null, warnings.Add).Moss.EggTreeUnlocked && warnings.Count > 0,
            "unreadable equipment leaves the moss room intact");
    }
}
