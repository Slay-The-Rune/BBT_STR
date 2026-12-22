using System.Reflection;
using BBT_STR.Afflictions;
using BBT_STR.Enchantments;
using BBT_STR.Equipments;
using BBT_STR.Events;
using BBT_STR.Powers;
using BBT_STR.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Patches;

// Native cards, relics and monsters have virtual asset paths. Only intercept
// the non-virtual lookups, and only for Slay the Rune content.
[HarmonyPatch]
internal static class StrPowerIcons
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.PropertyGetter(typeof(PowerModel), nameof(PowerModel.PackedIconPath));
        yield return AccessTools.PropertyGetter(typeof(PowerModel), nameof(PowerModel.ResolvedBigIconPath));
    }

    private static bool Prefix(PowerModel __instance, ref string __result)
    {
        if (__instance is not IStrPowerArt power)
            return true;
        __result = power.Art;
        return false;
    }
}

[HarmonyPatch(typeof(EnchantmentModel), nameof(EnchantmentModel.IconPath), MethodType.Getter)]
internal static class StrWeaveIcon
{
    private static bool Prefix(EnchantmentModel __instance, ref string __result)
    {
        if (__instance is not GoldenScarfWeave)
            return true;
        __result = GoldenScarfWeave.IconTexture;
        return false;
    }
}

[HarmonyPatch(typeof(AfflictionModel), nameof(AfflictionModel.OverlayPath), MethodType.Getter)]
internal static class StrOppressionOverlay
{
    private static bool Prefix(AfflictionModel __instance, ref string __result)
    {
        if (__instance is not OppressionAffliction)
            return true;
        __result = OppressionAffliction.TaintedOverlayScenePath;
        return false;
    }
}

[HarmonyPatch(typeof(EventModel), nameof(EventModel.CreateInitialPortrait))]
internal static class StrPortrait
{
    private static bool Prefix(EventModel __instance, ref Texture2D __result)
    {
        var path = __instance switch
        {
            StrEvent ev => ev.Art,
            Flowery => Flowery.PortraitPath,
            _ => null,
        };
        if (path == null)
            return true;
        __result = GD.Load<Texture2D>(path);
        return false;
    }
}

[HarmonyPatch(typeof(EventModel), nameof(EventModel.HasVfx), MethodType.Getter)]
internal static class StrIllustratedEvent
{
    private static void Postfix(EventModel __instance, ref bool __result)
    {
        if (__instance is Prophecy or MossEggTree)
            __result = true;
    }
}

[HarmonyPatch(typeof(EventModel), nameof(EventModel.CreateVfx))]
internal static class StrIllustration
{
    private static bool Prefix(EventModel __instance, ref Node2D __result)
    {
        if (__instance is not StrEvent ev || ev.CreateIllustration() is not { } illustration)
            return true;
        __result = illustration;
        return false;
    }
}

[HarmonyPatch(typeof(EventModel), nameof(EventModel.CreateBackgroundScene))]
internal static class FloweryStage
{
    private static bool Prefix(EventModel __instance, ref PackedScene __result)
    {
        if (__instance is not Flowery)
            return true;
        __result = GD.Load<PackedScene>(Flowery.BackgroundPath);
        return false;
    }
}

[HarmonyPatch]
internal static class FloweryIcon
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in new[] { nameof(AncientEventModel.MapIcon), nameof(AncientEventModel.MapIconOutline),
                     nameof(AncientEventModel.RunHistoryIcon), nameof(AncientEventModel.RunHistoryIconOutline) })
            yield return AccessTools.PropertyGetter(typeof(AncientEventModel), name);
    }

    private static bool Prefix(AncientEventModel __instance, ref Texture2D __result)
    {
        if (__instance is not Flowery)
            return true;
        __result = GD.Load<Texture2D>(Flowery.PlaceholderIcon);
        return false;
    }
}

[HarmonyPatch(typeof(AncientEventModel), nameof(AncientEventModel.MapNodeAssetPaths), MethodType.Getter)]
internal static class FloweryMapPreload
{
    private static bool Prefix(AncientEventModel __instance, ref IEnumerable<string> __result)
    {
        if (__instance is not Flowery)
            return true;
        __result = [Flowery.PlaceholderIcon];
        return false;
    }
}

[HarmonyPatch]
internal static class FloweryHistoryPath
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ImageHelper), nameof(ImageHelper.GetRoomIconPath));
        yield return AccessTools.Method(typeof(ImageHelper), nameof(ImageHelper.GetRoomIconOutlinePath));
    }

    private static void Postfix(ModelId? __2, ref string? __result)
    {
        if (__result != null && __2?.Entry == StrContent.Entries[typeof(Flowery)])
            __result = Flowery.PlaceholderIcon;
    }
}

[HarmonyPatch(typeof(RestSiteOption), nameof(RestSiteOption.Title), MethodType.Getter)]
internal static class StrSeekTitle
{
    private static bool Prefix(RestSiteOption __instance, ref LocString __result)
    {
        if (__instance is not SeekRestSiteOption)
            return true;
        __result = new LocString("events", "BBT_STR_REST_SEEK.title");
        return false;
    }
}

[HarmonyPatch(typeof(RestSiteOption), nameof(RestSiteOption.Icon), MethodType.Getter)]
internal static class StrSeekIcon
{
    private static bool Prefix(RestSiteOption __instance, ref Texture2D __result)
    {
        if (__instance is not SeekRestSiteOption)
            return true;
        __result = GD.Load<Texture2D>(SeekRestSiteOption.Art);
        return false;
    }
}

[HarmonyPatch(typeof(MonsterModel), nameof(MonsterModel.CreateVisuals))]
internal static class StrTestMonsterVisuals
{
    private static bool Prefix(MonsterModel __instance, ref NCreatureVisuals __result)
    {
        if (__instance is not TestDanmakuEnemy)
            return true;

        // The exported scene has a plain Node2D root so the pack can be imported
        // without the game's scripts. Give its named children a native owner.
        var source = GD.Load<PackedScene>(TestDanmakuEnemy.VisualsScenePath).Instantiate<Node2D>();
        var visuals = new NCreatureVisuals { Name = source.Name, Transform = source.Transform };
        try
        {
            foreach (var child in source.GetChildren())
            {
                var unique = child.UniqueNameInOwner;
                source.RemoveChild(child);
                visuals.AddChild(child);
                child.Owner = visuals;
                child.UniqueNameInOwner = unique;
            }
            __result = visuals;
            return false;
        }
        catch
        {
            visuals.Free();
            throw;
        }
        finally
        {
            source.Free();
        }
    }
}
