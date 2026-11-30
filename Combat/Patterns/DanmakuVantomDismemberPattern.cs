using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.TestSupport;

namespace BBT_STR.Combat.Patterns;

/// <summary>肢解沿横缝或竖缝劈开战斗框，再从斩缝向两侧喷弹。d=2 保留鞭打转框。</summary>
internal static class DanmakuVantomDismemberPattern
{
    internal const int PatternId = 60;
    internal const int ToothDamage = 5;

    private const float StartInvulnSeconds = 0.4f;
    private const float WarnSeconds = 1f;
    private const float NativeBladeImpactSeconds = 0.30f;
    private const float DoubleSplitDistancePx = 160f;
    private const float FrontRowOffsetPx = 26f;
    private const float RowSpacingPx = 84f;
    private const float SplitWaitSeconds = 5f / 30f;
    private const float OpenSeconds = 0.5f;
    private const float ToothActivateSeconds = 7f / 30f;
    private const float HoldSeconds = 0.85f;
    private const float SlashHalfWidthPx = 14f;
    private const float BoxSpinSeconds = 0.45f;
    private const string ToothSite = "vantom.dismember.tooth";
    private const string SlashSite = "vantom.dismember.slash";

    private readonly record struct Cut(bool Horizontal, bool Doubled, uint Index, bool Climax = false)
    {
        internal Vector2 Normal => Horizontal ? Vector2.Down : Vector2.Right;
        internal Vector2 Tangent => Horizontal ? Vector2.Right : Vector2.Down;
    }

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, difficulty: 0);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, difficulty: 1);

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, difficulty: 2);

    private static async Task RunCoreAsync(MonsterModel enemy, int damage, int difficulty)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        try
        {
            SetBladeCharge(enemy, charged: true);
            DanmakuInvulnerability.GrantSouls(arena.Souls, StartInvulnSeconds);
            var rng = new Rng(
                unchecked((uint)StringHelper.GetDeterministicHashCode(enemy.Id.Entry) + 60u * 17u + (uint)difficulty * 7919u),
                $"bbt_str_vantom_dismember_{difficulty}");
            if (difficulty == 0)
            {
                await RunSquareCutAsync(arena, enemy, damage, rng, new Cut(true, false, 0));
                await RunSquareCutAsync(arena, enemy, damage, rng, new Cut(false, false, 1, Climax: true));
                return;
            }

            await RunSquareCutAsync(arena, enemy, damage, rng, new Cut(false, true, 0));
            if (difficulty == 1)
            {
                await RunSquareCutAsync(arena, enemy, damage, rng, new Cut(true, true, 1));
                await RunSquareCutAsync(arena, enemy, damage, rng, new Cut(true, true, 2, Climax: true));
                return;
            }

            if (!IsRunning(field, enemy))
                return;

            using var diamond = new DanmakuVantomDiamondBoxHost(
                arena, 90f, rng.NextInt(0, 2) == 0 ? -1f : 1f, DoubleSplitDistancePx);
            diamond.ShowSquare();
            await WhipAndSpinAsync(enemy, arena, field, diamond);
            if (!IsRunning(field, enemy))
                return;

            await RunCutAsync(arena, enemy, damage, rng, new Cut(false, true, 1, Climax: true), diamond.Seam, diamond);
            if (!IsRunning(field, enemy))
                return;

            diamond.PrepareHorizontalCut();
            await RunCutAsync(arena, enemy, damage, rng, new Cut(true, true, 2), diamond.Seam, diamond);
        }
        finally
        {
            DanmakuVantomScytheAim.Release(enemy.Creature);
            SetBladeCharge(enemy, charged: false);
            if (IsFieldActive(field))
            {
                field.ConfigureBounds(bounds);
                field.EndSimulation();
            }
        }
    }

    private static async Task RunSquareCutAsync(DanmakuArena arena, MonsterModel enemy, int damage, Rng rng, Cut cut)
    {
        var field = arena.BulletField;
        if (!IsRunning(field, enemy))
            return;

        var bounds = arena.BulletCoordinateBounds;
        var center = bounds.GetCenter().Dot(cut.Normal);
        var seam = center + rng.NextFloat(-16f, 16f);
        using var split = new DanmakuVantomBoxSplitHost(
            arena, seam, cut.Horizontal ? 0f : 90f, rng.NextInt(0, 2) == 0 ? -1f : 1f, cut.Horizontal,
            cut.Doubled ? DoubleSplitDistancePx : DanmakuVantomBoxSplitHost.MaxDistancePx);
        try
        {
            await RunCutAsync(arena, enemy, damage, rng, cut, seam, split);
        }
        finally
        {
            if (IsFieldActive(field))
                field.ConfigureBounds(bounds);
        }
    }

    private static async Task RunCutAsync(
        DanmakuArena arena, MonsterModel enemy, int damage, Rng rng, Cut cut, float seam, IVantomSplitHost split)
    {
        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var bladeX = cut.Horizontal ? bounds.GetCenter().X : seam;
        var verticalStrike = false;

        void TickCut(float dt)
        {
            DanmakuVantomScytheAim.AlignBlade(enemy.Creature, arena, bladeX, hovering: !verticalStrike);
            split.Tick(dt);
        }

        split.BeginWarning();
        if (!await WaitTicking(WarnSeconds, field, enemy, TickCut))
            return;

        if (cut.Horizontal)
        {
            if (TestMode.IsOff)
                _ = CreatureCmd.TriggerAnim(enemy.Creature, "ATTACK_DOUBLE", 0f);
        }
        else
        {
            verticalStrike = true;
            PlayVerticalBlade(enemy);
            if (!await WaitTicking(NativeBladeImpactSeconds, field, enemy, TickCut))
                return;
        }

        if (cut.Climax)
            NRunMusicController.Instance?.UpdateMusicParameter("vantom_progress", 3f);

        split.Slash();
        PlayCutImpact();
        await ApplySlashHitAsync(arena, enemy, damage, cut, seam);
        if (!await WaitTicking(SplitWaitSeconds, field, enemy, TickCut))
            return;

        DanmakuCombatSounds.PlayKnightBoxBreak();
        split.BeginSplit();
        if (split is DanmakuVantomBoxSplitHost)
        {
            var pad = cut.Normal * split.MaxDistance;
            field.ConfigureBounds(new Rect2(bounds.Position - pad, bounds.Size + pad * 2f));
        }

        var teeth = new List<DanmakuBullet>();
        try
        {
            SpawnTeeth(field, enemy, bounds, rng, cut, seam, split is DanmakuVantomDiamondBoxHost, teeth);
            DanmakuCombatSounds.PlayChargeShotFire();
            if (!await AnimateSplitAsync(field, enemy, split, opening: true, teeth, TickCut))
                return;
            if (!await WaitTicking(HoldSeconds, field, enemy, TickCut))
                return;
            if (!await AnimateSplitAsync(field, enemy, split, opening: false, teeth, TickCut))
                return;

            DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 0.7f);
            await WaitTicking(0.12f, field, enemy, TickCut);
        }
        finally
        {
            if (IsFieldActive(field))
                field.RemoveBulletsWhere(teeth.Contains);
        }
    }

    private static void SetBladeCharge(MonsterModel enemy, bool charged)
    {
        if (!TestMode.IsOff || enemy.Creature.IsDead)
            return;

        NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.SpineAnimation.GetAnimationState()
            ?.SetAnimation(charged ? "_tracks/charged_3" : "_tracks/charged_0", loop: true, 1);
    }

    private static void PlayVerticalBlade(MonsterModel enemy)
    {
        if (!TestMode.IsOff)
            return;

        var animation = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.SpineAnimation.GetAnimationState();
        animation?.SetAnimation("_tracks/attack_heavy", loop: false, 1);
        animation?.AddAnimation("_tracks/charged_3", 0f, loop: true, 1);
        _ = CreatureCmd.TriggerAnim(enemy.Creature, "ATTACK_HEAVY", 0f);
    }

    private static void PlayCutImpact()
    {
        DanmakuCombatSounds.PlayWideSlashLow(0.9f + Rng.Chaotic.NextFloat(0f, 0.4f));
        DanmakuCombatSounds.PlayKnightCut();
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_dismember");
        NCombatRoom.Instance?.RadialBlur(VfxPosition.Left);
        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal, 180f + Rng.Chaotic.NextFloat(-10f, 10f));
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private static Task ApplySlashHitAsync(DanmakuArena arena, MonsterModel enemy, int damage, Cut cut, float seam)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node)
            || soul.BoundPlayerNetId is not ulong netId
            || Mathf.Abs(soul.GetHitbox().GetCenter().Dot(cut.Normal) - seam) > SlashHalfWidthPx)
            return Task.CompletedTask;

        var target = CombatManager.Instance?.DebugOnlyGetState()?.Players.FirstOrDefault(player => player.NetId == netId)?.Creature;
        return target == null
            ? Task.CompletedTask
            : DanmakuBulletResolveAction.ResolveContactAsync(target, enemy, damage, SlashSite, cut.Index, DanmakuHitEffect.Wound);
    }

    private static void SpawnTeeth(
        DanmakuBulletField field, MonsterModel enemy, Rect2 bounds, Rng rng, Cut cut, float seam,
        bool rotatedBox, List<DanmakuBullet> teeth)
    {
        var laneCount = cut.Doubled ? 2 : 1;
        var negativeCount = cut.Doubled ? rng.NextInt(6, 8) : rng.NextInt(5, 9);
        var ordinal = cut.Index * (2u * DanmakuKnightToothBullet.Count);
        var tangentSize = bounds.Size.Dot(cut.Tangent) * (rotatedBox ? Mathf.Sqrt(2f) : 1f);
        var tangentCenter = bounds.GetCenter().Dot(cut.Tangent);
        var scale = bounds.Size.Y / DanmakuKnightToothBullet.DrBoxPx;
        var fullRange = tangentSize * (DanmakuKnightToothBullet.RangeDrPx / DanmakuKnightToothBullet.DrBoxPx);

        for (var side = -1; side <= 1; side += 2)
        {
            var count = side < 0 ? negativeCount : DanmakuKnightToothBullet.Count - negativeCount;
            var range = fullRange * rng.NextFloat(0.86f, 1f);
            var spacing = range / (count - 1);
            var first = tangentCenter - range * 0.5f;
            var fast = rng.NextInt(0, 2) == 0;
            var run = rng.NextInt(1, 3);
            for (var i = 0; i < count; i++)
            {
                // 同一对墨点共用横向坐标和速度，飞行中也保持前后两排间距。
                var tangent = first + spacing * i + rng.NextFloat(-0.1f, 0.1f) * spacing;
                var speedJitter = rng.NextFloat(-0.2f, 0.2f);
                for (var lane = 0; lane < laneCount; lane++)
                {
                    var laneOffset = cut.Doubled ? FrontRowOffsetPx + lane * RowSpacingPx : 0f;
                    var origin = cut.Normal * (seam + side * laneOffset) + cut.Tangent * tangent;
                    var bullet = DanmakuKnightToothBullet.Create(
                        origin, cut.Normal * side, fast, scale, speedJitter, ToothDamage);
                    if (field.SpawnAt(bullet, enemy, ToothSite, ordinal++) is { } spawned)
                        teeth.Add(spawned);
                }

                if (--run == 0)
                {
                    fast = !fast;
                    run = rng.NextInt(1, 3);
                }
            }
        }
    }

    private static async Task<bool> AnimateSplitAsync(
        DanmakuBulletField field, MonsterModel enemy, IVantomSplitHost split, bool opening, List<DanmakuBullet> teeth,
        Action<float> tick)
    {
        var elapsed = 0f;
        var activate = opening;
        return await WaitTicking(OpenSeconds, field, enemy, dt =>
        {
            elapsed += dt;
            var t = Mathf.Clamp(elapsed / OpenSeconds, 0f, 1f);
            var distance = opening ? EaseOutCubic(t) : 1f - t * t * t;
            split.SetDistance(split.MaxDistance * distance);
            tick(dt);
            if (activate && elapsed >= ToothActivateSeconds)
            {
                foreach (var tooth in teeth)
                    DanmakuKnightToothBullet.Activate(tooth);
                activate = false;
            }
        });
    }

    private static async Task<bool> WaitTicking(
        float seconds, DanmakuBulletField field, MonsterModel enemy, Action<float> tick)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsRunning(field, enemy))
                return false;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!IsRunning(field, enemy))
                return false;
            tick(dt);
            elapsed += dt;
        }

        return true;
    }

    private static float EaseOutCubic(float t)
    {
        var u = 1f - t;
        return 1f - u * u * u;
    }

    private static bool IsRunning(DanmakuBulletField field, MonsterModel enemy) =>
        !enemy.Creature.IsDead && IsFieldActive(field);

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field
        && GodotObject.IsInstanceValid(field.Node) && field.Node.IsInsideTree();

    private static async Task WhipAndSpinAsync(
        MonsterModel enemy,
        DanmakuArena arena,
        DanmakuBulletField field,
        DanmakuVantomDiamondBoxHost diamond)
    {
        using var whip = new DanmakuVantomCornerWhipHost(arena);
        var bladeX = arena.BulletCoordinateBounds.GetCenter().X;
        SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");

        var elapsed = 0f;
        while (elapsed < DanmakuVantomCornerWhipHost.TelegraphSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            DanmakuVantomScytheAim.AlignBlade(enemy.Creature, arena, bladeX, hovering: true);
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
            DanmakuVantomScytheAim.AlignBlade(enemy.Creature, arena, bladeX, hovering: true);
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
            DanmakuVantomScytheAim.AlignBlade(enemy.Creature, arena, bladeX, hovering: true);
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
            DanmakuVantomScytheAim.AlignBlade(enemy.Creature, arena, bladeX, hovering: true);
            diamond.Tick(dt);
            retractElapsed += dt;
            whip.SetRetract(retractElapsed / DanmakuVantomCornerWhipHost.RetractSeconds);
        }
    }
}
