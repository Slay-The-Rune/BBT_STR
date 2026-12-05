using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat.Patterns;

/// <summary>强化肢解：鞭子只给共框加速，六次竖劈各自结算。</summary>
internal static class DanmakuVantomSpinDismemberPattern
{
    private const int SlashCount = 6;
    private const float SlashHalfWidth = 14f;
    private const float FallSeconds = 0.21f;
    private const float RejoinSeconds = 0.44f;
    private const float FollowThroughSeconds = 0.105f;
    private const float RaiseSeconds = 0.29f;
    private const float CutRoll = 0.13f;
    private const float SplitDistance = 33f;
    private const float InkLaunchSeconds = 7f / 30f;
    private const int InkDamage = 5;

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var shared = arena.SplitSouls?.SharedFrame;
        var frame = shared ?? new DanmakuVantomSpinFrame(arena);
        var field = arena.BulletField;
        var hits = new List<Task>(SlashCount);
        using var whip = new DanmakuVantomSpinWhip(arena.Interior);
        var rng = new Rng(60u * 17u + 7919u, "bbt_str_vantom_spin_teeth");
        var bounds = arena.BulletCoordinateBounds;
        var seams = new[] { -0.25f, 0.28f, -0.48f, 0.08f, 0.48f, -0.04f }
            .Select(offset => frame.Center.X + frame.Bounds.Size.X * 0.5f * offset).ToArray();
        var suspendedY = frame.Center.Y - frame.Bounds.Size.Length() * 0.5f - 23f;
        if (shared == null)
        {
            arena.SetDefaultChromeVisible(false);
            foreach (var soul in arena.Souls)
                soul.SpinFrame = frame;
        }

        field.ConfigureBounds(bounds.Grow(80f));
        field.BeginSimulation(enemy, arena.LocalSoul);
        using var scythe = DanmakuVantomScytheAim.TakeForSpin(enemy.Creature, arena.Interior);
        var centerReady = new Vector2(frame.Center.X, suspendedY);
        var entry = scythe?.InitialTip ?? centerReady;
        try
        {
            if (!await WhipAsync(0.58f, null, t => scythe?.Pose(entry.Lerp(centerReady, t)))
                || !await WhipAsync(0.54f, seams[0], t => scythe?.Pose(centerReady.Lerp(new Vector2(seams[0], suspendedY), t)))
                || !await WhipAsync(0.49f, seams[0]))
                return;

            for (var cut = 0; cut < SlashCount; cut++)
            {
                var x = seams[cut];
                var last = cut == SlashCount - 1;
                if (!await AnimateAsync(FallSeconds, t =>
                    {
                        var (edge, _) = frame.CutSpan(x);
                        frame.Aim(x);
                        scythe?.Pose(new Vector2(x, Mathf.Lerp(suspendedY, edge, t * t)), CutRoll * t);
                    }))
                    return;

                var (top, bottom) = frame.CutSpan(x);
                frame.BeginCut(x);
                if (last)
                    NRunMusicController.Instance?.UpdateMusicParameter("vantom_progress", 3f);
                DanmakuVantomDismemberPattern.PlaySlashImpact(finale: last);
                hits.Add(ResolveSlashAsync(arena, enemy, damage, x, top, bottom, cut));
                DanmakuCombatSounds.PlayKnightBoxBreak();
                var ink = SpawnRadialInk(field, enemy, new Vector2(x, (top + bottom) * 0.5f),
                    bounds.Size.Y / DanmakuKnightToothBullet.DrBoxPx, rng, cut);
                var launched = false;
                var next = last ? centerReady : new Vector2(seams[cut + 1], suspendedY);
                var through = new Vector2(x, bottom + 30f);
                var side = Mathf.Sign(next.X - x);

                if (!await AnimateAsync(RejoinSeconds, t =>
                    {
                        // 框弹开时刀尖继续贯穿，随后沿侧弧翻回下一条竖切线上方。
                        var gap = t < 0.3f ? 1f - Mathf.Pow(1f - t / 0.3f, 2f) : (1f - t) / 0.7f;
                        frame.Spread(SplitDistance * gap);
                        var seconds = t * RejoinSeconds;
                        if (!launched && seconds >= InkLaunchSeconds)
                        {
                            launched = true;
                            foreach (var dot in ink)
                                DanmakuKnightToothBullet.Activate(dot);
                            DanmakuCombatSounds.PlayChargeShotFire();
                        }
                        if (seconds < FollowThroughSeconds)
                        {
                            var fall = seconds / FollowThroughSeconds;
                            scythe?.Pose(new Vector2(x, Mathf.Lerp(top, through.Y, 1f - (1f - fall) * (1f - fall))), CutRoll);
                        }
                        else
                        {
                            var lift = Mathf.SmoothStep(0f, 1f, (seconds - FollowThroughSeconds) / RaiseSeconds);
                            var tip = through.BezierInterpolate(through + new Vector2(side * 105f, 20f),
                                next + new Vector2(side * 65f, -48f), next, lift);
                            scythe?.Pose(tip, Mathf.Lerp(CutRoll, 0f, lift) + side * 0.21f * Mathf.Sin(lift * Mathf.Pi));
                            if (!last && lift >= 0.76f)
                                frame.Aim(next.X);
                        }
                    }))
                    return;

                frame.Join();
                foreach (var dot in ink)
                    DanmakuKnightToothBullet.DisableContact(dot);
                if (!last && !await WhipAsync(0.39f, seams[cut + 1]))
                    return;
            }

            var aboveScreen = arena.Interior.GetGlobalTransformWithCanvas().AffineInverse() * new Vector2(0f, -36f);
            await AnimateAsync(0.36f, t =>
            {
                var lift = Mathf.SmoothStep(0.32f, 1f, t);
                scythe?.Pose(centerReady with { Y = Mathf.Lerp(centerReady.Y, aboveScreen.Y, lift) });
            });
        }
        finally
        {
            if (GodotObject.IsInstanceValid(frame.Node) && frame.Node.IsInsideTree() && frame.IsCut
                && arena.SplitSouls?.DeathPlayback == null)
                frame.Join();
            if (shared == null)
            {
                foreach (var soul in arena.Souls)
                    if (soul.SpinFrame == frame)
                        soul.SpinFrame = null;
                if (GodotObject.IsInstanceValid(frame.Node))
                    frame.Node.QueueFree();
                if (GodotObject.IsInstanceValid(arena.Node) && arena.Node.IsInsideTree())
                    arena.SetDefaultChromeVisible(true);
            }
            if (arena.SplitSouls?.DeathPlayback is { } playback)
                await playback;
            if (GodotObject.IsInstanceValid(field.Node) && field.Node.IsInsideTree())
            {
                field.EndSimulation();
                field.ConfigureBounds(bounds);
            }
            await Task.WhenAll(hits);
        }

        async Task<bool> AnimateAsync(float seconds, Action<float> draw)
        {
            var elapsed = 0f;
            draw(0f);
            while (elapsed < seconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (DanmakuArenaHost.Arena != arena || enemy.Creature.IsDead
                    || !GodotObject.IsInstanceValid(frame.Node) || frame.Node.IsQueuedForDeletion())
                    return false;
                dt = Mathf.Min(dt, seconds - elapsed);
                elapsed += dt;
                frame.Advance(dt);
                draw(elapsed / seconds);
            }
            return true;
        }

        async Task<bool> WhipAsync(float seconds, float? warning, Action<float>? aimScythe = null)
        {
            var anchor = DanmakuMonsterAnchor.TryGetVantomWhipRootGlobal(enemy.Creature);
            var root = anchor is Vector2 origin ? arena.Interior.GetGlobalTransform().AffineInverse() * origin
                : frame.Center + new Vector2(frame.Bounds.Size.X * 0.8f, 12f);
            var windup = seconds * 0.55f;
            var face = frame.PickWhipFace(root, windup);
            var (startContact, startTangent) = frame.WhipTarget(face);
            whip.StartSwing(seconds);
            if (!await AnimateAsync(windup, t =>
                {
                    var (contact, tangent) = frame.WhipTarget(face);
                    var start = root - (startContact - root).Normalized() * 34f + startTangent * 28f;
                    var lash = Mathf.SmoothStep(0.30f, 1f, t);
                    var tip = start.Lerp(contact - tangent * (1f - lash) * 70f, lash);
                    whip.Aim(root, tip, Mathf.SmoothStep(0f, 0.28f, t));
                    aimScythe?.Invoke(Mathf.SmoothStep(0f, 1f, t));
                    if (warning is float x)
                        frame.Aim(x);
                }))
                return false;

            var (impact, sweep) = frame.WhipTarget(face);
            frame.AddWhipImpulse(impact, sweep);
            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
            DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 0.72f);
            var complete = await AnimateAsync(seconds * 0.45f, t =>
            {
                var retract = Mathf.SmoothStep(0.12f, 1f, t);
                var tip = (impact + sweep * (75f * Mathf.Sin(t * Mathf.Pi * 0.75f))).Lerp(root, retract);
                whip.Aim(root, tip, 1f - retract);
                if (warning is float x)
                    frame.Aim(x);
            });
            return complete;
        }
    }

    private static Task ResolveSlashAsync(
        DanmakuArena arena, MonsterModel enemy, int damage, float x, float top, float bottom, int cut)
    {
        if (arena.LocalSoul is not { ParticipatesInDanmaku: true, BoundPlayerNetId: ulong netId } soul
            || CombatManager.Instance?.DebugOnlyGetState()?.Players.FirstOrDefault(player => player.NetId == netId)
                ?.Creature is not { } target)
            return Task.CompletedTask;

        var lane = new Rect2(x - SlashHalfWidth, top, SlashHalfWidth * 2f, bottom - top);
        return lane.Intersects(soul.ActiveHalf.GetHitbox())
            ? DanmakuBulletResolveAction.ResolveContactAsync(
                target, enemy, damage, "vantom.dismember.spin.slash", (uint)cut, DanmakuHitEffect.WoundWithoutPreview)
            : Task.CompletedTask;
    }

    private static List<DanmakuBullet> SpawnRadialInk(
        DanmakuBulletField field, MonsterModel enemy, Vector2 center, float scale, Rng rng, int cut)
    {
        var count = DanmakuKnightToothBullet.Count;
        var ink = new List<DanmakuBullet>(count);
        var weight = 0;
        for (var i = 0; i < count; i++)
        {
            if (weight == 0)
                weight = rng.NextInt(0, 2) == 0 ? rng.NextInt(1, 3) : -rng.NextInt(1, 3);

            var angle = (i + 1) * Mathf.Tau / count;
            var dot = DanmakuKnightToothBullet.CreateRadialInk(
                center, angle, weight < 0, scale, rng.NextFloat(-0.2f, 0.2f), InkDamage);
            if (field.SpawnAt(dot, enemy, "vantom.dismember.spin.teeth", (uint)(cut * count + i)) is { } spawned)
                ink.Add(spawned);

            weight = Mathf.Abs(weight) == 1 ? -Math.Sign(weight) * rng.NextInt(1, 3) : weight - Math.Sign(weight);
        }
        return ink;
    }
}
