using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=70</c> <c>d=0</c> 感染：首次从下往上均匀裁剪揭开 overlay 并长出隐形框；
/// 盖满后掉蛆。本场第二次起只掉蛆。
/// </summary>
internal static class DanmakuPhrogInfectPattern
{
    internal const int PatternId = 70;

    private const int ClipSteps = 12;

    private const float ClipStepSeconds = 0.1f;

    private const float JumpSeconds = 0.35f;

    private const float MaggotWaveIntervalSeconds = 0.2f;

    private const float MaggotDrainSeconds = 2.6f;

    private const float LandShiftPx = 52f;

    private static readonly int[] MaggotWaves = [1, 2, 3, 3, 3, 3, 3, 3, 3];

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet);

    private static async Task RunCoreAsync(MonsterModel enemy, int _)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        DanmakuPhrogInfectionHost.EnsureAttached(arena, enemy);
        field.BeginSimulation(enemy, arena.LocalSoul);

        var perch = DanmakuPhrogInfectionHost.HasCoveredThisCombat
            ? null
            : CapturePerch(enemy);
        var arenaPressed = false;

        try
        {
            if (DanmakuPhrogInfectionHost.HasCoveredThisCombat)
            {
                DanmakuPhrogInfectionHost.CompleteCover(arena);
            }
            else
            {
                await JumpToPerchAsync(perch, arena);
                LandOnArena(arena, perch);
                arenaPressed = true;
                await RiseCoverAsync(arena, field, enemy, perch);
                DanmakuPhrogInfectionHost.CompleteCover(arena);
            }

            if (arenaPressed)
            {
                ReleaseArena(arena);
                arenaPressed = false;
            }

            await RestorePerchAsync(perch);

            await DropMaggotsAsync(field, bounds, enemy);
        }
        finally
        {
            if (arenaPressed)
            {
                ReleaseArena(arena);
                arenaPressed = false;
            }

            await RestorePerchAsync(perch);

            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RiseCoverAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        MonsterModel enemy,
        PerchState? perch)
    {
        var outerH = arena.OuterSize.Y;
        var castElapsed = 0.75f;
        if (!enemy.Creature.IsDead)
        {
            PlayCast(enemy);
            SfxCmdPlayCast(enemy);
        }

        for (var step = 1; step <= ClipSteps; step++)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                break;

            DanmakuPhrogInfectionHost.SetRevealOuterPx(arena, outerH * (step / (float)ClipSteps));

            var elapsed = 0f;
            while (elapsed < ClipStepSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                var dt = await DanmakuFrameWait.NextDeltaAsync();
                elapsed += dt;
                SnapPerchToArena(perch, arena);
                castElapsed += dt;
                if (castElapsed >= 0.75f && perch != null && !enemy.Creature.IsDead)
                {
                    castElapsed = 0f;
                    PlayCast(enemy);
                }
            }
        }
    }

    private static async Task DropMaggotsAsync(DanmakuBulletField field, Rect2 bounds, MonsterModel enemy)
    {
        var variant = 0;
        foreach (var count in MaggotWaves)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            for (var i = 0; i < count; i++)
            {
                SpawnMaggot(field, bounds, enemy, variant);
                variant = 1 - variant;
            }

            var elapsed = 0f;
            while (elapsed < MaggotWaveIntervalSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field))
                    return;

                elapsed += await DanmakuFrameWait.NextDeltaAsync();
            }
        }

        var drain = 0f;
        while (drain < MaggotDrainSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                return;

            drain += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static void SpawnMaggot(DanmakuBulletField field, Rect2 bounds, MonsterModel enemy, int variant) =>
        DanmakuMaggotBullet.SpawnFallingFromTop(field, bounds, enemy, variant);

    private static PerchState? CapturePerch(MonsterModel enemy)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        var visualRoot = creatureNode?.Visuals;
        var body = visualRoot != null && GodotObject.IsInstanceValid(visualRoot)
            ? visualRoot.GetCurrentBody()
            : null;
        if (body == null || !GodotObject.IsInstanceValid(body))
            return null;

        return new PerchState(
            body,
            body.GlobalPosition,
            body.Scale,
            body.Position,
            visualRoot!.Bounds?.Size ?? new Vector2(504f, 480f));
    }

    private static async Task JumpToPerchAsync(PerchState? perch, DanmakuArena arena)
    {
        if (perch == null || !GodotObject.IsInstanceValid(perch.Body))
            return;

        var span = Mathf.Max(perch.BoundsSize.X, perch.BoundsSize.Y);
        if (span <= 1f)
            span = 504f;

        var targetScale = perch.HomeScale * (DanmakuArena.ArenaSize / span);
        var topCenter = ComputePerchGlobal(arena, perch);
        var tween = perch.Body.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.SetEase(Tween.EaseType.Out);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(perch.Body, "global_position", topCenter, JumpSeconds);
        tween.Parallel().TweenProperty(perch.Body, "scale", targetScale, JumpSeconds);
        await DanmakuFrameWait.WaitSecondsAsync(JumpSeconds);

        if (!GodotObject.IsInstanceValid(perch.Body))
            return;

        if (tween.IsRunning())
            tween.Kill();
        perch.Body.Scale = targetScale;
        SnapPerchToArena(perch, arena);
    }

    private static void LandOnArena(DanmakuArena arena, PerchState? perch)
    {
        SnapPerchToArena(perch, arena);
        DanmakuCombatSounds.PlayPhrogLandImpact();
        DanmakuArenaShift.ApplyVerticalShift(arena, LandShiftPx);
        SnapPerchToArena(perch, arena);
    }

    private static void ReleaseArena(DanmakuArena arena) =>
        DanmakuArenaShift.ApplyVerticalShift(arena, -LandShiftPx);

    private static Vector2 ComputePerchGlobal(DanmakuArena arena, PerchState perch)
    {
        var parent = perch.Body.GetParent() as Node2D;
        var parentScaleY = parent != null && GodotObject.IsInstanceValid(parent) ? parent.Scale.Y : 1f;
        var arenaTop = arena.Node.GlobalPosition + new Vector2(arena.OuterSize.X * 0.5f, 0f);
        return new Vector2(arenaTop.X, arenaTop.Y + perch.HomeLocal.Y * parentScaleY);
    }

    private static void SnapPerchToArena(PerchState? perch, DanmakuArena arena)
    {
        if (perch == null || perch.Restored || !GodotObject.IsInstanceValid(perch.Body))
            return;

        perch.Body.GlobalPosition = ComputePerchGlobal(arena, perch);
    }

    private static async Task RestorePerchAsync(PerchState? perch)
    {
        if (perch == null || perch.Restored || !GodotObject.IsInstanceValid(perch.Body))
            return;

        perch.Restored = true;
        var tween = perch.Body.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.SetEase(Tween.EaseType.InOut);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(perch.Body, "global_position", perch.HomeGlobal, JumpSeconds);
        tween.Parallel().TweenProperty(perch.Body, "scale", perch.HomeScale, JumpSeconds);
        await DanmakuFrameWait.WaitSecondsAsync(JumpSeconds);

        if (!GodotObject.IsInstanceValid(perch.Body))
            return;

        if (tween.IsRunning())
            tween.Kill();
        perch.Body.Scale = perch.HomeScale;
        perch.Body.GlobalPosition = perch.HomeGlobal;
    }

    private static void PlayCast(MonsterModel enemy) =>
        _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0f);

    private static void SfxCmdPlayCast(MonsterModel enemy)
    {
        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_cast");
    }

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;

    private sealed class PerchState(Node2D body, Vector2 homeGlobal, Vector2 homeScale, Vector2 homeLocal, Vector2 boundsSize)
    {
        internal Node2D Body { get; } = body;

        internal Vector2 HomeGlobal { get; } = homeGlobal;

        internal Vector2 HomeScale { get; } = homeScale;

        internal Vector2 HomeLocal { get; } = homeLocal;

        internal Vector2 BoundsSize { get; } = boundsSize;

        internal bool Restored { get; set; }
    }
}
