using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.sts2.Core.Nodes.TopBar;

namespace BBT_STR.Act4;

[HarmonyPatch]
internal static class ArchitectActPatches
{
    [HarmonyPrefix, HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterNextAct))]
    private static bool Transition(RunManager __instance, ref Task __result)
    {
        if (__instance.DebugOnlyGetState() is not { } run)
            return true;

        if (run.CurrentActIndex == ArchitectAct.Index - 1 && run.CurrentRoom?.IsVictoryRoom == true
            && ArchitectAct.CanEnter(run))
            ArchitectAct.Append(run);
        else if (ArchitectAct.IsActive(run) && run.CurrentRoom is CombatRoom { Encounter: ArchitectFinale })
        {
            __result = __instance.WinRun();
            return false;
        }
        return true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ActConsoleCmd), nameof(ActConsoleCmd.Process))]
    private static void AllowActFour(Player? issuingPlayer, string[] args)
    {
        if (args is ["4"] && issuingPlayer?.RunState is RunState state && ArchitectAct.CanEnter(state))
            ArchitectAct.Append(state);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ActModel), nameof(ActModel.CreateMap))]
    private static bool CreateMap(RunState runState, ref ActMap __result)
    {
        if (!ArchitectAct.IsActive(runState))
            return true;
        __result = new ArchitectMap();
        return false;
    }

    private static bool IsFinale(SerializableActModel act) =>
        act.SerializableRooms?.BossId == ModelDb.Encounter<ArchitectFinale>().Id;

    // JSON omits empty pools and false map flags. Their deserialization defaults
    // are null and true, respectively. Restore these only on our fixed route.
    [HarmonyPrefix, HarmonyPatch(typeof(ActModel), nameof(ActModel.FromSave))]
    private static void RestoreRoute(SerializableActModel save)
    {
        if (!IsFinale(save))
            return;
        save.SerializableRooms.EventIds ??= [];
        save.SerializableRooms.NormalEncounterIds ??= [];
        if (save.SavedMap is not { } map)
            return;
        map.StartingPoint.CanBeModified = map.BossPoint.CanBeModified = false;
        foreach (var point in map.Points)
            point.CanBeModified = false;
    }

    // The continue menu reads the shared canonical Glory model before loading the room set.
    [HarmonyPostfix, HarmonyPatch(typeof(NContinueRunInfo), "ShowInfo")]
    private static void ContinueTitle(SerializableRun save, MegaRichTextLabel ____progressLabel)
    {
        if (save.CurrentActIndex != ArchitectAct.Index || !IsFinale(save.Acts[ArchitectAct.Index]))
            return;
        ____progressLabel.SetTextAutoSize(____progressLabel.Text.Replace(
            ModelDb.Act<Glory>().Title.GetFormattedText(),
            new LocString("encounters", "BBT_STR_ACT_FOUR.title").GetFormattedText()));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), nameof(ActModel.Title), MethodType.Getter)]
    private static void Title(ActModel __instance, ref LocString __result)
    {
        if (ArchitectAct.IsFinale(__instance))
            __result = new LocString("encounters", "BBT_STR_ACT_FOUR.title");
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), nameof(ActModel.GetNumberOfRooms))]
    private static void RoomCount(ActModel __instance, ref int __result)
    {
        if (ArchitectAct.IsFinale(__instance))
            __result = 2;
    }

    // The default layout stretches every map over 2325 px. Place all four points
    // before the first dotted path is drawn, including on a restored SavedActMap.
    [HarmonyPrefix, HarmonyPatch(typeof(NMapScreen), "DrawPaths")]
    private static void CompactMap(RunState ____runState, Control ____points, Dictionary<MapCoord, NMapPoint> ____mapPointDictionary)
    {
        if (!ArchitectAct.IsActive(____runState))
            return;
        foreach (var (coord, point) in ____mapPointDictionary)
        {
            float y = coord.row == 3 ? 310 : 880 - 165 * coord.row;
            if (point is NBossMapPoint)
                point.Scale = Vector2.One * 0.66f;
            point.Position = ____points.Size / 2 + new Vector2(0, y) - point.PivotOffset;
        }
    }

    // NMapRoom supplies the chapter banner. Skip the full-height pan on this short map.
    [HarmonyPostfix, HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.SetMap))]
    private static void SkipPan(RunState ____runState, ref bool ____hasPlayedAnimation)
    {
        if (ArchitectAct.IsActive(____runState))
            ____hasPlayedAnimation = true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NMapScreen), "CanScroll")]
    private static void LimitScroll(RunState ____runState, ref bool __result)
    {
        if (ArchitectAct.IsActive(____runState))
            __result = false;
    }

    // The vanilla ending hides the icon's children permanently.
    [HarmonyPostfix, HarmonyPatch(typeof(NTopBarBossIcon), nameof(NTopBarBossIcon.RefreshBossIcon))]
    private static void RestoreBossIcon(NTopBarBossIcon __instance, IRunState ____runState,
        TextureRect ____bossIcon, TextureRect ____bossIconOutline)
    {
        if (!ArchitectAct.IsActive(____runState))
            return;
        ____bossIcon.Show();
        ____bossIconOutline.Show();
        __instance.MouseFilter = Control.MouseFilterEnum.Stop;
    }

    // Character unlock epochs end at Act III. All other victory bookkeeping stays intact.
    [HarmonyPrefix, HarmonyPatch(typeof(ProgressSaveManager), "ObtainCharUnlockEpoch")]
    private static bool SkipMissingEpoch(Player localPlayer, int act) =>
        act != ArchitectAct.Index || !ArchitectAct.IsActive(localPlayer.RunState);

    [HarmonyPostfix, HarmonyPatch(typeof(NMapScreen), "GetRowScrollPos")]
    private static void CenterMap(RunState ____runState, ref float __result)
    {
        if (ArchitectAct.IsActive(____runState))
            __result = -600f;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(MultiplayerScalingModel), nameof(MultiplayerScalingModel.GetMultiplayerScaling))]
    private static void Scale(EncounterModel? encounter, ref int actIndex)
    {
        if (actIndex == ArchitectAct.Index && encounter is ArchitectElite or ArchitectFinale)
            actIndex = 2;
    }

    // The campfire animation switch throws for indices past Glory. Map only
    // this local read, so gameplay and saves always see the true act index.
    [HarmonyTranspiler, HarmonyPatch(typeof(NRestSiteCharacter), nameof(NRestSiteCharacter._Ready))]
    private static IEnumerable<CodeInstruction> Campfire(IEnumerable<CodeInstruction> instructions)
    {
        var getter = AccessTools.PropertyGetter(typeof(IRunState), nameof(IRunState.CurrentActIndex));
        return instructions.MethodReplacer(getter, AccessTools.Method(typeof(ArchitectActPatches), nameof(CampfireIndex)));
    }

    private static int CampfireIndex(IRunState run) => ArchitectAct.IsActive(run) ? 2 : run.CurrentActIndex;
}
