using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 玩家角色 <c>CenterPos</c>（<see cref="MegaCrit.Sts2.Core.Nodes.Combat.NCreature.VfxSpawnPosition"/>）锚点。
/// </summary>
internal static class DanmakuPlayerAnchor
{
    internal static Vector2? TryGetLocalPlayerCenterGlobal() =>
        TryGetPlayerCenterGlobal(LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState()));

    internal static Vector2? TryGetCenterGlobalForNetId(ulong netId) =>
        TryGetPlayerCenterGlobal(FindPlayer(netId));

    internal static Vector2? TryGetHeadGlobalForNetId(ulong netId)
    {
        var creatureNode = TryGetCreatureNode(FindPlayer(netId)?.Creature);
        return creatureNode?.Hitbox is { } hitbox && GodotObject.IsInstanceValid(hitbox)
            ? hitbox.GetGlobalTransform() * new Vector2(hitbox.Size.X * 0.5f, 0f)
            : null;
    }

    internal static Vector2? TryGetPlayerCenterGlobal(Player? player) =>
        TryGetCreatureNode(player?.Creature)?.VfxSpawnPosition;

    private static Player? FindPlayer(ulong netId) =>
        CombatManager.Instance?.DebugOnlyGetState()?.Players.FirstOrDefault(p => p.NetId == netId);

    private static NCreature? TryGetCreatureNode(Creature? creature)
    {
        if (creature == null)
            return null;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        return GodotObject.IsInstanceValid(creatureNode) ? creatureNode : null;
    }
}
