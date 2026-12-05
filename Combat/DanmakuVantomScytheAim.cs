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
    private const string ChargeTrack = "_tracks/charge_up_3";
    private const string ChargedTrack = "_tracks/charged_3";
    private const float MaxCorrectionPx = 120f;
    // 刀尖沿 main_megablade 的局部 +X 轴伸出，世界位置随原版挥刀姿势变化。
    private static readonly Vector2 BladeTip = new(1020f, 0f);

    private static readonly ConditionalWeakTable<Creature, AimBackup> Backups = new();

    private sealed record AimBackup(Node2D Tail, Vector2 Position, MegaSprite Spine)
    {
        internal Callable? TrackAim { get; set; }
    }

    internal static void TrackChargedBlade(Creature creature)
    {
        if (GetAim(creature) is not { TrackAim: null } aim)
            return;

        // 蓄力动画的刀尖每帧都在移动，等 Spine 解算后再对准下一次肢解的战斗框。
        var trackAim = Callable.From<GodotObject>(_ =>
        {
            if (!creature.IsAlive || DanmakuArenaHost.Arena == null)
            {
                Release(creature);
                return;
            }

            using var state = aim.Spine.TryGetAnimationState();
            var track = state?.GetCurrentAnimationName(1);
            if (track == ChargedTrack)
                PinToArenaX(creature, float.PositiveInfinity);
            else if (track == ChargeTrack)
                PinToArenaX(creature);
        });
        if (aim.Spine.ConnectWorldTransformsChanged(trackAim) == Error.Ok)
            aim.TrackAim = trackAim;
    }

    private static AimBackup? GetAim(Creature? creature)
    {
        if (creature == null || !creature.IsAlive)
            return null;
        if (Backups.TryGetValue(creature, out var aim) && GodotObject.IsInstanceValid(aim.Tail))
            return aim;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode?.GetSpecialNode<Node2D>(MegatailPath) is not { } tail
            || !GodotObject.IsInstanceValid(tail) || !tail.IsInsideTree()
            || creatureNode.Visuals.SpineBody is not { } spine)
            return null;

        aim = new AimBackup(tail, tail.Position, spine);
        Backups.AddOrUpdate(creature, aim);
        return aim;
    }

    internal static void PinToArenaX(Creature? creature) => PinToArenaX(creature, MaxCorrectionPx);

    private static void PinToArenaX(Creature? creature, float maxCorrection)
    {
        if (DanmakuArenaHost.Arena is not { } arena || GetAim(creature) is not { } aim
            || aim.Tail.GetParent() is not Node2D visuals
            || aim.Spine.GetGlobalBoneTransform(TailTargetBone) is not { } solvedTarget
            || aim.Spine.GetGlobalBoneTransform(BladeBone) is not { } blade)
            return;

        var toCanvas = visuals.GetGlobalTransformWithCanvas();
        var pixelsPerUnit = toCanvas.X.X;
        if (Mathf.IsZeroApprox(pixelsPerUnit))
            return;

        var center = arena.Interior.GetGlobalTransformWithCanvas() * arena.BulletCoordinateBounds.GetCenter();
        var tipX = (visuals.GetCanvasTransform() * (blade * BladeTip)).X;
        var error = Mathf.Clamp(center.X - tipX, -maxCorrection, maxCorrection);
        // 两根骨骼来自同一帧，重复调用不会把尚未生效的修正叠加到目标上。
        var targetLocal = visuals.ToLocal(solvedTarget.Origin);
        aim.Tail.Position = aim.Tail.Position with { X = targetLocal.X + error / pixelsPerUnit };
    }

    internal static void Release(Creature? creature)
    {
        if (creature != null && Backups.TryGetValue(creature, out var backup))
        {
            Backups.Remove(creature);
            if (backup.TrackAim is { } trackAim && GodotObject.IsInstanceValid(backup.Spine.BoundObject))
                backup.Spine.DisconnectWorldTransformsChanged(trackAim);
            if (GodotObject.IsInstanceValid(backup.Tail))
                backup.Tail.Position = backup.Position;
        }
    }

    internal static SpinScythe? TakeForSpin(Creature creature, Control space)
    {
        Release(creature);
        var node = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (node?.Visuals.SpineBody is not { } spine || spine.BoundObject is not Node2D visuals
            || node.GetSpecialNode<Node2D>(MegatailPath) is not { } tail
            || spine.TryGetAnimationState() is not { } state)
            return null;

        using (state)
        {
            var initialTip = state.GetCurrentAnimationName(1) == ChargedTrack
                && spine.GetGlobalBoneTransform(BladeBone) is { } blade
                ? space.GetGlobalTransformWithCanvas().AffineInverse() * (visuals.GetCanvasTransform() * (blade * BladeTip))
                : (Vector2?)null;
            if (initialTip == null)
                state.SetAnimation(ChargedTrack, loop: true, 1);
            using var track = state.GetCurrent(1);
            track?.SetTimeScale(0f);
            var scythe = new SpinScythe(creature, spine, visuals, tail, space, initialTip);
            // 长镰越过实心框底色时仍看得见，灵魂在更高层。
            visuals.ZAsRelative = false;
            visuals.ZIndex = 1;
            return scythe;
        }
    }

    internal sealed class SpinScythe(
        Creature creature, MegaSprite spine, Node2D visuals, Node2D tail, Control space, Vector2? initialTip) : IDisposable
    {
        private readonly Transform2D _rest = tail.Transform;
        private readonly bool _relativeZ = visuals.ZAsRelative;
        private readonly int _restZ = visuals.ZIndex;

        internal Vector2? InitialTip { get; } = initialTip;

        internal void Pose(Vector2 tip, float roll = 0f)
        {
            if (!GodotObject.IsInstanceValid(tail)
                || spine.GetGlobalBoneTransform(TailTargetBone) is not { } solvedTarget
                || spine.GetGlobalBoneTransform(BladeBone) is not { } blade)
                return;

            // 整条长镰跟随这根控制骨。用上一帧解算的相对刀尖反推控制骨的位置。
            var bladeInTail = solvedTarget.AffineInverse() * (blade * BladeTip);
            var tipInSpine = visuals.GetGlobalTransformWithCanvas().AffineInverse()
                * (space.GetGlobalTransformWithCanvas() * tip);
            var pose = _rest.RotatedLocal(roll);
            pose.Origin = tipInSpine - pose.BasisXform(bladeInTail);
            tail.Transform = pose;
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(tail))
                tail.Transform = _rest;
            if (!GodotObject.IsInstanceValid(visuals))
                return;

            visuals.ZAsRelative = _relativeZ;
            visuals.ZIndex = _restZ;
            if (!creature.IsAlive)
                return;

            using var state = spine.TryGetAnimationState();
            state?.SetAnimation("_tracks/charged_0", loop: true, 1);
        }
    }
}
