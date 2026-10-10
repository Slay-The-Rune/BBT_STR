using BBT_STR.Achievements;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(Player), nameof(Player.ReviveBeforeCombatEnd))]
internal static class StrAchievementHpSnapshotPatch
{
    [HarmonyPrefix]
    private static void Prefix(Player __instance) =>
        StrAchievementTracker.SnapshotLocalHpBeforeRevive(__instance.Creature);
}
