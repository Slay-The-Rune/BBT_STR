using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using BBT_STR.Persistence;
using HarmonyLib;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Patches;

/// <summary>Extend the game's run JSON contract, leaving save files, backups and cloud I/O to the game.</summary>
[HarmonyPatch(typeof(JsonSerializationUtility), nameof(JsonSerializationUtility.AlphabetizeProperties))]
internal static class RunJsonPatch
{
    private static JsonSerializerOptions? _originalOptions;
    private static JsonSerializerOptions? _lateOptions;

    private static void Prefix(JsonTypeInfo __0) => AddFields(__0);

    private static void AddFields(JsonTypeInfo info)
    {
        if (info.Type != typeof(SerializableRun) || info.Kind != JsonTypeInfoKind.Object)
            return;
        Add(RunProgress.Key, false);
        Add(RunProgress.LegacyKey, true);

        void Add(string name, bool legacy)
        {
            if (info.Properties.Any(p => p.Name == name))
                return;

            // The native source-generated context knows object and JsonObject.
            // Accept malformed input as a value, not a failure of the entire run.
            var property = info.CreateJsonPropertyInfo(typeof(object), name);
            property.Get = obj =>
            {
                var data = RunSnapshots.Find((SerializableRun)obj);
                return legacy ? data?.RemainingLegacyData() : data?.ToJson();
            };
            property.Set = (obj, value) => RunSnapshots.ReadField((SerializableRun)obj, value, legacy);
            property.ShouldSerialize = (_, value) => value != null;
            info.Properties.Add(property);
        }
    }

    internal static void Verify(Harmony harmony)
    {
        if (HasContract())
            return;

        // A mod loaded earlier may already have asked for a run contract. Clone
        // its configured resolver instead of changing a frozen metadata object.
        _originalOptions = JsonSerializationUtility.Options;
        var options = new JsonSerializerOptions(_originalOptions);
        options.TypeInfoResolver = options.TypeInfoResolver!.WithAddedModifier(AddFields);
        options.MakeReadOnly();
        _lateOptions = options;
        harmony.Patch(AccessTools.PropertyGetter(typeof(JsonSerializationUtility), nameof(JsonSerializationUtility.Options)),
            postfix: new HarmonyMethod(typeof(RunJsonPatch), nameof(UseLateOptions)));
        if (!HasContract())
            throw new InvalidOperationException("Could not attach the Slay the Rune save extension.");
        MainFile.Logger.Info("Registered run data after an earlier JSON metadata lookup.");
    }

    private static bool HasContract() => JsonSerializationUtility.GetTypeInfo<SerializableRun>()
        .Properties.Any(p => p.Name == RunProgress.Key && p.Get != null && p.Set != null);

    private static void UseLateOptions(ref JsonSerializerOptions __result)
    {
        if (ReferenceEquals(__result, _originalOptions))
            __result = _lateOptions!;
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.ToSave), typeof(AbstractRoom))]
internal static class StrRunSnapshotPatch
{
    private static void Postfix(RunManager __instance, SerializableRun __result)
    {
        if (__result != null && __instance.DebugOnlyGetState() is { } run)
            RunSnapshots.Capture(__result, RunProgress.For(run));
    }
}

[HarmonyPatch(typeof(RunState), nameof(RunState.FromSerializable), typeof(SerializableRun))]
internal static class StrRunRestorePatch
{
    private static void Postfix(SerializableRun __0, RunState __result) => RunSnapshots.Restore(__0, __result);
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.CanonicalizeSave), typeof(SerializableRun), typeof(ulong))]
internal static class StrCanonicalRunPatch
{
    private static void Postfix(SerializableRun __0, SerializableRun __result) => RunSnapshots.Copy(__0, __result);
}

[HarmonyPatch(typeof(SerializableRun), nameof(SerializableRun.Anonymized))]
internal static class StrAnonymousRunPatch
{
    private static void Postfix(SerializableRun __instance, SerializableRun __result) =>
        RunSnapshots.Copy(__instance, __result, includePrivate: false);
}

[HarmonyPatch(typeof(SerializableRun), nameof(SerializableRun.Serialize), typeof(PacketWriter))]
internal static class StrRunSendPatch
{
    private static void Postfix(SerializableRun __instance, PacketWriter __0)
    {
        if (RunSnapshots.Find(__instance) is { } progress)
            RunWire.Write(__0, progress);
    }
}

[HarmonyPatch(typeof(SerializableRun), nameof(SerializableRun.Deserialize), typeof(PacketReader))]
internal static class StrRunReceivePatch
{
    private static void Postfix(SerializableRun __instance, PacketReader __0)
    {
        if (RunWire.Read(__0) is { } progress)
            RunSnapshots.Capture(__instance, progress, includePrivate: false);
    }
}
