using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>劫掠者 <c>CenterPos</c> 在弹场里的位置。没有这个节点时用角色中心。</summary>
internal static class DanmakuRubyRaiderAnchors
{
    internal static Vector2? TryCenterField(MonsterModel monster)
    {
        var global = TryCenterGlobal(monster);
        return global is { } point ? DanmakuCoordBridge.TryGlobalToBulletField(point) : null;
    }

    internal static Vector2? TryCenterGlobal(MonsterModel monster)
    {
        var creature = NCombatRoom.Instance?.GetCreatureNode(monster.Creature);
        if (creature == null || !GodotObject.IsInstanceValid(creature))
            return null;

        var marker = creature.GetNodeOrNull<Node2D>("%CenterPos")
            ?? creature.FindChild("CenterPos", recursive: true, owned: false) as Node2D;
        if (marker != null && GodotObject.IsInstanceValid(marker))
            return marker.GlobalPosition;

        return creature.VfxSpawnPosition;
    }
}
