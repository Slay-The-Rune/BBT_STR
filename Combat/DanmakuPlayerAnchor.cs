using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 玩家角色 <c>CenterPos</c>（<see cref="MegaCrit.Sts2.Core.Nodes.Combat.NCreature.VfxSpawnPosition"/>）锚点。
/// </summary>
internal static class DanmakuPlayerAnchor
{
    internal static Vector2? TryGetLocalPlayerCenterGlobal() =>
        TryGetPlayerCenterGlobal(LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState()));

    internal static Vector2? TryGetCenterGlobalForNetId(ulong netId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        var player = combatState?.Players.FirstOrDefault(p => p.NetId == netId);
        return TryGetPlayerCenterGlobal(player);
    }

    internal static Vector2? TryGetPlayerCenterGlobal(Player? player) =>
        TryGetCreatureCenterGlobal(player?.Creature);

    private static Vector2? TryGetCreatureCenterGlobal(Creature? creature)
    {
        if (creature == null)
            return null;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            return null;

        return creatureNode.VfxSpawnPosition;
    }
}
