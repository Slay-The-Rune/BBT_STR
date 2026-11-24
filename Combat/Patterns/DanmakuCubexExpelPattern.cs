using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=22</c> 跟魂锁定（重复轰击招式）：构装体停在框右外，激光球跟魂 Y 后锁定，打 5 发原版细激光。
/// <c>d=0</c> 跟魂/锁定匀速；<c>d≥1</c> 每发跟魂与锁定各自快慢刀。
/// </summary>
internal static class DanmakuCubexExpelPattern
{
    internal const int PatternId = 22;

    internal const string LaserBonePath = "Visuals/LaserBone";

    private const int ShotCount = 5;

    private const float ApproachSeconds = 0.45f;

    private const float TrackSeconds = 0.55f;

    private const float HoldSeconds = 0.2f;

    /// <summary>强化档快刀跟魂。</summary>
    private const float TrackFastSeconds = 0.42f;

    /// <summary>强化档慢刀跟魂。</summary>
    private const float TrackSlowSeconds = 0.72f;

    /// <summary>强化档快刀锁定。</summary>
    private const float HoldFastSeconds = 0.14f;

    /// <summary>强化档慢刀锁定。</summary>
    private const float HoldSlowSeconds = 0.35f;

    private const float LaserExtendWaitSeconds = 0.22f;

    private const float BeamSeconds = 0.8f;

    private const float RetractHoldSeconds = 0.2f;

    private const float RightOutsideMarginFieldPx = 64f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, mixCadence: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, mixCadence: true);

    private readonly record struct ShotCadence(float TrackSeconds, float HoldSeconds);

    private static ShotCadence[] BuildCadences(MonsterModel enemy, bool mixCadence)
    {
        if (!mixCadence)
        {
            var even = new ShotCadence(TrackSeconds, HoldSeconds);
            return [even, even, even, even, even];
        }

        var tracks = new[] { TrackFastSeconds, TrackSlowSeconds, TrackFastSeconds, TrackSlowSeconds, TrackFastSeconds };
        var holds = new[] { HoldSlowSeconds, HoldFastSeconds, HoldSlowSeconds, HoldFastSeconds, HoldSlowSeconds };
        var run = RunManager.Instance?.DebugOnlyGetState();
        var seed = unchecked((run?.Rng.Seed ?? 0UL)
            + (ulong)(run?.TotalFloor ?? 0) * 7919UL
            + (ulong)enemy.CombatState.RoundNumber * 104729UL
            + (enemy.Creature.CombatId ?? 0u)
            + (DanmakuBulletNetworkState.PatternEmission?.Sequence ?? 0u) * 65537UL);
        var rng = new Rng(seed, "bbt_str_cubex_expel_cadence");
        Shuffle(tracks, rng);
        Shuffle(holds, rng);

        var cadences = new ShotCadence[ShotCount];
        for (var i = 0; i < ShotCount; i++)
            cadences[i] = new ShotCadence(tracks[i], holds[i]);

        return cadences;
    }

    private static void Shuffle(float[] values, Rng rng)
    {
        for (var i = values.Length - 1; i > 0; i--)
        {
            var j = rng.NextInt(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, bool mixCadence)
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

            var cadences = BuildCadences(enemy, mixCadence);
            for (var shot = 0; shot < ShotCount; shot++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(mover, laserBone))
                    break;

                var cadence = cadences[shot];
                await TrackSoulThenLockAsync(mover!, laserBone!, bounds, field, enemy, cadence.TrackSeconds);

                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(mover, laserBone))
                    break;

                var restX = TryGetLaserFieldX(laserBone!) ?? (bounds.End.X + RightOutsideMarginFieldPx);
                var lockY = ClampLaserY(TryGetLaserFieldY(laserBone!) ?? bounds.GetCenter().Y, bounds);
                var holdPos = new Vector2(restX, lockY);
                var keepX = mover!.GlobalPosition.X;
                var offset = SnapshotLaserToVisualOffset(mover, laserBone!);
                PinLaser(mover, laserBone!, keepX, offset, holdPos);

                await PlayLineWarningAsync(
                    bounds,
                    lockY,
                    mover,
                    laserBone!,
                    keepX,
                    offset,
                    holdPos,
                    cadence.HoldSeconds,
                    field,
                    enemy);

                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(mover, laserBone))
                    break;

                await FireLockedBeamAsync(
                    enemy,
                    field,
                    bounds,
                    mover!,
                    laserBone!,
                    keepX,
                    offset,
                    holdPos,
                    damagePerBullet,
                    (uint)shot);
            }
        }
        finally
        {
            DanmakuCubexLaserBullet.ForceHorizontalLaser = false;
            DanmakuCubexLaserBullet.HoldLaserExtended = false;

            if (homeVisualGlobal != null && mover != null && GodotObject.IsInstanceValid(mover))
                await SlideVisualsGlobalAsync(mover, homeVisualGlobal.Value, ApproachSeconds);

            if (!enemy.Creature.IsDead)
                await CreatureCmd.TriggerAnim(enemy.Creature, "AttackEnd", 0f);

            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static float ClampLaserY(float laserY, Rect2 bounds)
    {
        var half = DanmakuCubexLaserBullet.ThicknessFieldPx * 0.5f;
        var minY = bounds.Position.Y + half;
        var maxY = bounds.End.Y - half;
        if (maxY < minY)
            return bounds.GetCenter().Y;

        return Mathf.Clamp(laserY, minY, maxY);
    }

    private static Rect2 GetLineRegion(Rect2 bounds, float laserY)
    {
        var thickness = DanmakuCubexLaserBullet.ThicknessFieldPx;
        var top = Mathf.Clamp(laserY - thickness * 0.5f, bounds.Position.Y, bounds.End.Y);
        var bottom = Mathf.Clamp(laserY + thickness * 0.5f, bounds.Position.Y, bounds.End.Y);
        return new Rect2(
            bounds.Position.X,
            top,
            bounds.Size.X,
            Mathf.Max(1f, bottom - top));
    }

    private static async Task TrackSoulThenLockAsync(
        Node2D visuals,
        Node2D laserBone,
        Rect2 bounds,
        DanmakuBulletField field,
        MonsterModel enemy,
        float trackSeconds)
    {
        var restX = TryGetLaserFieldX(laserBone) ?? (bounds.End.X + RightOutsideMarginFieldPx);
        var currentY = ClampLaserY(TryGetLaserFieldY(laserBone) ?? bounds.GetCenter().Y, bounds);
        var keepX = visuals.GlobalPosition.X;
        var offset = SnapshotLaserToVisualOffset(visuals, laserBone);
        var catchUpSpeed = Mathf.Max(bounds.Size.Y / Mathf.Max(trackSeconds, 0.08f), 400f);

        var elapsed = 0f;
        while (elapsed < trackSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(visuals, laserBone))
                return;

            var dt = await DanmakuFrameWait.NextDeltaAsync();
            var soulY = ClampLaserY(ReadSoulFieldY(bounds), bounds);
            currentY = Mathf.MoveToward(currentY, soulY, catchUpSpeed * dt);
            PinLaser(visuals, laserBone, keepX, offset, new Vector2(restX, currentY));
            elapsed += dt;
        }

        if (!HasVisuals(visuals, laserBone))
            return;

        var lockY = ClampLaserY(ReadSoulFieldY(bounds), bounds);
        PinLaser(visuals, laserBone, keepX, offset, new Vector2(restX, lockY));
    }

    private static float ReadSoulFieldY(Rect2 bounds)
    {
        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return bounds.GetCenter().Y;

        return soul.GetTrailSampleCenter().Y;
    }

    private static async Task PlayLineWarningAsync(
        Rect2 bounds,
        float laserY,
        Node2D visuals,
        Node2D laserBone,
        float keepX,
        Vector2 offset,
        Vector2 holdPos,
        float holdSeconds,
        DanmakuBulletField field,
        MonsterModel enemy)
    {
        var warning = DanmakuExclamationWarning.PlayInArenaAsync(
            DanmakuExclamationWarning.ForRegion(GetLineRegion(bounds, laserY), holdSeconds));
        var hold = HoldPinnedAsync(visuals, laserBone, keepX, offset, holdPos, holdSeconds, field, enemy);
        await Task.WhenAll(warning, hold);
    }

    private static async Task HoldPinnedAsync(
        Node2D visuals,
        Node2D laserBone,
        float keepX,
        Vector2 offset,
        Vector2 holdPos,
        float seconds,
        DanmakuBulletField field,
        MonsterModel enemy)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(visuals, laserBone))
                return;

            PinLaser(visuals, laserBone, keepX, offset, holdPos);
            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static async Task FireLockedBeamAsync(
        MonsterModel enemy,
        DanmakuBulletField field,
        Rect2 bounds,
        Node2D visuals,
        Node2D laserBone,
        float keepX,
        Vector2 offset,
        Vector2 holdPos,
        int damagePerBullet,
        uint shot)
    {
        using var laserLayer = new DanmakuCubexLaserBullet.ForegroundLayer(laserBone);
        DanmakuCubexLaserBullet.HoldLaserExtended = true;
        DanmakuCubexLaserBullet.FlattenLaser(laserBone, pinTargetingBone: false);
        await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0f);
        await HoldPinnedAsync(visuals, laserBone, keepX, offset, holdPos, LaserExtendWaitSeconds, field, enemy);
        DanmakuCubexLaserBullet.FlattenLaser(laserBone);

        if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(visuals, laserBone))
        {
            DanmakuCubexLaserBullet.HoldLaserExtended = false;
            return;
        }

        var bullet = DanmakuCubexLaserBullet.Create(bounds, laserBone, damagePerBullet);
        try
        {
            field.SpawnAt(bullet, enemy, "cubex.expel.beam", shot);
            var elapsed = 0f;
            while (elapsed < BeamSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead || !HasVisuals(visuals, laserBone))
                    break;

                PinLaser(visuals, laserBone, keepX, offset, holdPos);
                DanmakuCubexLaserBullet.FlattenLaser(laserBone);
                elapsed += await DanmakuFrameWait.NextDeltaAsync();
            }
        }
        finally
        {
            DanmakuCubexLaserBullet.DisposeWorldBeam(bullet);
            bullet.Consumed = true;

            DanmakuCubexLaserBullet.HoldLaserExtended = false;
            DanmakuCubexLaserBullet.RetractNow(laserBone);

            if (!enemy.Creature.IsDead)
                await CreatureCmd.TriggerAnim(enemy.Creature, "AttackEnd", 0f);

            await HoldPinnedAsync(
                visuals,
                laserBone,
                keepX,
                offset,
                holdPos,
                RetractHoldSeconds,
                field,
                enemy);
        }
    }

    private static void PinLaser(
        Node2D visuals,
        Node2D laserBone,
        float keepX,
        Vector2 offset,
        Vector2 laserField)
    {
        if (!GodotObject.IsInstanceValid(visuals) || !GodotObject.IsInstanceValid(laserBone))
            return;

        var laserGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(laserField);
        if (laserGlobal == null)
            return;

        visuals.GlobalPosition = new Vector2(keepX, (laserGlobal.Value + offset).Y);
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

    private static Vector2 SnapshotLaserToVisualOffset(Node2D visuals, Node2D laserBone) =>
        visuals.GlobalPosition - laserBone.GlobalPosition;

    private static float? TryGetLaserFieldY(Node2D laserBone) =>
        GodotObject.IsInstanceValid(laserBone)
            ? DanmakuCoordBridge.TryGlobalToBulletField(laserBone.GlobalPosition)?.Y
            : null;

    private static float? TryGetLaserFieldX(Node2D laserBone) =>
        GodotObject.IsInstanceValid(laserBone)
            ? DanmakuCoordBridge.TryGlobalToBulletField(laserBone.GlobalPosition)?.X
            : null;

    private static bool HasVisuals(Node2D? visuals, Node2D? laserBone) =>
        visuals != null && GodotObject.IsInstanceValid(visuals)
        && laserBone != null && GodotObject.IsInstanceValid(laserBone);

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
