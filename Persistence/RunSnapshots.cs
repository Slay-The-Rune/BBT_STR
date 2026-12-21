using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using BBT_STR.Equipments;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Persistence;

/// <summary>A SerializableRun holds a detached snapshot, never a live reference to the active run.</summary>
internal static class RunSnapshots
{
    private sealed class Snapshot
    {
        internal JsonObject? Current;
        internal JsonObject? Legacy;
        internal RunProgress? Progress;

        internal RunProgress Read()
        {
            if (Progress != null)
                return Progress;
            try
            {
                return Progress = RunProgress.Read(Current, Legacy, message => MainFile.Logger.Warn(message));
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            {
                // JsonNode defers parsing some structures (such as duplicate keys).
                MainFile.Logger.Warn($"Malformed run extension, keeping the base game save: {ex.Message}");
                return Progress = new RunProgress();
            }
        }
    }

    private static readonly ConditionalWeakTable<SerializableRun, Snapshot> Saves = new();

    internal static void Capture(SerializableRun save, RunProgress data, bool includePrivate = true) =>
        Saves.AddOrUpdate(save, new Snapshot { Progress = data.Copy(includePrivate) });

    internal static void Copy(SerializableRun source, SerializableRun destination, bool includePrivate = true)
    {
        if (Find(source) is { } data)
            Capture(destination, data, includePrivate);
    }

    internal static RunProgress? Find(SerializableRun save) =>
        Saves.TryGetValue(save, out var snapshot) ? snapshot.Read() : null;

    internal static void Restore(SerializableRun save, RunState state)
    {
        var progress = Find(save);
        if (progress != null)
            RunProgress.Restore(state, progress);
        if (progress?.HasEquipment == true)
            return;

        // Pre-extension saves may still contain actual owned equipment. Rebuild
        // only facts we know, without drawing from any of the game's RNG streams.
        var equipment = RunProgress.For(state).Equipment;
        foreach (var relic in state.Players.SelectMany(p => p.Relics).OfType<SoulEquipmentRelic>())
        {
            var color = relic.Kind.ToString();
            if (!equipment.CollectedKinds.Contains(color))
                equipment.CollectedKinds.Add(color);
        }
        equipment.ArchitectCgUnlocked = equipment.CollectedKinds.Count >= SoulEquipmentRunState.MaxCollected;
    }

    internal static void ReadField(SerializableRun save, object? value, bool legacy)
    {
        try
        {
            var field = value switch
            {
                JsonElement { ValueKind: JsonValueKind.Object } element => JsonNode.Parse(element.GetRawText()) as JsonObject,
                JsonObject obj => obj.DeepClone() as JsonObject,
                _ => null,
            };
            if (field == null)
                return;

            var snapshot = Saves.GetValue(save, static _ => new Snapshot());
            if (legacy)
                snapshot.Legacy = field;
            else
                snapshot.Current = field;
            snapshot.Progress = null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            MainFile.Logger.Warn($"Skipping malformed run extension: {ex.Message}");
        }
    }
}
