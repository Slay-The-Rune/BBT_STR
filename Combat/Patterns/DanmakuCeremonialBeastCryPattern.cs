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
/// Roar fires when the soul has passed the half-endpoint pillar, then every 2 pillars after.
/// </summary>
internal static class DanmakuCeremonialBeastCryPattern
{
    internal const int PatternId = 62;

    /// <summary>Pillar contact FIRST damage; same literal as SingleAttackIntent(6).</summary>
    internal const int PillarContactDamage = 6;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>Roar push left, screen px (≈12 DR).</summary>
    private const float RoarPushPx = 24f;

    /// <summary>Min distance of soul sprite left edge from box left interior, screen px (≈20 DR).</summary>
    private const float LeftClampPx = 40f;

    private const int ColumnCount = 5;

    /// <summary>
    /// Center-to-center column spacing ≥ 2.5× normal red-soul battle-box outer width.
    /// <see cref="DanmakuArena.ArenaSize"/> is the default 360×360 screen-px box.
    /// </summary>
    private const float ColumnSpacingPx = 2.5f * DanmakuArena.ArenaSize; // 900

    /// <summary>Open half-gap from mid so soul can pass at birth.</summary>
    private const float GapHalfOpenPx = 55f;

    /// <summary>First column center to the right of soul at spawn.</summary>
    private const float FirstColumnAheadPx = 280f;

    /// <summary>When column center is this far right of soul, start seal telegraph.</summary>
    private const float SealTriggerAheadPx = 150f;

    /// <summary>White flash / shake frames before upper+lower meet (docs 8–10).</summary>
    private const float SealTelegraphFrames = 9f;

    /// <summary>Short settle before pillars appear (no opening roar).</summary>
    private const float PillarSpawnDelaySec = 0.35f;

    private const float RoarTelegraphSec = 0.28f;

    /// <summary>
    /// First roar when this many pillars have scrolled past the soul (ceil(N/2)).
    /// N=5 → 3 (half≈2.5 endpoint). Then roar again every <see cref="RoarEveryPillars"/> more.
    /// </summary>
    private static readonly int HalfEndpointPillar = (int)Math.Ceiling(ColumnCount / 2.0);

    private const int RoarEveryPillars = 2;

    /// <summary>Wider field + 900px spacing needs more travel time than the old 95px layout.</summary>
    private const float MaxPatternSec = 14f;

    private const float EndAfterLastPillarMarginSec = 0.35f;

    /// <summary>
    /// Absolute Z for deer above the orange battle box (same band as plow BeastZ = DimZ+10).
    /// Arena sits near 0; without Prelift the expanded box covers the CG.
    /// </summary>
    private const int BeastZ = 3010;

    private static readonly DanmakuCeremonialBeastPillarMotion[] ColumnMotions =
    [
        DanmakuCeremonialBeastPillarMotion.Static,
        DanmakuCeremonialBeastPillarMotion.TopDescend,
        DanmakuCeremonialBeastPillarMotion.BottomAscend,
        DanmakuCeremonialBeastPillarMotion.Static,
        DanmakuCeremonialBeastPillarMotion.TopDescend,
    ];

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

        try
        {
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

                if (pendingPush && runTime >= roarTelegraphUntil)
                {
                    ApplyRoarPush(soul, bounds);
                    pendingPush = false;
                    roarTelegraphUntil = -1f;
                }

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
            if (IsBulletFieldActive(field))
                field.EndSimulation();

            rig?.Restore();
        }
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

    private static void ApplyRoarPush(DanmakuSoul soul, Rect2 bounds)
    {
        var heartLeft = DanmakuOrangeSoulGameplay.HeartLeftEdgeX(soul);
        var minShift = (bounds.Position.X + LeftClampPx) - heartLeft;
        var next = DanmakuOrangeSoulGameplay.HitShiftX - RoarPushPx;
        if (next < minShift)
            next = minShift;

        DanmakuOrangeSoulGameplay.SetHitShiftX(soul, next);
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
        var midY = bounds.GetCenter().Y;

        for (var i = 0; i < ColumnCount; i++)
        {
            var motion = ColumnMotions[i % ColumnMotions.Length];
            var anchorX = soulX + FirstColumnAheadPx + i * ColumnSpacingPx;
            var col = new DanmakuCeremonialBeastPillarColumn
            {
                Motion = motion,
                AnchorXAtEntry = anchorX,
                EntryCamXDr = entryCam,
                CenterY = midY,
                GapHalfOpen = GapHalfOpenPx,
                GapHalfCurrent = GapHalfOpenPx,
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
            if (col.TelegraphFramesLeft > 0f)
                continue;

            // Telegraph done — meet at middle; no cross-through.
            col.Telegraphing = false;
            col.Sealed = true;
            col.GapHalfCurrent = 0f;
        }

        _ = bounds;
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
