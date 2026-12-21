using System.Reflection;
using BBT_STR.Events;
using BBT_STR.Monsters;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.GetEntry), typeof(Type))]
internal static class StrModelEntryPatch
{
    private static bool Prefix(Type __0, ref string __result)
    {
        if (!StrContent.Entries.TryGetValue(__0, out var entry))
            return true;
        __result = entry;
        return false;
    }
}

// Some builds inline GetEntry in the Type overload. Keep both public entry points consistent.
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.GetId), typeof(Type))]
internal static class StrModelIdPatch
{
    private static void Postfix(Type __0, ref ModelId __result)
    {
        if (StrContent.Entries.TryGetValue(__0, out var entry) && __result.Entry != entry)
            __result = new ModelId(__result.Category, entry);
    }
}

[HarmonyPatch]
internal static class StrFirstActEventsPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.PropertyGetter(typeof(Overgrowth), nameof(ActModel.AllEvents));
        yield return AccessTools.PropertyGetter(typeof(Underdocks), nameof(ActModel.AllEvents));
    }

    private static void Postfix(ref IEnumerable<EventModel> __result) =>
        __result = __result.Append(ModelDb.Event<Prophecy>());
}

[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.AllSharedEvents), MethodType.Getter)]
internal static class StrSharedEventsPatch
{
    private static void Postfix(ref IEnumerable<EventModel> __result) =>
        __result = __result.Append(ModelDb.Event<MossEggTree>()).Append(ModelDb.Event<MossRoom>());
}

[HarmonyPatch(typeof(Glory), nameof(Glory.AllAncients), MethodType.Getter)]
internal static class StrGloryAncientPatch
{
    private static void Postfix(ref IEnumerable<AncientEventModel> __result) =>
        __result = __result.Append(ModelDb.AncientEvent<Flowery>());
}

[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.Monsters), MethodType.Getter)]
internal static class StrTestMonsterPatch
{
    private static void Postfix(ref IEnumerable<MonsterModel> __result) =>
        __result = __result.Append(ModelDb.Monster<TestDanmakuEnemy>());
}
