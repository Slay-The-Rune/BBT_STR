using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 移动原版 Spine 的 <c>MegatailSlotNode</c> 目标，保留镰刀网格和动画轨道。
/// </summary>
internal static class DanmakuVantomScytheAim
{
    private const string MegatailPath = "Visuals/MegatailSlotNode";

    private const string MegabladeSlotPath = "Visuals/MegabladeSlotNode";

    private const string TailTargetBone = "tail_target_bone";

    private const string BladeBone = "main_megablade";

    // 原版充能姿势从镰刀槽原点到刀尖长约 1040 Spine 单位。
    private const float BladeLengthSpineUnits = 1040f;

    private const float HoverClearancePx = 24f;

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

    /// <summary>横劈时让原版镰刀悬停。竖劈时只对准 X，Y 交给原版重击轨道。</summary>
    internal static void AlignBlade(Creature creature, DanmakuArena arena, float xInInterior, bool hovering)
    {
        if (!creature.IsAlive || !GodotObject.IsInstanceValid(arena.Interior))
            return;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        var tail = creatureNode?.GetSpecialNode<Node2D>(MegatailPath);
        var spine = creatureNode?.Visuals.SpineBody;
        if (tail == null || !GodotObject.IsInstanceValid(tail) || tail.GetParent() is not Node2D visuals
            || spine?.GetGlobalBoneTransform(TailTargetBone) is not { } targetPose
            || spine.GetGlobalBoneTransform(BladeBone) is not { } bladePose)
            return;

        var backup = Backups.GetOrCreateValue(creature);
        if (!backup.HasMegatail)
        {
            backup.MegatailLocal = tail.Position;
            backup.HasMegatail = true;
        }

        // 从同一帧的两个骨骼读位置，避免用尚未被 Spine 应用的 Node 位置累加误差。
        var canvas = visuals.GetCanvasTransform();
        var target = canvas * targetPose.Origin;
        var blade = canvas * bladePose.Origin;
        var destination = arena.Interior.GetGlobalTransformWithCanvas() * new Vector2(xInInterior, 0f);
        target.X += destination.X - blade.X;
        if (hovering)
        {
            var bladeLength = BladeLengthSpineUnits * visuals.GetGlobalTransformWithCanvas().Y.Length();
            target.Y += destination.Y - bladeLength - HoverClearancePx - blade.Y;
        }
        else
            target.Y = tail.GetGlobalTransformWithCanvas().Origin.Y;

        PlaceAtCanvas(tail, visuals, target);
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

    private static Vector2? TrySlotCanvas(NCreature creatureNode) =>
        FindBladeSlot(creatureNode)?.GetGlobalTransformWithCanvas().Origin;

    private static CanvasItem? FindBladeSlot(NCreature creatureNode)
    {
        if (creatureNode.GetSpecialNode<Node2D>(MegabladeSlotPath) is { } slot
            && GodotObject.IsInstanceValid(slot)
            && slot.IsInsideTree())
            return slot;

        if (creatureNode.FindChild("MegabladeSlotNode", recursive: true, owned: false) is CanvasItem found
            && GodotObject.IsInstanceValid(found)
            && found.IsInsideTree())
            return found;

        return null;
    }

    private static Vector2? TryCanvas(Node2D? node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || !node.IsInsideTree())
            return null;

        return node.GetGlobalTransformWithCanvas().Origin;
    }
}
