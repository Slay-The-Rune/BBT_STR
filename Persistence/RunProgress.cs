using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using BBT_STR.Equipments;
using BBT_STR.Events;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Persistence;

/// <summary>State belongs to a particular run object, including preview and retry copies.</summary>
internal sealed class RunProgress
{
    internal const string Key = "_bbt_str";
    internal const string LegacyKey = "_ritsulib";
    private const string MossKey = "moss_room";
    private const string EquipmentKey = "soul_equipment";
    private static readonly ConditionalWeakTable<RunState, RunProgress> Runs = new();

    internal MossRoomRunDataDto Moss { get; private set; } = new();
    internal SoulEquipmentRunDataDto Equipment { get; private set; } = new();

    // Unrecognized data stays local. Never transmit another mod's JSON to peers.
    private JsonObject? _otherSlots;
    private JsonObject? _template;
    private JsonObject? _future;
    internal bool HasEquipment { get; set; }

    internal static RunProgress For(RunState run) => Runs.GetValue(run, static _ => new RunProgress());

    internal static void Restore(RunState run, RunProgress data) => Runs.AddOrUpdate(run, data.Copy());

    internal RunProgress Copy(bool includePrivate = true) => new()
    {
        Moss = new()
        {
            EggTreeUnlocked = Moss.EggTreeUnlocked,
            AwaitingChoice = Moss.AwaitingChoice,
            EggTreePianoBgmLocked = Moss.EggTreePianoBgmLocked,
            EggTreeBgmRollIndex = Moss.EggTreeBgmRollIndex,
        },
        Equipment = new()
        {
            EliteKind = Equipment.EliteKind,
            RestKind = Equipment.RestKind,
            ChestKind = Equipment.ChestKind,
            CollectedKinds = [.. Equipment.CollectedKinds],
            SeekUsed = Equipment.SeekUsed,
            ArchitectCgUnlocked = Equipment.ArchitectCgUnlocked,
        },
        HasEquipment = HasEquipment || !string.IsNullOrEmpty(Equipment.EliteKind),
        _otherSlots = includePrivate ? _otherSlots : null,
        _template = includePrivate ? _template : null,
        _future = includePrivate ? _future : null,
    };

    internal JsonObject ToJson()
    {
        if (_future != null)
            return _future.DeepClone().AsObject();
        // Retain any additive fields a different revision wrote. The public DTOs
        // remain the complete allow-list for the wire and anonymized snapshots.
        var result = _template?.DeepClone().AsObject() ?? new JsonObject();
        result["schema"] = 1;
        Write(MossKey, Moss);
        Write(EquipmentKey, Equipment);
        return result;

        void Write<T>(string key, T dto)
        {
            var fields = JsonSerializer.SerializeToNode(dto)!.AsObject();
            if (result[key] is not JsonObject previous)
            {
                result[key] = fields;
                return;
            }
            foreach (var (name, value) in fields)
                previous[name] = value?.DeepClone();
        }
    }

    internal JsonObject? RemainingLegacyData() => _otherSlots?.DeepClone().AsObject();

    internal static RunProgress Read(JsonObject? current, JsonObject? legacy, Action<string> warn)
    {
        var result = new RunProgress();
        var old = legacy?.DeepClone() as JsonObject;
        var mods = old?["run_saved_data"] as JsonObject;
        var slots = mods?[MainFile.ModId] as JsonObject;
        if (current != null && !VersionOne(current["schema"]))
        {
            result._future = current;
            result._otherSlots = old;
            warn("Unknown run data schema. Retaining the original document.");
            return result;
        }

        result._template = current?.DeepClone().AsObject();

        // Older builds wrote the two DTOs inside separate run slots. A native
        // slot takes priority when readable, regardless of JSON property order.
        JsonObject? ReadSlot(string key)
        {
            if (slots?[key] is not JsonObject slot || !VersionOne(old?["version"])
                || !VersionOne(slot["schema"]) || slot["kind"] is not JsonValue kind
                || !kind.TryGetValue<string>(out var tag) || tag != "run" || slot["data"] is not JsonObject dto)
                return null;
            return dto;
        }

        T? Decode<T>(string key) where T : class
        {
            var legacySlot = ReadSlot(key);
            var data = TryRead(current?[key]);
            if (data == null && legacySlot != null)
            {
                data = TryRead(legacySlot);
                if (data != null)
                {
                    // Keep additive legacy DTO fields locally, even when only
                    // one of the two slots needs migration or recovery.
                    result._template ??= new JsonObject();
                    result._template[key] = legacySlot.DeepClone();
                }
            }
            if (data != null && legacySlot != null)
                slots!.Remove(key);
            return data;

            T? TryRead(JsonNode? source)
            {
                if (source == null)
                    return null;
                try { return source.Deserialize<T>(); }
                catch (JsonException)
                {
                    warn($"Invalid {key} in run data. Other slots are unaffected.");
                    return null;
                }
            }
        }

        result.Moss = Decode<MossRoomRunDataDto>(MossKey) ?? new();
        result.Moss.EggTreeBgmRollIndex = Math.Max(0, result.Moss.EggTreeBgmRollIndex);

        if (Decode<SoulEquipmentRunDataDto>(EquipmentKey) is { } equipment)
        {
            result.Equipment = equipment;
            result.HasEquipment = true;
            var order = new[] { Color(equipment.EliteKind), Color(equipment.RestKind), Color(equipment.ChestKind) };
            if (order.Contains("") || order.Distinct().Count() != 3)
                order = ["", "", ""]; // EnsureSequence regenerates all three together from the original seed.
            equipment.EliteKind = order[0];
            equipment.RestKind = order[1];
            equipment.ChestKind = order[2];
            equipment.CollectedKinds = (equipment.CollectedKinds ?? []).Select(Color)
                .Where(name => name.Length != 0).Distinct().ToList();
        }

        if (slots is { Count: 0 })
            mods!.Remove(MainFile.ModId);
        if (mods is { Count: 0 })
            old!.Remove("run_saved_data");
        if (old != null && (!VersionOne(old["version"]) || old.Any(kv => kv.Key != "version")))
            result._otherSlots = old;

        return result;
    }

    private static bool VersionOne(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var version) && version == 1;

    private static string Color(string? value) =>
        Enum.TryParse<SoulEquipmentKind>(value, true, out var color) && Enum.IsDefined(color)
        && string.Equals(color.ToString(), value, StringComparison.OrdinalIgnoreCase) ? color.ToString() : "";
}
