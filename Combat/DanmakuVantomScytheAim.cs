using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 用 Spine 已解算的刀尖位置校正 IK 目标，让镰刀跟随本机战斗框的竖切中心线。
/// </summary>
internal static class DanmakuVantomScytheAim
{
    private const string MegatailPath = "Visuals/MegatailSlotNode";

    private const string TailTargetBone = "tail_target_bone";
    private const string BladeBone = "main_megablade";
    private const float MaxCorrectionPx = 120f;
    // 刀尖沿 main_megablade 的局部 +X 轴伸出，世界位置随原版挥刀姿势变化。
    private static readonly Vector2 BladeTip = new(1020f, 0f);

    private static readonly ConditionalWeakTable<Creature, AimBackup> Backups = new();

    private sealed record AimBackup(Node2D Tail, Vector2 Position);

    internal static void PinToArenaX(Creature? creature)
    {
        if (creature == null || !creature.IsAlive)
            return;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode?.GetSpecialNode<Node2D>(MegatailPath) is not { } tail
            || !GodotObject.IsInstanceValid(tail) || !tail.IsInsideTree()
            || tail.GetParent() is not Node2D visuals
            || creatureNode.Visuals.SpineBody is not { } spine
            || spine.GetGlobalBoneTransform(TailTargetBone) is not { } solvedTarget
            || spine.GetGlobalBoneTransform(BladeBone) is not { } blade)
            return;

        var toCanvas = visuals.GetGlobalTransformWithCanvas();
        var pixelsPerUnit = toCanvas.X.X;
        if (Mathf.IsZeroApprox(pixelsPerUnit))
            return;

        if (!Backups.TryGetValue(creature, out _))
            Backups.Add(creature, new AimBackup(tail, tail.Position));

        var center = arena.Interior.GetGlobalTransformWithCanvas() * arena.BulletCoordinateBounds.GetCenter();
        var tipX = (visuals.GetCanvasTransform() * (blade * BladeTip)).X;
        var error = Mathf.Clamp(center.X - tipX, -MaxCorrectionPx, MaxCorrectionPx);
        // 两根骨骼来自同一帧，重复调用不会把尚未生效的修正叠加到目标上。
        var targetLocal = visuals.ToLocal(solvedTarget.Origin);
        tail.Position = tail.Position with { X = targetLocal.X + error / pixelsPerUnit };
    }

    internal static void Release(Creature? creature)
    {
        if (creature != null && Backups.TryGetValue(creature, out var backup))
        {
            Backups.Remove(creature);
            if (GodotObject.IsInstanceValid(backup.Tail))
                backup.Tail.Position = backup.Position;
        }
    }

    internal static IDisposable? HideIdleTailHook(Creature creature)
    {
        var spine = NCombatRoom.Instance?.GetCreatureNode(creature)?.Visuals.SpineBody;
        using var skeleton = spine?.GetSkeleton();
        var hook = skeleton?.FindSlot("tail_hook");
        return spine != null && hook != null ? new HiddenTailHook(spine.BoundObject, hook) : null;
    }

    private sealed class HiddenTailHook : IDisposable
    {
        private static readonly StringName PoseChanged = "world_transforms_changed";
        private readonly GodotObject _spine;
        private readonly MegaSlot _hook;
        private readonly Callable _hide;
        private Variant _attachment;

        internal HiddenTailHook(GodotObject spine, MegaSlot hook)
        {
            _spine = spine;
            _hook = hook;
            _hide = Callable.From<GodotObject>(_ => Hide());
            _spine.Connect(PoseChanged, _hide);
            Hide();
        }

        private void Hide()
        {
            var attachment = _hook.BoundObject.Call("get_attachment");
            if (attachment.AsGodotObject() == null)
                return;

            // 尾刃的原版溶解材质会自行输出颜色，槽的透明度无法把它隐藏。
            _attachment = attachment;
            _hook.BoundObject.Call("set_attachment", default(Variant));
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_spine))
            {
                if (_spine.IsConnected(PoseChanged, _hide))
                    _spine.Disconnect(PoseChanged, _hide);
                if (_attachment.AsGodotObject() != null)
                    _hook.BoundObject.Call("set_attachment", _attachment);
            }
            _hook.Dispose();
        }
    }
}
