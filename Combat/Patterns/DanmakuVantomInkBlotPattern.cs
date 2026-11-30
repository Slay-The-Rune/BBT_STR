using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=58</c> 墨迹：大方框内小圆框被触手撞着弹跳；方框内悬停墨点。
/// </summary>
internal static class DanmakuVantomInkBlotPattern
{
    internal const int PatternId = 58;

    private const float AttackImpactWaitSeconds = 0.35f;

    private const float ReactSeconds = 0.9f;

    private const float BounceSeconds = 7.2f;

    private const float SlamSpreadDegrees = 32f;
    private const float StartingOffsetPx = 32f;
    private const int ColumnDotCount = 5;
    private const float SplitReactSeconds = 0.63f;
    private const float FirstSweepSeconds = 0.12f;
    private const float SweepAcrossSeconds = 0.54f;
    private const float SweepRetractSeconds = 0.36f;
    private const float SplitRingStrokePx = 4f;
    private const float SplitRingClearancePx = 2.5f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, InkDotLayout.Lattice);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, InkDotLayout.Concentric);

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, InkDotLayout.Orbiting);

    private enum InkDotLayout
    {
        Lattice,
        Concentric,
        Orbiting,
    }

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, InkDotLayout layout)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var split = arena.SplitSouls;
        field.ConfigureBounds(split == null ? bounds : bounds.Merge(split.LeftBounds));
        field.BeginSimulation(enemy, arena.LocalSoul);

        DanmakuVantomInkCircleHost? circle = null;
        try
        {
            if (split != null && layout == InkDotLayout.Concentric)
            {
                await RunSplitInkAsync(enemy, arena, split, damagePerBullet);
                return;
            }

            if (split != null)
            {
                SpawnInkDots(field, enemy, arena.LocalSoul, split.LeftBounds, layout, damagePerBullet);
                SpawnInkDots(field, enemy, arena.LocalSoul?.RightHalf, split.RightBounds, layout, damagePerBullet, rightBox: true);
            }
            else
            {
                circle = new DanmakuVantomInkCircleHost(arena, bounds, DanmakuVantomInkArena.CircleRadiusPx);
                foreach (var soul in arena.Souls)
                {
                    if (GodotObject.IsInstanceValid(soul.Node))
                        soul.ResetToCenter();
                }
                SpawnInkDots(field, enemy, arena.LocalSoul, bounds, layout, damagePerBullet);
            }

            if (!await WaitSecondsBounded(ReactSeconds, field, enemy))
                return;

            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
            await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", AttackImpactWaitSeconds);

            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            PlaySlamImpact();
            if (circle != null)
                circle.ApplySlam(ComputeSlamDirection(circle, arena.LocalSoul));

            await WaitSecondsBounded(BounceSeconds, field, enemy, dt => circle?.Tick(dt));
        }
        finally
        {
            circle?.Dispose();
            if (split?.DeathPlayback is { } playback)
                await playback;
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunSplitInkAsync(
        MonsterModel enemy, DanmakuArena arena, DanmakuSplitSoulSession split, int damage)
    {
        var field = arena.BulletField;
        var soul = arena.LocalSoul;
        var visualRadius = arena.Souls
            .SelectMany(soul => new[] { soul, soul.RightHalf })
            .OfType<DanmakuSoul>()
            .Select(half => half.GetVisibleHeartBoundsInNode().Size.Length() * 0.5f)
            .DefaultIfEmpty(DanmakuSoul.HitboxSize.Length() * 0.5f)
            .Max();
        var radius = visualRadius + SplitRingStrokePx * 0.5f + SplitRingClearancePx;
        using var left = new DanmakuVantomInkCircleHost(arena, split.LeftBounds, radius,
            split.LeftBounds.GetCenter() + Vector2.Left * StartingOffsetPx, DanmakuSoulHalf.Left, SplitRingStrokePx);
        using var right = new DanmakuVantomInkCircleHost(arena, split.RightBounds, radius,
            split.RightBounds.GetCenter() + Vector2.Right * StartingOffsetPx, DanmakuSoulHalf.Right, SplitRingStrokePx);
        SpawnColumn(split.LeftBounds, soul, "vantom.ink.left.column");
        SpawnColumn(split.RightBounds, soul?.RightHalf, "vantom.ink.right.column");

        var startedOnRight = soul?.ControlsRightHalf == true;
        var prompt = soul == null ? null : DanmakuZHoldPrompt.Create(arena.Interior, zIndex: 100, tap: true);
        var promptedSwitch = false;
        try
        {
            if (!await WaitSecondsBounded(SplitReactSeconds, field, enemy, Tick))
                return;

            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
            await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0f);
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var firstContact = right.Center + Vector2.Right * radius;
            var secondContact = left.Center + Vector2.Right * radius;
            var startTip = new Vector2(split.RightBounds.End.X + 110f, firstContact.Y);
            using (var whip = DanmakuVantomCornerWhipHost.CreateInkSweep(arena.Interior, startTip, secondContact))
            {
                if (!await SweepAsync(whip, startTip, firstContact, FirstSweepSeconds))
                    return;

                PlaySlamImpact();
                right.ApplySlam(Vector2.FromAngle(Mathf.DegToRad(180f + SlamSpreadDegrees)));
                if (!await SweepAsync(whip, firstContact, secondContact, SweepAcrossSeconds))
                    return;

                PlaySlamImpact();
                left.ApplySlam(Vector2.FromAngle(Mathf.DegToRad(180f - SlamSpreadDegrees)));
                if (!await SweepAsync(whip, secondContact, startTip, SweepRetractSeconds, retract: true))
                    return;
            }

            await WaitSecondsBounded(BounceSeconds - SweepRetractSeconds, field, enemy, Tick);
        }
        finally
        {
            prompt?.Free();
        }

        void SpawnColumn(Rect2 bounds, DanmakuSoul? aimSoul, string site)
        {
            for (var i = 0; i < ColumnDotCount; i++)
            {
                var center = new Vector2(bounds.GetCenter().X, bounds.Position.Y + (i + 0.5f) / ColumnDotCount * bounds.Size.Y);
                field.SpawnAt(DanmakuVantomInkDotBullet.CreateColumnDot(center, i, damage, aimSoul), enemy, site, (uint)i);
            }
        }

        void Tick(float delta)
        {
            left.Tick(delta);
            right.Tick(delta);
            if (prompt == null || soul == null || !GodotObject.IsInstanceValid(soul.ActiveHalf.Node)
                || !soul.ParticipatesInDanmaku)
                return;

            if (!promptedSwitch && soul.ControlsRightHalf != startedOnRight)
            {
                promptedSwitch = true;
                prompt.Retire();
            }

            var anchor = soul.ActiveHalf.GetGlobalHitboxCenter();
            prompt.SetAnchorGlobal(anchor + Vector2.Up * (DanmakuZHoldPrompt.KeyHalfHeight + 18f));
            prompt.Tick(delta, held: false, charge01: 0f);
        }

        Task<bool> SweepAsync(DanmakuVantomCornerWhipHost whip, Vector2 from, Vector2 to, float seconds, bool retract = false)
        {
            var elapsed = 0f;
            return WaitSecondsBounded(seconds, field, enemy, delta =>
            {
                elapsed += delta;
                var t = Mathf.Min(1f, elapsed / seconds);
                whip.SetSweepTip(from.Lerp(to, t), retract ? 1f - t : 1f);
                Tick(delta);
            });
        }
    }

    private static void SpawnInkDots(
        DanmakuBulletField field,
        MonsterModel enemy,
        DanmakuSoul? aimSoul,
        Rect2 bounds,
        InkDotLayout layout,
        int damagePerBullet,
        bool rightBox = false)
    {
        if (layout == InkDotLayout.Orbiting)
        {
            var orbits = DanmakuVantomInkDotBullet.OrbitingRings(bounds);
            for (var i = 0; i < orbits.Count; i++)
                field.SpawnAt(DanmakuVantomInkDotBullet.CreateOrbiting(orbits[i], i, damagePerBullet, aimSoul),
                    enemy, rightBox ? "vantom.ink.right.orbit" : "vantom.ink.orbit", (uint)i);
            return;
        }

        var points = layout == InkDotLayout.Concentric
            ? DanmakuVantomInkDotBullet.ConcentricRings(bounds)
            : DanmakuVantomInkDotBullet.SquareLattice(bounds, DanmakuVantomInkDotBullet.LatticeSideCount);
        for (var i = 0; i < points.Count; i++)
            field.SpawnAt(DanmakuVantomInkDotBullet.Create(points[i], i, damagePerBullet, aimSoul),
                enemy, rightBox ? "vantom.ink.right.dot" : "vantom.ink.dot", (uint)i);
    }

    private static Vector2 ComputeSlamDirection(DanmakuVantomInkCircleHost circle, DanmakuSoul? soul)
    {
        var soulY = soul != null && GodotObject.IsInstanceValid(soul.Node)
            ? soul.GetHitbox().GetCenter().Y
            : circle.Center.Y;
        var slamDown = soulY < circle.Center.Y;
        var degrees = 180f + (slamDown ? SlamSpreadDegrees : -SlamSpreadDegrees);
        return Vector2.FromAngle(Mathf.DegToRad(degrees));
    }

    private static void PlaySlamImpact()
    {
        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_dismember");
        DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 2.25f);
        NGame.Instance?.ScreenShake(
            ShakeStrength.Strong,
            ShakeDuration.Normal,
            180f + Rng.Chaotic.NextFloat(-10f, 10f));
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private static async Task<bool> WaitSecondsBounded(
        float seconds, DanmakuBulletField field, MonsterModel enemy, Action<float>? tick = null)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return false;

            tick?.Invoke(delta);
            elapsed += delta;
        }
        return true;
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
