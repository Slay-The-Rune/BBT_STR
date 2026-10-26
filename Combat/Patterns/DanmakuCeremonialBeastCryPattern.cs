using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// Ceremonial beast id=62 difficulty 0 only: orange Flappy pillars + roar push.
/// Deer stays put; no plow / Z-clash. Pillars ride FakeCamXDr (orange scroll).
/// Each column has its own gap center and height. Roar fires when the soul has passed
/// the half-endpoint pillar, then every 2 pillars after.
/// </summary>
internal static class DanmakuCeremonialBeastCryPattern
{
    internal const int PatternId = 62;

    /// <summary>Pillar contact FIRST damage; same literal as SingleAttackIntent(6).</summary>
    internal const int PillarContactDamage = 6;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>
    /// Roar push left, screen px. 24 was smaller than one idle scroll frame (−32 px)
    /// and did not read as a shove. 96 is 2.4× the 40px heart, eased in over
    /// <see cref="RoarPushSec"/> and reapplied every pattern tick.
    /// </summary>
    private const float RoarPushPx = 96f;

    /// <summary>Ease the shove so it is a motion, not a one-frame pop.</summary>
    private const float RoarPushSec = 0.18f;

    /// <summary>Min distance of soul sprite left edge from box left interior, screen px (≈20 DR).</summary>
    private const float LeftClampPx = 40f;

    /// <summary>
    /// Center-to-center column spacing ≥ 2.5× normal red-soul battle-box outer width.
    /// <see cref="DanmakuArena.ArenaSize"/> is the default 360×360 screen-px box.
    /// </summary>
    private const float ColumnSpacingPx = 2.5f * DanmakuArena.ArenaSize; // 900

    /// <summary>
    /// Idle fake-cam during this cry. Normal orange base is −16 DR/logic frame.
    /// Pillars move base×PixelScale screen px per logic frame (30 fps):
    /// before −32 px/frame = 960 px/s, after −12 px/frame = 360 px/s.
    /// Charge <c>_additional</c> is not changed.
    /// </summary>
    private const float CryCameraBaseDr = -6f;

    /// <summary>Keep the final hole at least this far from the box top and bottom.</summary>
    private const float GapEdgeMarginPx = 28f;

    /// <summary>
    /// How far a moving edge travels onto its column's hole.
    /// Kept small enough that even the pre-slide openings of neighboring columns do not share a Y.
    /// </summary>
    private const float GapSlidePx = 32f;

    /// <summary>Shortest pillar stub so a sliding edge stays visible.</summary>
    private const float GapEdgeStubPx = 12f;

    private const float MinGapHalfPx = 36f;

    /// <summary>First column center to the right of soul at spawn.</summary>
    private const float FirstColumnAheadPx = 280f;

    /// <summary>
    /// Start the edge slide this far ahead of the soul so the hole is settled before contact.
    /// At the cry cam (−12 px/frame) 520px is ~1.4s of warning; the 12-frame slide finishes
    /// with about a second of the final gap still in front of the soul.
    /// </summary>
    private const float SealTriggerAheadPx = 520f;

    /// <summary>Pattern steps (logic fps) to slide the moving edge onto the final gap.</summary>
    private const float SealTelegraphFrames = 12f;

    /// <summary>Short settle before pillars appear (no opening roar).</summary>
    private const float PillarSpawnDelaySec = 0.35f;

    private const float RoarTelegraphSec = 0.28f;

    private const int RoarEveryPillars = 2;

    /// <summary>
    /// Cap so the slow cam can still carry the last column off the left edge.
    /// The loop ends earlier when no bullets remain. −12 px/frame needs ~14–17s
    /// on wide viewports; 14s was the old fast-cam cap.
    /// </summary>
    private const float MaxPatternSec = 24f;

    private const float EndAfterLastPillarMarginSec = 0.35f;

    /// <summary>
    /// Absolute Z for deer above the orange battle box (same band as plow BeastZ = DimZ+10).
    /// Arena sits near 0; without Prelift the expanded box covers the CG.
    /// </summary>
    private const int BeastZ = 3010;

    /// <summary>
    /// Gap center as a fraction of the box height, and half-gap in screen px.
    /// On the 478.8px orange interior these finals do not overlap the next column,
    /// so holding one Y fails the next hole. Motion only slides an edge onto that hole.
    /// </summary>
    private static readonly GapSpec[] GapSpecs =
    [
        new(0.28f, 64f, DanmakuCeremonialBeastPillarMotion.Static),
        new(0.76f, 46f, DanmakuCeremonialBeastPillarMotion.TopDescend),
        new(0.40f, 56f, DanmakuCeremonialBeastPillarMotion.BottomAscend),
        new(0.84f, 50f, DanmakuCeremonialBeastPillarMotion.Static),
        new(0.22f, 60f, DanmakuCeremonialBeastPillarMotion.TopDescend),
    ];

    private static int ColumnCount => GapSpecs.Length;

    /// <summary>
    /// First roar when this many pillars have scrolled past the soul (ceil(N/2)).
    /// N=5 → 3. Then roar again every <see cref="RoarEveryPillars"/> more.
    /// </summary>
    private static int HalfEndpointPillar => (int)Math.Ceiling(ColumnCount / 2.0);

    private readonly struct GapSpec
    {
        internal readonly float CenterFrac;
        internal readonly float HalfPx;
        internal readonly DanmakuCeremonialBeastPillarMotion Motion;

        internal GapSpec(float centerFrac, float halfPx, DanmakuCeremonialBeastPillarMotion motion)
        {
            CenterFrac = centerFrac;
            HalfPx = halfPx;
            Motion = motion;
        }
    }

    private sealed class RoarShift
    {
        internal float From;
        internal float Target;
        internal float Ease = -1f;
        internal bool Held;
    }

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet > 0 ? damagePerBullet : PillarContactDamage);

    private static async Task RunAsync(MonsterModel enemy, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var soul = arena.LocalSoul;
        if (soul == null)
            return;

        // Lift before ExpandToOrangeFrame so the CG sits above the box for the whole cry turn.
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        if (rig != null && rig.IsValid)
            rig.Lift(BeastZ);

        EnsureOrangeFrame(soul);
        // SetHitShiftX and the orange tick both skip the node while this is set,
        // so a leftover scripted move would eat the roar shove.
        soul.ScriptedMotion = false;

        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, soul);

        var columns = new List<DanmakuCeremonialBeastPillarColumn>(ColumnCount);
        var beast = enemy as CeremonialBeast;
        var runTime = 0f;
        var pillarsSpawned = false;
        var roarTelegraphUntil = -1f;
        var pendingPush = false;
        var ending = false;
        var nextRoarAtPassed = HalfEndpointPillar;
        var shift = new RoarShift();

        try
        {
            // Slow idle scroll only. Charge _additional still stacks on top of this base.
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(CryCameraBaseDr);
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

            while (runTime < MaxPatternSec)
            {
                if (!IsBulletFieldActive(field))
                    break;

                var dt = 1f / DanmakuOrangeSoulGameplay.LogicFps;
                await DanmakuFrameWait.WaitSecondsAsync(dt);
                if (!IsBulletFieldActive(field))
                    break;

                runTime += dt;
                bounds = arena.BulletCoordinateBounds;
                // Re-assert in case a dash start rewrote the idle base. Does not touch _additional.
                DanmakuOrangeSoulGameplay.SetCameraBaseDr(CryCameraBaseDr);

                if (!pillarsSpawned && runTime >= PillarSpawnDelaySec)
                {
                    SpawnPillars(field, enemy, soul, bounds, damage, columns);
                    pillarsSpawned = true;
                }

                if (pillarsSpawned)
                    TickColumns(columns, soul, bounds);

                // Roar: no opening roar. Fire at half-endpoint pillar pass, then every 2 after.
                if (pillarsSpawned && !pendingPush && roarTelegraphUntil < 0f)
                {
                    var passed = CountPassedPillars(columns);
                    if (passed >= nextRoarAtPassed)
                    {
                        BeginRoarTelegraph(beast);
                        roarTelegraphUntil = runTime + RoarTelegraphSec;
                        pendingPush = true;
                        nextRoarAtPassed += RoarEveryPillars;
                    }
                }

                // Anim starts on the pass. The shove waits until that pillar has scrolled
                // far enough left that a 96px push cannot carry the heart back into it.
                if (pendingPush && runTime >= roarTelegraphUntil && RoarShoveIsClear(columns, soul))
                {
                    shift.From = DanmakuOrangeSoulGameplay.HitShiftX;
                    shift.Target = ClampRoarShift(soul, shift.From - RoarPushPx);
                    shift.Ease = 0f;
                    shift.Held = true;
                    pendingPush = false;
                    roarTelegraphUntil = -1f;
                }

                TickRoarShift(soul, dt, shift);

                if (pillarsSpawned && !ending && runTime > PillarSpawnDelaySec + 0.5f
                    && !field.HasActiveBullets)
                {
                    ending = true;
                    await DanmakuFrameWait.WaitSecondsAsync(EndAfterLastPillarMarginSec);
                    break;
                }
            }
        }
        finally
        {
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            if (IsBulletFieldActive(field))
                field.EndSimulation();

            rig?.Restore();
        }
    }

    /// <summary>
    /// Ease HitShiftX toward the roar target and keep writing it.
    /// Orange <c>WritePosition</c> does include HitShiftX, but a one-shot −24px
    /// step was smaller than one scroll frame and never read as a push. Reapplying
    /// the eased value every pattern tick holds the shove if something else
    /// rewrites the node X in between.
    /// </summary>
    private static void TickRoarShift(DanmakuSoul soul, float dt, RoarShift shift)
    {
        if (shift.Ease >= 0f)
        {
            shift.Ease += dt;
            var u = Mathf.Clamp(shift.Ease / RoarPushSec, 0f, 1f);
            var eased = 1f - (1f - u) * (1f - u);
            DanmakuOrangeSoulGameplay.SetHitShiftX(soul, Mathf.Lerp(shift.From, shift.Target, eased));
            if (u >= 1f)
                shift.Ease = -1f;
            return;
        }

        if (shift.Held)
            DanmakuOrangeSoulGameplay.SetHitShiftX(soul, shift.Target);
    }

    private static void EnsureOrangeFrame(DanmakuSoul soul)
    {
        if (DanmakuOrangeSoulGameplay.IsActive)
            return;

        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
        DanmakuArenaHost.ExpandToOrangeFrame();
        DanmakuOrangeSoulGameplay.PlaceLogicPosition(soul);
        DanmakuOrangeSoulScroll.Restart();
        DanmakuOrangeSoulScroll.Alpha = 1f;
    }

    private static void BeginRoarTelegraph(CeremonialBeast? beast)
    {
        if (beast == null || beast.Creature.IsDead)
            return;

        // Fire-and-forget: pattern owns timing; do not await anim (deer stays put).
        _ = CreatureCmd.TriggerAnim(beast.Creature, "Cast", 0f);
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill");
        VfxCmd.PlayOnCreatureCenter(beast.Creature, "vfx/vfx_scream");
    }

    /// <summary>
    /// Sprite left = unshifted heart left + HitShiftX. Keep that left edge at or to the right
    /// of the playable box's left + <see cref="LeftClampPx"/>. Displacement only.
    /// </summary>
    private static float ClampRoarShift(DanmakuSoul soul, float shift)
    {
        var heartLeft = DanmakuOrangeSoulGameplay.HeartLeftEdgeX(soul);
        var minShift = (soul.PlayableBounds.Position.X + LeftClampPx) - heartLeft;
        return shift < minShift ? minShift : shift;
    }

    private static void SpawnPillars(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSoul soul,
        Rect2 bounds,
        int damage,
        List<DanmakuCeremonialBeastPillarColumn> columns)
    {
        var entryCam = DanmakuOrangeSoulGameplay.FakeCamXDr;
        var soulX = soul.GetHitbox().GetCenter().X;

        for (var i = 0; i < GapSpecs.Length; i++)
        {
            var spec = GapSpecs[i];
            ResolveColumnGap(
                bounds,
                spec.CenterFrac,
                spec.HalfPx,
                spec.Motion,
                out var openCenter,
                out var openHalf,
                out var finalCenter,
                out var finalHalf);
            var anchorX = soulX + FirstColumnAheadPx + i * ColumnSpacingPx;
            var col = new DanmakuCeremonialBeastPillarColumn
            {
                Motion = spec.Motion,
                AnchorXAtEntry = anchorX,
                EntryCamXDr = entryCam,
                OpenCenterY = openCenter,
                FinalCenterY = finalCenter,
                CenterY = openCenter,
                GapHalfOpen = openHalf,
                FinalGapHalf = finalHalf,
                GapHalfCurrent = openHalf,
                SealTriggerSoulOffsetX = SealTriggerAheadPx,
            };
            columns.Add(col);

            field.Spawn(DanmakuCeremonialBeastPillarBullet.Create(col, isUpper: true, bounds.Position.Y, bounds.End.Y, damage, enemy));
            field.Spawn(DanmakuCeremonialBeastPillarBullet.Create(col, isUpper: false, bounds.Position.Y, bounds.End.Y, damage, enemy));
        }
    }

    private static void TickColumns(
        List<DanmakuCeremonialBeastPillarColumn> columns,
        DanmakuSoul soul,
        Rect2 bounds)
    {
        var soulX = soul.GetHitbox().GetCenter().X;
        var scale = PixelScale;
        var cam = DanmakuOrangeSoulGameplay.FakeCamXDr;
        var step = 1f;

        foreach (var col in columns)
        {
            var x = col.AnchorXAtEntry + (cam - col.EntryCamXDr) * scale;

            if (!col.Passed && x < soulX)
                col.Passed = true;

            if (col.Motion == DanmakuCeremonialBeastPillarMotion.Static || col.Sealed)
                continue;

            if (!col.SealArmed && x <= soulX + col.SealTriggerSoulOffsetX)
            {
                col.SealArmed = true;
                col.Telegraphing = true;
                col.TelegraphFramesLeft = SealTelegraphFrames;
            }

            if (!col.Telegraphing)
                continue;

            col.TelegraphFramesLeft -= step;
            var u = 1f - Mathf.Clamp(col.TelegraphFramesLeft / SealTelegraphFrames, 0f, 1f);
            u = 1f - (1f - u) * (1f - u);
            col.CenterY = Mathf.Lerp(col.OpenCenterY, col.FinalCenterY, u);
            col.GapHalfCurrent = Mathf.Lerp(col.GapHalfOpen, col.FinalGapHalf, u);
            if (col.TelegraphFramesLeft > 0f)
                continue;

            // Slide done. Leave this column's hole open; do not seal to a shared mid Y.
            col.Telegraphing = false;
            col.Sealed = true;
            col.CenterY = col.FinalCenterY;
            col.GapHalfCurrent = col.FinalGapHalf;
        }

        _ = bounds;
    }

    private static void ResolveColumnGap(
        Rect2 bounds,
        float centerFrac,
        float halfPx,
        DanmakuCeremonialBeastPillarMotion motion,
        out float openCenter,
        out float openHalf,
        out float finalCenter,
        out float finalHalf)
    {
        var top = bounds.Position.Y;
        var bottom = bounds.End.Y;
        var span = Mathf.Max(1f, bottom - top);
        var halfCap = Mathf.Max(MinGapHalfPx, span * 0.22f);
        finalHalf = Mathf.Clamp(halfPx, MinGapHalfPx, halfCap);

        var minCenter = top + GapEdgeMarginPx + finalHalf;
        var maxCenter = bottom - GapEdgeMarginPx - finalHalf;
        if (maxCenter < minCenter)
        {
            finalHalf = Mathf.Max(24f, (span - GapEdgeMarginPx * 2f) * 0.35f);
            minCenter = top + GapEdgeMarginPx + finalHalf;
            maxCenter = bottom - GapEdgeMarginPx - finalHalf;
        }

        finalCenter = maxCenter < minCenter
            ? (top + bottom) * 0.5f
            : Mathf.Clamp(top + span * centerFrac, minCenter, maxCenter);

        if (motion == DanmakuCeremonialBeastPillarMotion.Static)
        {
            openCenter = finalCenter;
            openHalf = finalHalf;
            return;
        }

        var finalUpper = finalCenter - finalHalf;
        var finalLower = finalCenter + finalHalf;
        float openUpper;
        float openLower;
        if (motion == DanmakuCeremonialBeastPillarMotion.TopDescend)
        {
            openUpper = Mathf.Max(top + GapEdgeStubPx, finalUpper - GapSlidePx);
            openLower = finalLower;
        }
        else
        {
            openUpper = finalUpper;
            openLower = Mathf.Min(bottom - GapEdgeStubPx, finalLower + GapSlidePx);
        }

        openHalf = Mathf.Max(8f, (openLower - openUpper) * 0.5f);
        openCenter = (openUpper + openLower) * 0.5f;
    }

    /// <summary>
    /// True when every pillar already behind the soul is far enough left that the full
    /// roar shove cannot move the 40px heart back into it. Scroll during the ease only adds room.
    /// </summary>
    private static bool RoarShoveIsClear(List<DanmakuCeremonialBeastPillarColumn> columns, DanmakuSoul soul)
    {
        var visualLeft = soul.GetHitbox().GetCenter().X
            - DanmakuOrangeSoulAssets.HeartSourceSize * PixelScale * 0.5f;
        var cam = DanmakuOrangeSoulGameplay.FakeCamXDr;
        var need = RoarPushPx + 32f;
        foreach (var col in columns)
        {
            if (!col.Passed)
                continue;

            var centerX = col.AnchorXAtEntry + (cam - col.EntryCamXDr) * PixelScale;
            var pillarRight = centerX + DanmakuCeremonialBeastPillarBullet.DisplayWidthPx * 0.5f;
            if (visualLeft - pillarRight < need)
                return false;
        }

        return true;
    }

    private static int CountPassedPillars(List<DanmakuCeremonialBeastPillarColumn> columns)
    {
        var n = 0;
        foreach (var col in columns)
        {
            if (col.Passed)
                n++;
        }

        return n;
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
