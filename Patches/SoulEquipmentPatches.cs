using BBT_STR.Equipments;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(RestSiteOption), nameof(RestSiteOption.Generate))]
internal static class SoulEquipmentRestSitePatch
{
    [HarmonyPostfix]
    private static void Postfix(Player player, List<RestSiteOption> __result)
    {
        if (player.RunState is not RunState state)
            return;

        if (!SoulEquipmentRunState.ShouldOfferRest(state))
            return;

        if (__result.Any(option => option is SeekRestSiteOption))
            return;

        __result.Add(new SeekRestSiteOption(player));
    }
}

[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyRewards))]
internal static class SoulEquipmentEliteRewardPatch
{
    [HarmonyPostfix]
    private static void Postfix(Player player, List<Reward> rewards, AbstractRoom? room)
    {
        if (room?.RoomType != RoomType.Elite)
            return;

        if (player.RunState is not RunState state || !SoulEquipmentRunState.ShouldOfferElite(state))
            return;

        if (!SoulEquipmentRunState.TryGetEliteKind(state, out var kind))
            return;

        if (rewards.Any(ContainsEquipment))
            return;

        var eliteRelic = rewards.OfType<RelicReward>().FirstOrDefault(reward => !IsEquipmentReward(reward));
        if (eliteRelic == null)
            return;

        rewards.Remove(eliteRelic);
        var equipmentReward = new RelicReward(SoulEquipmentRunState.MutableRelic(kind), player);
        rewards.Add(new LinkedRewardSet(new List<Reward> { eliteRelic, equipmentReward }, player));
    }

    private static bool ContainsEquipment(Reward reward) =>
        IsEquipmentReward(reward)
        || (reward is LinkedRewardSet set && set.Rewards.Any(IsEquipmentReward));

    private static bool IsEquipmentReward(Reward reward) =>
        reward is RelicReward { Relic: SoulEquipmentRelic };
}

[HarmonyPatch(typeof(TreasureRoomRelicSynchronizer), nameof(TreasureRoomRelicSynchronizer.BeginRelicPicking))]
internal static class SoulEquipmentChestPatch
{
    [HarmonyPostfix]
    private static void Postfix(TreasureRoomRelicSynchronizer __instance)
    {
        var relics = AccessTools.Field(typeof(TreasureRoomRelicSynchronizer), "_currentRelics")
            ?.GetValue(__instance) as List<RelicModel>;
        if (relics == null || relics.Count == 0)
            return;

        if (!SoulEquipmentRunState.TryGetActiveState(out var state)
            || !SoulEquipmentRunState.ShouldOfferChest(state)
            || !SoulEquipmentRunState.TryGetChestKind(state, out var kind))
            return;

        if (relics.Any(relic => relic is SoulEquipmentRelic equipment && equipment.Kind == kind))
            return;

        relics.Add(SoulEquipmentRunState.CanonicalRelic(kind));
    }
}

[HarmonyPatch(typeof(NTopBar), nameof(NTopBar.Initialize))]
internal static class SoulEquipmentTopBarPatch
{
    [HarmonyPostfix]
    private static void Postfix(NTopBar __instance, IRunState runState) =>
        SoulEquipmentTopBarHost.Attach(__instance, runState);
}

/// <summary>
/// 原版 <see cref="NLinkedRewardSet"/> 把 0 参数回调接到会传出按钮的 RewardClaimed 上，
/// 领取精英互斥收集品时会直接炸掉，随后奖励同步也会失败。
/// </summary>
[HarmonyPatch(typeof(NLinkedRewardSet), "Reload")]
internal static class LinkedRewardSetClaimCallablePatch
{
    [HarmonyPostfix]
    private static void Postfix(NLinkedRewardSet __instance)
    {
        var container = AccessTools.Field(typeof(NLinkedRewardSet), "_rewardContainer")
            ?.GetValue(__instance) as Control;
        if (container == null)
            return;

        foreach (var child in container.GetChildren())
        {
            if (child is not NRewardButton button)
                continue;

            foreach (var connection in button.GetSignalConnectionList(NRewardButton.SignalName.RewardClaimed))
            {
                var callable = connection["callable"].AsCallable();
                if (button.IsConnected(NRewardButton.SignalName.RewardClaimed, callable))
                    button.Disconnect(NRewardButton.SignalName.RewardClaimed, callable);
            }

            var set = __instance;
            button.Connect(
                NRewardButton.SignalName.RewardClaimed,
                Callable.From<NRewardButton>(_ => CompleteLinkedClaim(set)));
        }
    }

    private static void CompleteLinkedClaim(NLinkedRewardSet set)
    {
        if (!GodotObject.IsInstanceValid(set))
            return;

        set.LinkedRewardSet.OnSkipped();
        set.EmitSignal(NLinkedRewardSet.SignalName.RewardClaimed, set);
    }
}
