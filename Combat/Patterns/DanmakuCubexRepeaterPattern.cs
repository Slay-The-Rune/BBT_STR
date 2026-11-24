using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=21</c> 扫射（排出招式）：构装体移到框右外，上下快晃后按激光球切割的更大一侧扫射。
/// <c>d=0</c> 停留 0.9s 并预警将被扫区域；<c>d≥1</c> 同等等待但不播预警。
/// </summary>
internal static class DanmakuCubexRepeaterPattern
{
    internal const int PatternId = 21;

    internal const string LaserBonePath = "Visuals/LaserBone";

    private const int SweepRounds = 2;

    private const float ApproachSeconds = 0.45f;

    private const float ShakeSeconds = 1.4f;

    private const float HoldSeconds = 0.9f;

    /// <summary>正弦单程时长；端点速度为 0，中间仍很快。</summary>
    private const float ShakeHalfPeriodSeconds = 0.18f;

    /// <summary>未扫侧至少能放下灵魂（16）再留一点活动空隙。</summary>
    private const float MinSafeUnsweptFieldPx = 28f;

    /// <summary>停靠距顶/底至少占框高的这一比例，避免贴边扫满框。</summary>
    private const float MinRestInsetFraction = 0.2f;

    private const float MaxRestInsetFraction = 0.35f;

    private const float RestClampSlideSeconds = 0.15f;

    private const float RightOutsideMarginFieldPx = 64f;

    private const float LaserExtendWaitSeconds = 0.22f;

    private const float SweepSpeedFieldPxPerSec = 220f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, showWarning: true);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, showWarning: false);

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, bool showWarning)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        var visualRoot = creatureNode?.Visuals;
        var mover = visualRoot != null && GodotObject.IsInstanceValid(visualRoot)
            ? visualRoot.GetCurrentBody()
            : null;
        var laserBone = creatureNode?.GetSpecialNode<Node2D>(LaserBonePath);
        var homeVisualGlobal = mover != null && GodotObject.IsInstanceValid(mover)
            ? mover.GlobalPosition
            : (Vector2?)null;

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuCubexLaserBullet.ForceHorizontalLaser = true;

        try
        {
            if (!HasVisuals(mover, laserBone) || enemy.Creature.IsDead)
                return;

            var restField = new Vector2(bounds.End.X + RightOutsideMarginFieldPx, bounds.GetCenter().Y);
            await SlideLaserToFieldAsync(mover!, laserBone!, restField, ApproachSeconds);

            for (var round = 0; round < SweepRounds; round++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(mover, laserBone))
                    break;

                await ShakeVerticallyAsync(mover!, laserBone!, bounds, field, enemy);

                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(mover, laserBone))
                    break;

                var restX = TryGetLaserFieldX(laserBone!) ?? (bounds.End.X + RightOutsideMarginFieldPx);
                var laserY = ClampRestLaserY(
                    TryGetLaserFieldY(laserBone!) ?? bounds.GetCenter().Y,
                    bounds);
                var holdPos = new Vector2(restX, laserY);
                var currentY = TryGetLaserFieldY(laserBone!) ?? laserY;
                if (Mathf.Abs(currentY - laserY) > 1.5f)
                    await SlideLaserToFieldAsync(mover!, laserBone!, holdPos, RestClampSlideSeconds);
                else
                    SetLaserFieldPosition(mover!, laserBone!, holdPos);

                var sweepDown = ResolveSweepDown(laserBone!, bounds);

                if (showWarning)
                    await PlaySweepWarningAsync(bounds, laserY, sweepDown, mover!, laserBone!, holdPos, field, enemy);
                else
                    await HoldPinnedAsync(mover!, laserBone!, holdPos, HoldSeconds, field, enemy);

                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(mover, laserBone))
                    break;

                await FireAndSweepAsync(
                    enemy,
                    field,
                    bounds,
                    mover!,
                    laserBone!,
                    sweepDown,
                    damagePerBullet,
                    (uint)round);
            }
        }
        finally
        {
            DanmakuCubexLaserBullet.ForceHorizontalLaser = false;

            if (homeVisualGlobal != null && mover != null && GodotObject.IsInstanceValid(mover))
                await SlideVisualsGlobalAsync(mover, homeVisualGlobal.Value, ApproachSeconds);

            if (!enemy.Creature.IsDead)
                await CreatureCmd.TriggerAnim(enemy.Creature, "AttackEnd", 0f);

            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>激光球水平线横切可玩框，扫向面积更大的一侧；持平向下。</summary>
    internal static bool ResolveSweepDown(Node2D laserBone, Rect2 bounds)
    {
        var laserY = TryGetLaserFieldY(laserBone) ?? bounds.GetCenter().Y;
        var above = Mathf.Max(0f, laserY - bounds.Position.Y);
        var below = Mathf.Max(0f, bounds.End.Y - laserY);
        return below >= above;
    }

    /// <summary>
    /// 停靠高度：未扫侧须能放下灵魂（含激光半宽），且距顶/底不少于框高 20%。
    /// </summary>
    internal static float ClampRestLaserY(float laserY, Rect2 bounds)
    {
        GetLaserRestYRange(bounds, out var minY, out var maxY);
        return Mathf.Clamp(laserY, minY, maxY);
    }

    private static void GetLaserRestYRange(Rect2 bounds, out float minY, out float maxY)
    {
        var inset = ComputeRestInset(bounds);
        minY = bounds.Position.Y + inset;
        maxY = bounds.End.Y - inset;
        if (maxY > minY)
            return;

        var mid = bounds.GetCenter().Y;
        minY = mid - 1f;
        maxY = mid + 1f;
    }

    private static float ComputeRestInset(Rect2 bounds)
    {
        var inset = DanmakuCubexLaserBullet.ThicknessFieldPx * 0.5f + MinSafeUnsweptFieldPx;
        inset = Mathf.Max(inset, bounds.Size.Y * MinRestInsetFraction);
        return Mathf.Min(inset, bounds.Size.Y * MaxRestInsetFraction);
    }

    internal static Rect2 GetSweepRegion(Rect2 bounds, float laserFieldY, bool sweepDown)
    {
        if (sweepDown)
        {
            var top = Mathf.Clamp(laserFieldY, bounds.Position.Y, bounds.End.Y);
            return new Rect2(
                bounds.Position.X,
                top,
                bounds.Size.X,
                Mathf.Max(1f, bounds.End.Y - top));
        }

        var bottom = Mathf.Clamp(laserFieldY, bounds.Position.Y, bounds.End.Y);
        return new Rect2(
            bounds.Position.X,
            bounds.Position.Y,
            bounds.Size.X,
            Mathf.Max(1f, bottom - bounds.Position.Y));
    }

    private static async Task ShakeVerticallyAsync(
        Node2D visuals,
        Node2D laserBone,
        Rect2 bounds,
        DanmakuBulletField field,
        MonsterModel enemy)
    {
        GetLaserRestYRange(bounds, out var minY, out var maxY);

        var restX = TryGetLaserFieldX(laserBone) ?? (bounds.End.X + RightOutsideMarginFieldPx);
        if (!TryMapLaserFieldToVisualGlobal(visuals, laserBone, new Vector2(restX, minY), out var minVisual)
            || !TryMapLaserFieldToVisualGlobal(visuals, laserBone, new Vector2(restX, maxY), out var maxVisual))
            return;

        var keepX = visuals.GlobalPosition.X;
        var elapsed = 0f;
        var omega = Mathf.Tau / (ShakeHalfPeriodSeconds * 2f);
        var phase = (float)(Random.Shared.NextDouble() * Mathf.Tau);

        while (elapsed < ShakeSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(visuals, laserBone))
                return;

            // 余弦：端点速度为 0，避免三角波折返的生硬拐点。
            var u = 0.5f - 0.5f * Mathf.Cos(elapsed * omega + phase);
            visuals.GlobalPosition = new Vector2(keepX, Mathf.Lerp(minVisual.Y, maxVisual.Y, u));

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static async Task PlaySweepWarningAsync(
        Rect2 bounds,
        float laserY,
        bool sweepDown,
        Node2D visuals,
        Node2D laserBone,
        Vector2 holdPos,
        DanmakuBulletField field,
        MonsterModel enemy)
    {
        var region = GetSweepRegion(bounds, laserY, sweepDown);
        var warning = DanmakuExclamationWarning.PlayInArenaAsync(
            DanmakuExclamationWarning.ForRegion(region, HoldSeconds));
        var hold = HoldPinnedAsync(visuals, laserBone, holdPos, HoldSeconds, field, enemy);
        await Task.WhenAll(warning, hold);
    }

    private static async Task HoldPinnedAsync(
        Node2D visuals,
        Node2D laserBone,
        Vector2 holdPos,
        float seconds,
        DanmakuBulletField field,
        MonsterModel enemy)
    {
        SetLaserFieldPosition(visuals, laserBone, holdPos);
        await WaitSeconds(seconds, field, enemy);
    }

    private static async Task FireAndSweepAsync(
        MonsterModel enemy,
        DanmakuBulletField field,
        Rect2 bounds,
        Node2D visuals,
        Node2D laserBone,
        bool sweepDown,
        int damagePerBullet,
        uint round)
    {
        using var laserLayer = new DanmakuCubexLaserBullet.ForegroundLayer(laserBone);
        DanmakuCubexLaserBullet.FlattenLaser(laserBone, pinTargetingBone: false);
        await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0f);
        await WaitSeconds(LaserExtendWaitSeconds, field, enemy);
        DanmakuCubexLaserBullet.FlattenLaser(laserBone);

        if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(visuals, laserBone))
            return;

        var bullet = DanmakuCubexLaserBullet.Create(bounds, laserBone, damagePerBullet);
        try
        {
            field.SpawnAt(bullet, enemy, "cubex.repeater.beam", round);
            var restX = TryGetLaserFieldX(laserBone) ?? (bounds.End.X + RightOutsideMarginFieldPx);
            var targetY = sweepDown ? bounds.End.Y : bounds.Position.Y;
            var fieldY = TryGetLaserFieldY(laserBone) ?? targetY;
            var keepX = visuals.GlobalPosition.X;
            var offset = SnapshotLaserToVisualOffset(visuals, laserBone);

            while (IsFieldActive(field) && !enemy.Creature.IsDead && HasVisuals(visuals, laserBone))
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                DanmakuCubexLaserBullet.FlattenLaser(laserBone);

                if (Mathf.Abs(fieldY - targetY) <= 0.5f)
                {
                    ApplyLaserFieldY(visuals, keepX, offset, restX, targetY);
                    break;
                }

                var dt = await DanmakuFrameWait.NextDeltaAsync();
                fieldY = Mathf.MoveToward(fieldY, targetY, SweepSpeedFieldPxPerSec * dt);
                ApplyLaserFieldY(visuals, keepX, offset, restX, fieldY);
            }
        }
        finally
        {
            DanmakuCubexLaserBullet.DisposeWorldBeam(bullet);
            bullet.Consumed = true;

            if (!enemy.Creature.IsDead)
                await CreatureCmd.TriggerAnim(enemy.Creature, "AttackEnd", 0.15f);
        }
    }

    private static async Task SlideLaserToFieldAsync(
        Node2D visuals,
        Node2D laserBone,
        Vector2 fieldPoint,
        float seconds)
    {
        var targetGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint);
        if (targetGlobal == null || !GodotObject.IsInstanceValid(visuals) || !GodotObject.IsInstanceValid(laserBone))
            return;

        var delta = targetGlobal.Value - laserBone.GlobalPosition;
        await SlideVisualsGlobalAsync(visuals, visuals.GlobalPosition + delta, seconds);
    }

    private static async Task SlideVisualsGlobalAsync(Node2D visuals, Vector2 targetGlobal, float seconds)
    {
        if (!GodotObject.IsInstanceValid(visuals))
            return;

        if (seconds <= 0f)
        {
            visuals.GlobalPosition = targetGlobal;
            return;
        }

        var tween = visuals.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.SetEase(Tween.EaseType.InOut);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(visuals, "global_position", targetGlobal, seconds);
        await DanmakuFrameWait.WaitSecondsAsync(seconds);

        if (!GodotObject.IsInstanceValid(visuals))
            return;

        if (tween.IsRunning())
            tween.Kill();
        visuals.GlobalPosition = targetGlobal;
    }

    private static void SetLaserFieldPosition(Node2D visuals, Node2D laserBone, Vector2 fieldPoint)
    {
        if (!TryMapLaserFieldToVisualGlobal(visuals, laserBone, fieldPoint, out var targetVisual))
            return;

        visuals.GlobalPosition = targetVisual;
    }

    private static Vector2 SnapshotLaserToVisualOffset(Node2D visuals, Node2D laserBone) =>
        visuals.GlobalPosition - laserBone.GlobalPosition;

    private static bool TryMapLaserFieldToVisualGlobal(
        Node2D visuals,
        Node2D laserBone,
        Vector2 laserField,
        out Vector2 visualGlobal)
    {
        visualGlobal = default;
        if (!GodotObject.IsInstanceValid(visuals) || !GodotObject.IsInstanceValid(laserBone))
            return false;

        var laserGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(laserField);
        if (laserGlobal == null)
            return false;

        visualGlobal = laserGlobal.Value + SnapshotLaserToVisualOffset(visuals, laserBone);
        return true;
    }

    private static void ApplyLaserFieldY(Node2D visuals, float keepX, Vector2 offset, float laserFieldX, float laserFieldY)
    {
        var laserGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(new Vector2(laserFieldX, laserFieldY));
        if (laserGlobal == null || !GodotObject.IsInstanceValid(visuals))
            return;

        visuals.GlobalPosition = new Vector2(keepX, (laserGlobal.Value + offset).Y);
    }

    private static float? TryGetLaserFieldY(Node2D laserBone) =>
        GodotObject.IsInstanceValid(laserBone)
            ? DanmakuCoordBridge.TryGlobalToBulletField(laserBone.GlobalPosition)?.Y
            : null;

    private static float? TryGetLaserFieldX(Node2D laserBone) =>
        GodotObject.IsInstanceValid(laserBone)
            ? DanmakuCoordBridge.TryGlobalToBulletField(laserBone.GlobalPosition)?.X
            : null;

    private static async Task WaitSeconds(float seconds, DanmakuBulletField field, MonsterModel enemy)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool HasVisuals(Node2D? visuals, Node2D? laserBone) =>
        visuals != null && GodotObject.IsInstanceValid(visuals)
        && laserBone != null && GodotObject.IsInstanceValid(laserBone);

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
