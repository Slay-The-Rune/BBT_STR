using System.Collections.Generic;
using System.Linq;
using BBT_STR.Patches;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=60</c> 肢解：BoxSplitter 竖切。
/// <c>d=1</c> 竖切后再鞭打转框、沿竖直对角线斜斩；<c>d=2</c> 全部出框后再一起瞄准射出。
/// </summary>
internal static class DanmakuVantomDismemberPattern
{
    internal const int PatternId = 60;

    private const float StartInvulnSeconds = 0.4f;

    private const float WarnSeconds = 1f;

    private const float SplitWaitSeconds = 5f / 30f;

    private const float OpenSeconds = 0.5f;

    private const float ToothActivateSeconds = 7f / 30f;

    private const float HoldSeconds = 0.85f;

    private const float SlashHalfWidthPx = 14f;

    private const float HomingChaseSeconds = 4.2f;

    private const float BoxSpinSeconds = 0.45f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        enemy is Vantom vantom && !VantomDanmakuMoves.HasDismembered(vantom)
            ? DanmakuVantomFirstDismemberPattern.RunAsync(vantom)
            : RunCoreAsync(enemy, damagePerBullet, difficulty: 0);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, difficulty: 1);

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, difficulty: 2);

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, int difficulty)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        if (arena.SplitSouls is { } soulSplit)
        {
            await RunInSplitBoxesAsync(enemy, arena, soulSplit, damagePerBullet, difficulty);
            return;
        }

        var homeAfterExit = difficulty >= 2;
        var waitForAllExit = difficulty >= 2;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuInvulnerability.GrantSouls(arena.Souls, StartInvulnSeconds);
        DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);

        var rng = new Rng(
            unchecked((uint)StringHelper.GetDeterministicHashCode(enemy.Id.Entry) + 60u * 17u + (uint)difficulty * 7919u),
            $"bbt_str_vantom_dismember_{difficulty}");
        var mid = bounds.GetCenter().X;
        var seamX = Mathf.Clamp(mid + rng.NextFloat(-16f, 16f), 48f, bounds.Size.X - 48f);
        var warnAngle = (rng.NextInt(0, 2) == 0 ? -90f : 90f) + rng.NextFloat(-12f, 12f);
        var spinFlip = rng.NextInt(0, 2) == 0 ? -1f : 1f;
        var split = new DanmakuVantomBoxSplitHost(arena, seamX, warnAngle, spinFlip);
        var splitOwned = true;
        DanmakuVantomDiamondBoxHost? diamond = null;
        var teeth = new List<DanmakuBullet>();
        try
        {
            split.BeginWarning();
            await WaitTicking(WarnSeconds, field, enemy, split.Tick);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            await PlaySlashAsync(
                enemy,
                arena,
                damagePerBullet,
                seamX,
                settleChargedIdle: difficulty != 1,
                setClimaxMusic: difficulty != 1,
                split.Slash);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            await WaitTicking(SplitWaitSeconds, field, enemy, split.Tick);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            DanmakuCombatSounds.PlayKnightBoxBreak();
            split.BeginSplit();
            field.ConfigureBounds(new Rect2(
                -split.MaxDistance,
                0f,
                bounds.Size.X + split.MaxDistance * 2f,
                bounds.Size.Y));
            SpawnTeeth(field, enemy, bounds, seamX, rng, teeth, damagePerBullet, homeAfterExit, waitForAllExit, arena.LocalSoul);
            DanmakuCombatSounds.PlayChargeShotFire();

            await OpenAndSprayAsync(field, enemy, split, teeth, OpenSeconds);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            await WaitTicking(HoldSeconds, field, enemy, split.Tick);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            await AnimateDistanceAsync(
                split.MaxDistance,
                0f,
                OpenSeconds,
                EaseInCubic,
                field,
                enemy,
                split);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            split.SetDistance(0f);
            DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 0.7f);
            await WaitTicking(0.12f, field, enemy, split.Tick);
            if (difficulty == 1 && IsFieldActive(field) && !enemy.Creature.IsDead)
            {
                field.Clear();
                teeth.Clear();
                diamond = new DanmakuVantomDiamondBoxHost(
                    arena,
                    (rng.NextInt(0, 2) == 0 ? -90f : 90f) + rng.NextFloat(-12f, 12f),
                    rng.NextInt(0, 2) == 0 ? -1f : 1f);
                diamond.ShowSquare();
                split.ReleaseHiddenChrome();
                split.Dispose();
                splitOwned = false;
                await RunDiamondPhaseAsync(enemy, arena, field, bounds, rng, diamond, teeth, damagePerBullet);
            }
            else if (homeAfterExit && IsFieldActive(field) && !enemy.Creature.IsDead)
            {
                field.ConfigureBounds(bounds);
                if (waitForAllExit)
                {
                    await WaitUntilAllOutside(HomingChaseSeconds, field, enemy, split.Tick);
                    if (!IsFieldActive(field) || enemy.Creature.IsDead)
                        return;

                    foreach (var tooth in teeth)
                        DanmakuKnightToothBullet.ReleaseAim(tooth);
                }

                await WaitUntilHomingGone(HomingChaseSeconds, field, enemy, split.Tick);
            }
        }
        finally
        {
            if (splitOwned)
                split.Dispose();
            diamond?.Dispose();
            field.ConfigureBounds(bounds);
            DanmakuVantomScytheAim.Release(enemy.Creature);
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    // 先把旧版预警与喷墨放进双框，右框转 90°，两半各自有可躲的方向。
    private static async Task RunInSplitBoxesAsync(
        MonsterModel enemy, DanmakuArena arena, DanmakuSplitSoulSession split, int damage, int difficulty)
    {
        var field = arena.BulletField;
        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuInvulnerability.GrantSouls(arena.Souls, StartInvulnSeconds);
        DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
        var rng = new Rng(
            unchecked((uint)StringHelper.GetDeterministicHashCode(enemy.Id.Entry) + 60u * 17u + (uint)difficulty * 7919u),
            $"bbt_str_vantom_split_dismember_{difficulty}");

        var lanes = new[]
        {
            (Bounds: split.LeftBounds, Soul: arena.LocalSoul, Placement: Transform2D.Identity),
            (Bounds: split.RightBounds, Soul: arena.LocalSoul?.RightHalf, Placement: DanmakuSplitSoulSession.TurnAcross(split.RightBounds)),
        };
        try
        {
            var cuts = difficulty == 1 ? 2 : 1;
            for (var cut = 0; cut < cuts; cut++)
            {
                var seams = lanes.Select(lane => lane.Bounds.GetCenter().X + rng.NextFloat(-34f, 34f)).ToArray();
                var warnings = new List<ColorRect>(lanes.Length);
                var slashes = new List<DanmakuBullet>(lanes.Length);
                try
                {
                    for (var i = 0; i < lanes.Length; i++)
                    {
                        var lane = lanes[i];
                        var rect = lane.Placement * new Rect2(seams[i] - 2f, lane.Bounds.Position.Y, 4f, lane.Bounds.Size.Y);
                        var warning = new ColorRect
                        {
                            Color = new Color(1f, 0.16f, 0.12f, 0.72f),
                            Position = rect.Position,
                            Size = rect.Size,
                            MouseFilter = Control.MouseFilterEnum.Ignore,
                        };
                        arena.Interior.AddChild(warning);
                        warnings.Add(warning);
                    }

                    await WaitTicking(WarnSeconds, field, enemy, _ => { });
                    if (!IsFieldActive(field) || enemy.Creature.IsDead)
                        return;

                    var lastCut = cut == cuts - 1;
                    PlaySlashPresentation(enemy, lastCut, lastCut, () =>
                    {
                        for (var i = 0; i < lanes.Length; i++)
                        {
                            var lane = lanes[i];
                            var rect = lane.Placement * new Rect2(seams[i] - SlashHalfWidthPx,
                                lane.Bounds.Position.Y, SlashHalfWidthPx * 2f, lane.Bounds.Size.Y);
                            warnings[i].Position = rect.Position;
                            warnings[i].Size = rect.Size;
                            warnings[i].Color = new Color(1f, 0.89f, 0.82f, 0.88f);
                            if (field.SpawnAt(DanmakuKnightToothBullet.CreateSeamHit(rect, damage),
                                enemy, "vantom.dismember.seam", (uint)(cut * lanes.Length + i)) is { } slash)
                                slashes.Add(slash);
                        }
                    });

                    await WaitTicking(0.12f, field, enemy, _ => { });
                    if (!IsFieldActive(field) || enemy.Creature.IsDead)
                        return;
                }
                finally
                {
                    foreach (var slash in slashes)
                        slash.Consumed = true;
                    foreach (var warning in warnings)
                        if (GodotObject.IsInstanceValid(warning))
                            warning.QueueFree();
                }

                var teeth = new List<DanmakuBullet>();
                var home = difficulty >= 2;
                for (var i = 0; i < lanes.Length; i++)
                {
                    var lane = lanes[i];
                    SpawnTeeth(field, enemy, lane.Bounds, seams[i], rng, teeth, damage, home, home, lane.Soul, lane.Placement);
                }
                DanmakuCombatSounds.PlayChargeShotFire();
                await WaitTicking(ToothActivateSeconds, field, enemy, _ => { });
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;

                foreach (var tooth in teeth)
                    DanmakuKnightToothBullet.Activate(tooth);

                if (home)
                {
                    await WaitUntilAllOutside(HomingChaseSeconds, field, enemy, _ => { });
                    foreach (var tooth in teeth)
                        DanmakuKnightToothBullet.ReleaseAim(tooth);
                }

                await WaitUntilHomingGone(home ? HomingChaseSeconds : 1.5f, field, enemy, _ => { });
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    return;
            }
        }
        finally
        {
            DanmakuVantomScytheAim.Release(enemy.Creature);
            if (split.DeathPlayback is { } playback)
                await playback;
            field.EndSimulation();
        }
    }

    private static async Task RunDiamondPhaseAsync(
        MonsterModel enemy,
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        Rng rng,
        DanmakuVantomDiamondBoxHost diamond,
        List<DanmakuBullet> teeth,
        int damagePerBullet)
    {
        await WhipAndSpinAsync(enemy, arena, field, diamond);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        diamond.BeginWarning();
        await WaitTicking(WarnSeconds, field, enemy, diamond.Tick);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        await PlaySlashAsync(
            enemy,
            arena,
            damagePerBullet,
            diamond.SeamX,
            settleChargedIdle: true,
            setClimaxMusic: true,
            diamond.Slash);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        await WaitTicking(SplitWaitSeconds, field, enemy, diamond.Tick);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        DanmakuCombatSounds.PlayKnightBoxBreak();
        diamond.BeginSplit();
        SpawnRadialTeeth(field, enemy, bounds, rng, teeth, damagePerBullet);
        DanmakuCombatSounds.PlayChargeShotFire();

        await OpenDiamondAndSprayAsync(field, enemy, diamond, teeth, OpenSeconds);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        await WaitTicking(HoldSeconds, field, enemy, diamond.Tick);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        await AnimateDiamondDistanceAsync(
            diamond.MaxDistance,
            0f,
            OpenSeconds,
            EaseInCubic,
            field,
            enemy,
            diamond);
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        diamond.SetDistance(0f);
        DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 0.7f);
        await WaitTicking(0.18f, field, enemy, diamond.Tick);
    }

    private static async Task WhipAndSpinAsync(
        MonsterModel enemy,
        DanmakuArena arena,
        DanmakuBulletField field,
        DanmakuVantomDiamondBoxHost diamond)
    {
        using var whip = new DanmakuVantomCornerWhipHost(arena);
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");

        var elapsed = 0f;
        while (elapsed < DanmakuVantomCornerWhipHost.TelegraphSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            diamond.Tick(dt);
            elapsed += dt;
            whip.SetTelegraph(elapsed / DanmakuVantomCornerWhipHost.TelegraphSeconds);
        }

        elapsed = 0f;
        while (elapsed < DanmakuVantomCornerWhipHost.ExtendSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            diamond.Tick(dt);
            elapsed += dt;
            whip.SetExtend(elapsed / DanmakuVantomCornerWhipHost.ExtendSeconds);
        }

        whip.SetExtend(1f);
        DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 1.35f);
        NGame.Instance?.ScreenShake(
            ShakeStrength.Medium,
            ShakeDuration.Short,
            220f + Rng.Chaotic.NextFloat(-12f, 12f));

        elapsed = 0f;
        var hold = DanmakuVantomCornerWhipHost.HoldSeconds;
        var spinSeconds = Mathf.Max(BoxSpinSeconds, hold);
        while (elapsed < spinSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            diamond.Tick(dt);
            elapsed += dt;
            var t = Mathf.Clamp(elapsed / BoxSpinSeconds, 0f, 1f);
            diamond.SetAngle(Mathf.Lerp(0f, DanmakuVantomDiamondBoxHost.TargetDegrees, EaseOutCubic(t)));
            if (elapsed < DanmakuVantomCornerWhipHost.HoldSeconds)
                whip.SetExtend(1f);
            else
            {
                var retractT = (elapsed - DanmakuVantomCornerWhipHost.HoldSeconds)
                    / DanmakuVantomCornerWhipHost.RetractSeconds;
                whip.SetRetract(retractT);
            }
        }

        diamond.SetAngle(DanmakuVantomDiamondBoxHost.TargetDegrees);
        var retractElapsed = Mathf.Max(0f, elapsed - DanmakuVantomCornerWhipHost.HoldSeconds);
        while (retractElapsed < DanmakuVantomCornerWhipHost.RetractSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            diamond.Tick(dt);
            retractElapsed += dt;
            whip.SetRetract(retractElapsed / DanmakuVantomCornerWhipHost.RetractSeconds);
        }
    }

    private static void SpawnRadialTeeth(
        DanmakuBulletField field,
        MonsterModel enemy,
        Rect2 bounds,
        Rng rng,
        List<DanmakuBullet> teeth,
        int damage)
    {
        var center = bounds.GetCenter();
        var scale = bounds.Size.Y / DanmakuKnightToothBullet.DrBoxPx;
        var weight = 0;
        for (var i = 0; i < DanmakuKnightToothBullet.Count; i++)
        {
            if (weight == 0)
                weight = rng.NextInt(0, 2) == 0 ? rng.NextInt(1, 3) : -rng.NextInt(1, 3);

            var angle = (i + 1) * Mathf.Tau / DanmakuKnightToothBullet.Count;
            var spawned = field.Spawn(
                DanmakuKnightToothBullet.CreateRadial(
                    center,
                    angle,
                    weight < 0,
                    scale,
                    rng.NextFloat(-0.2f, 0.2f),
                    damage),
                enemy, "vantom.dismember.radial");
            if (spawned != null)
                teeth.Add(spawned);

            if (Mathf.Abs(weight) == 1)
                weight = rng.NextInt(1, 3) * -Math.Sign(weight);
            else
                weight -= Math.Sign(weight);
        }
    }

    private static void SpawnTeeth(
        DanmakuBulletField field,
        MonsterModel enemy,
        Rect2 bounds,
        float seamX,
        Rng rng,
        List<DanmakuBullet> teeth,
        int damage,
        bool homeAfterExit,
        bool waitForAllExit,
        DanmakuSoul? lockedSoul,
        Transform2D? placement = null)
    {
        var leftCount = rng.NextInt(5, 9);
        var rightCount = DanmakuKnightToothBullet.Count - leftCount;
        SpawnToothColumn(
            field, enemy, bounds, seamX, rng, teeth,
            leftCount, goLeft: true, damage, homeAfterExit, waitForAllExit, lockedSoul, placement);
        SpawnToothColumn(
            field, enemy, bounds, seamX, rng, teeth,
            rightCount, goLeft: false, damage, homeAfterExit, waitForAllExit, lockedSoul, placement);
    }

    private static void SpawnToothColumn(
        DanmakuBulletField field,
        MonsterModel enemy,
        Rect2 bounds,
        float seamX,
        Rng rng,
        List<DanmakuBullet> teeth,
        int n,
        bool goLeft,
        int damage,
        bool homeAfterExit,
        bool waitForAllExit,
        DanmakuSoul? lockedSoul,
        Transform2D? placement)
    {
        if (n <= 0)
            return;

        var fullRange = bounds.Size.Y * (DanmakuKnightToothBullet.RangeDrPx / DanmakuKnightToothBullet.DrBoxPx);
        var range = fullRange * rng.NextFloat(0.86f, 1f);
        var yShift = n == 1 ? 0f : range / (n - 1f);
        var sideBias = rng.NextFloat(-yShift * 0.22f, yShift * 0.22f);
        var yStart = bounds.GetCenter().Y - range * 0.5f + sideBias;
        var yMin = bounds.Position.Y + DanmakuVantomInkDotBullet.VisualSize.Y * 0.5f;
        var yMax = bounds.Position.Y + bounds.Size.Y - DanmakuVantomInkDotBullet.VisualSize.Y * 0.5f;
        var scale = bounds.Size.Y / DanmakuKnightToothBullet.DrBoxPx;
        var weight = 0;

        for (var i = 0; i < n; i++)
        {
            if (weight == 0)
                weight = rng.NextInt(0, 2) == 0 ? rng.NextInt(1, 3) : -rng.NextInt(1, 3);

            var jitter = yShift == 0f ? 0f : rng.NextFloat(-yShift * 0.15f, yShift * 0.15f);
            var y = Mathf.Clamp(yStart + yShift * i + jitter, yMin, yMax);
            var center = new Vector2(seamX, y);
            Vector2? sprayDirection = null;
            if (placement is Transform2D transform)
            {
                center = transform * center;
                sprayDirection = goLeft ? -transform.X : transform.X;
            }
            var spawned = field.Spawn(
                DanmakuKnightToothBullet.Create(
                    center,
                    goLeft,
                    weight < 0,
                    scale,
                    rng.NextFloat(-0.2f, 0.2f),
                    damage,
                    homeAfterExit,
                    waitForAllExit,
                    lockedSoul,
                    sprayDirection,
                    placement.HasValue ? bounds : null),
                enemy, "vantom.dismember.tooth");
            if (spawned != null)
                teeth.Add(spawned);

            if (Mathf.Abs(weight) == 1)
                weight = rng.NextInt(1, 3) * -Math.Sign(weight);
            else
                weight -= Math.Sign(weight);
        }
    }

    private static async Task OpenAndSprayAsync(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVantomBoxSplitHost split,
        List<DanmakuBullet> teeth,
        float openSeconds)
    {
        var elapsed = 0f;
        var activated = false;
        while (elapsed < openSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            split.Tick(dt);
            elapsed += dt;
            var t = Mathf.Clamp(elapsed / openSeconds, 0f, 1f);
            split.SetDistance(Mathf.Lerp(0f, split.MaxDistance, EaseOutCubic(t)));
            if (!activated && elapsed >= ToothActivateSeconds)
            {
                foreach (var tooth in teeth)
                    DanmakuKnightToothBullet.Activate(tooth);
                activated = true;
            }
        }

        split.SetDistance(split.MaxDistance);
        if (!activated)
        {
            foreach (var tooth in teeth)
                DanmakuKnightToothBullet.Activate(tooth);
        }
    }

    private static async Task OpenDiamondAndSprayAsync(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVantomDiamondBoxHost diamond,
        List<DanmakuBullet> teeth,
        float openSeconds)
    {
        var elapsed = 0f;
        var activated = false;
        while (elapsed < openSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            diamond.Tick(dt);
            elapsed += dt;
            var t = Mathf.Clamp(elapsed / openSeconds, 0f, 1f);
            diamond.SetDistance(Mathf.Lerp(0f, diamond.MaxDistance, EaseOutCubic(t)));
            if (!activated && elapsed >= ToothActivateSeconds)
            {
                foreach (var tooth in teeth)
                    DanmakuKnightToothBullet.Activate(tooth);
                activated = true;
            }
        }

        diamond.SetDistance(diamond.MaxDistance);
        if (!activated)
        {
            foreach (var tooth in teeth)
                DanmakuKnightToothBullet.Activate(tooth);
        }
    }

    private static async Task PlaySlashAsync(
        MonsterModel enemy,
        DanmakuArena arena,
        int damage,
        float seamX,
        bool settleChargedIdle,
        bool setClimaxMusic,
        Action slash)
    {
        PlaySlashPresentation(enemy, settleChargedIdle, setClimaxMusic, slash);
        await ApplySlashHitsAsync(arena, enemy, damage, seamX);
    }

    internal static void PlaySlashPresentation(
        MonsterModel enemy, bool settleChargedIdle, bool setClimaxMusic, Action slash)
    {
        if (setClimaxMusic)
            NRunMusicController.Instance?.UpdateMusicParameter("vantom_progress", 3f);
        if (TestMode.IsOff && !enemy.Creature.IsDead)
        {
            var animationState = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.SpineAnimation.GetAnimationState();
            animationState?.SetAnimation("_tracks/attack_heavy", loop: false, 1);
            if (settleChargedIdle)
                animationState?.AddAnimation("_tracks/charged_0", 0f, loop: true, 1);
            _ = CreatureCmd.TriggerAnim(enemy.Creature, "ATTACK_HEAVY", 0f);
        }

        slash();
        DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
        DanmakuCombatSounds.PlayWideSlashLow(0.9f + Rng.Chaotic.NextFloat(0f, 0.4f));
        DanmakuCombatSounds.PlayKnightCut();
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_dismember");
        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        NGame.Instance?.ScreenShake(
            ShakeStrength.Strong,
            ShakeDuration.Normal,
            180f + Rng.Chaotic.NextFloat(-10f, 10f));
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private static async Task ApplySlashHitsAsync(
        DanmakuArena arena,
        MonsterModel enemy,
        int damage,
        float seamX)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            if (Mathf.Abs(soul.GetHitbox().GetCenter().X - seamX) > SlashHalfWidthPx)
                continue;

            if (soul.BoundPlayerNetId is not ulong netId)
                continue;

            var creature = combatState?.Players.FirstOrDefault(player => player.NetId == netId)?.Creature;
            if (creature == null || creature.IsDead)
                continue;

            if (await DanmakuBulletHit.TryApplyHitAsync(creature, enemy, damage))
                DanmakuKnightToothBullet.GiveWoundOnHit(creature);
        }
    }

    private static async Task AnimateDistanceAsync(
        float from,
        float to,
        float seconds,
        Func<float, float> ease,
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVantomBoxSplitHost split)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            split.Tick(dt);
            elapsed += dt;
            var t = Mathf.Clamp(elapsed / seconds, 0f, 1f);
            split.SetDistance(Mathf.Lerp(from, to, ease(t)));
        }

        split.SetDistance(to);
    }

    private static async Task AnimateDiamondDistanceAsync(
        float from,
        float to,
        float seconds,
        Func<float, float> ease,
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuVantomDiamondBoxHost diamond)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            diamond.Tick(dt);
            elapsed += dt;
            var t = Mathf.Clamp(elapsed / seconds, 0f, 1f);
            diamond.SetDistance(Mathf.Lerp(from, to, ease(t)));
        }

        diamond.SetDistance(to);
    }

    private static async Task WaitUntilAllOutside(
        float timeoutSeconds,
        DanmakuBulletField field,
        MonsterModel enemy,
        Action<float> tick)
    {
        var elapsed = 0f;
        while (elapsed < timeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            if (!field.AnyUnconsumed(DanmakuKnightToothBullet.IsStillSpraying))
                return;

            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            tick(dt);
            elapsed += dt;
        }
    }

    private static async Task WaitUntilHomingGone(
        float timeoutSeconds,
        DanmakuBulletField field,
        MonsterModel enemy,
        Action<float> tick)
    {
        var elapsed = 0f;
        while (elapsed < timeoutSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            if (!field.AnyUnconsumed(static bullet => bullet.TypeId == DanmakuKnightToothBullet.TypeId))
                return;

            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            tick(dt);
            elapsed += dt;
        }
    }

    private static async Task WaitTicking(
        float seconds,
        DanmakuBulletField field,
        MonsterModel enemy,
        Action<float> tick)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            DanmakuVantomScytheAim.PinToArenaX(enemy.Creature);

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            tick(dt);
            elapsed += dt;
        }
    }

    private static float EaseOutCubic(float t)
    {
        var u = 1f - Mathf.Clamp(t, 0f, 1f);
        return 1f - u * u * u;
    }

    private static float EaseInCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * t;
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
