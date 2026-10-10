using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 只移动原版 IK 目标 <c>MegatailSlotNode</c>，把 charged 镰刀从玩家头顶水平移到战斗框中心上方。
/// 不 Drive 刀骨（会把网格藏掉或拉糊）；IK 落在「对准框心」和「对准刀槽」之间。
/// </summary>
internal static class DanmakuVantomScytheAim
{
    private const string MegatailPath = "Visuals/MegatailSlotNode";

    private const string MegabladeSlotPath = "Visuals/MegabladeSlotNode";

    private static readonly ConditionalWeakTable<Creature, AimBackup> Backups = new();

    private sealed class AimBackup
    {
        internal Vector2 MegatailLocal;

        internal bool HasMegatail;

        internal bool OffsetsReady;

        internal Vector2 SlotCanvas;

        internal Vector2 TailCanvas;
    }

    internal static void PinToArenaX(Creature? creature)
    {
        if (creature == null || !creature.IsAlive)
            return;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null || !GodotObject.IsInstanceValid(arena.Node) || !arena.Node.IsInsideTree())
            return;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            return;

        var tail = creatureNode.GetSpecialNode<Node2D>(MegatailPath);
        if (tail == null || !GodotObject.IsInstanceValid(tail) || tail.GetParent() is not Node2D visuals)
            return;

        var backup = Backups.GetOrCreateValue(creature);
        if (!backup.HasMegatail)
        {
            backup.MegatailLocal = tail.Position;
            backup.HasMegatail = true;
        }

        if (!backup.OffsetsReady && !TryCaptureRest(creatureNode, tail, backup))
            return;

        var boxX = ArenaCenterX(arena);
        var tooLeftX = boxX;
        var tooRightX = backup.TailCanvas.X + (boxX - backup.SlotCanvas.X);
        var playerX = TryPlayerCanvasX();
        var targetX = playerX != null
            ? backup.TailCanvas.X + (boxX - playerX.Value)
            : Mathf.Lerp(tooLeftX, tooRightX, 0.5f);

        var minX = Mathf.Min(tooLeftX, tooRightX) + 180f;
        var maxX = Mathf.Max(tooLeftX, tooRightX) - 180f;
        if (maxX > minX)
            targetX = Mathf.Clamp(targetX, minX, maxX);

        PlaceAtCanvas(tail, visuals, new Vector2(targetX, backup.TailCanvas.Y));
    }

    internal static void Release(Creature? creature)
    {
        if (creature == null)
            return;

        if (!Backups.TryGetValue(creature, out var backup))
            return;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        var tail = creatureNode?.GetSpecialNode<Node2D>(MegatailPath);
        if (tail != null && GodotObject.IsInstanceValid(tail) && backup.HasMegatail)
            tail.Position = backup.MegatailLocal;

        backup.HasMegatail = false;
        backup.OffsetsReady = false;
    }

    private static float ArenaCenterX(DanmakuArena arena)
    {
        var frame = arena.Node;
        return (frame.GetGlobalTransformWithCanvas() * new Vector2(frame.Size.X * 0.5f, 0f)).X;
    }

    private static float? TryPlayerCanvasX()
    {
        var player = LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState());
        var node = player?.Creature == null ? null : NCombatRoom.Instance?.GetCreatureNode(player.Creature);
        if (node == null || !GodotObject.IsInstanceValid(node))
            return null;

        var marker = node.GetNodeOrNull<Node2D>("%CenterPos");
        marker ??= node.FindChild("CenterPos", recursive: true, owned: false) as Node2D;
        if (marker == null || !GodotObject.IsInstanceValid(marker) || !marker.IsInsideTree())
            return null;

        return marker.GetGlobalTransformWithCanvas().Origin.X;
    }

    private static bool TryCaptureRest(NCreature creatureNode, Node2D tail, AimBackup backup)
    {
        tail.Position = backup.MegatailLocal;

        var slot = TrySlotCanvas(creatureNode);
        var tailCanvas = TryCanvas(tail);
        if (slot == null || tailCanvas == null)
            return false;

        backup.SlotCanvas = slot.Value;
        backup.TailCanvas = tailCanvas.Value;
        backup.OffsetsReady = true;
        return true;
    }

    private static void PlaceAtCanvas(Node2D node, Node2D parent, Vector2 canvas)
    {
        var xform = parent.GetGlobalTransformWithCanvas();
        if (Mathf.IsZeroApprox(xform.Determinant()))
            return;

        node.Position = xform.AffineInverse() * canvas;
    }

    private static Vector2? TrySlotCanvas(NCreature creatureNode)
    {
        if (creatureNode.GetSpecialNode<Node2D>(MegabladeSlotPath) is { } slot
            && GodotObject.IsInstanceValid(slot)
            && slot.IsInsideTree())
            return slot.GetGlobalTransformWithCanvas().Origin;

        if (creatureNode.FindChild("MegabladeSlotNode", recursive: true, owned: false) is CanvasItem found
            && GodotObject.IsInstanceValid(found)
            && found.IsInsideTree())
            return found.GetGlobalTransformWithCanvas().Origin;

        return null;
    }

    private static Vector2? TryCanvas(Node2D? node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || !node.IsInsideTree())
            return null;

        return node.GetGlobalTransformWithCanvas().Origin;
    }
}
