using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>强化肢解：鞭子只给共框加速，六次竖劈各自结算。</summary>
internal static class DanmakuVantomSpinDismemberPattern
{
    private const int SlashCount = 6;
    private const float SlashHalfWidth = 14f;
    private const float FallSeconds = 0.21f;
    private const float RejoinSeconds = 0.44f;
    private const float SplitDistance = 33f;
    private const int InkDotsPerCut = 2;
    private const int InkDamage = 5;

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var shared = arena.SplitSouls?.SharedFrame;
        var frame = shared ?? new DanmakuVantomSpinFrame(arena);
        var field = arena.BulletField;
        var hits = new List<Task>(SlashCount);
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
        NRunMusicController.Instance?.UpdateMusicParameter("vantom_progress", 3f);
        // 上一回合把原版长镰举到角色上方；共框改用独立的屏幕竖切。
        NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.SpineAnimation.GetAnimationState()
            ?.SetAnimation("_tracks/charged_0", loop: true, 1);
        DanmakuVantomScytheAim.Release(enemy.Creature);
        try
        {
            if (!await WhipAsync(0.58f, null) || !await WhipAsync(0.54f, seams[0])
                || !await WhipAsync(0.49f, seams[0]))
                return;

            for (var cut = 0; cut < SlashCount; cut++)
            {
                var x = seams[cut];
                if (!await AnimateAsync(FallSeconds, t =>
                    {
                        var (edge, _) = frame.CutSpan(x);
                        frame.Aim(x, 1f, Mathf.Lerp(suspendedY, edge, t * t));
                    }))
                    return;

                var (top, bottom) = frame.CutSpan(x);
                frame.BeginCut(x);
                frame.RetractBlade(top, 1f);
                DanmakuCombatSounds.PlayWideSlashLow();
                DanmakuCombatSounds.PlayKnightCut();
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_dismember");
                hits.Add(ResolveSlashAsync(arena, enemy, damage, x, top, bottom, cut));
                SpawnInk(field, enemy, x, top, bottom, cut);

                var last = cut == SlashCount - 1;
                if (!await AnimateAsync(RejoinSeconds, t =>
                    {
                        // 先快开、再弹回。下一刀在两块还在合拢时就已标出。
                        var gap = t < 0.3f ? 1f - Mathf.Pow(1f - t / 0.3f, 2f) : (1f - t) / 0.7f;
                        frame.Spread(SplitDistance * gap);
                        if (!last && t >= 0.57f)
                        {
                            var lift = (t - 0.57f) / 0.43f;
                            frame.Aim(seams[cut + 1], lift,
                                Mathf.Lerp(suspendedY - 24f, suspendedY, lift), lift);
                        }
                        else
                        {
                            frame.RetractBlade(Mathf.Lerp(top, bottom + 26f, Mathf.Min(t * 3.6f, 1f)),
                                1f - Mathf.SmoothStep(0.24f, 0.57f, t));
                        }
                    }))
                    return;

                frame.Join();
                if (!last && !await WhipAsync(0.39f, seams[cut + 1]))
                    return;
            }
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

        async Task<bool> WhipAsync(float seconds, float? warning)
        {
            var anchor = DanmakuMonsterAnchor.TryGetVantomWhipRootGlobal(enemy.Creature);
            var root = anchor is Vector2 origin ? arena.Interior.GetGlobalTransform().AffineInverse() * origin
                : frame.Center + new Vector2(frame.Bounds.Size.X * 0.8f, 12f);
            var (startContact, startTangent) = frame.WhipTarget(root);
            if (!await AnimateAsync(seconds * 0.55f, t =>
                {
                    var (contact, tangent) = frame.WhipTarget(root);
                    var start = root - (startContact - root).Normalized() * 34f + startTangent * 28f;
                    var lash = Mathf.SmoothStep(0.30f, 1f, t);
                    var tip = start.Lerp(contact - tangent * (1f - lash) * 70f, lash);
                    frame.DrawWhip(root, tip, tangent * (-55f * Mathf.Sin(t * Mathf.Pi)), 15f, t * 9f);
                    if (warning is float x)
                        frame.Aim(x, t, suspendedY);
                }))
                return false;

            var (impact, sweep) = frame.WhipTarget(root);
            frame.AddWhipImpulse(impact, sweep);
            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
            DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 0.72f);
            var complete = await AnimateAsync(seconds * 0.45f, t =>
            {
                var retract = Mathf.SmoothStep(0.12f, 1f, t);
                var tip = (impact + sweep * (75f * Mathf.Sin(t * Mathf.Pi * 0.75f))).Lerp(root, retract);
                frame.DrawWhip(root, tip, sweep * (44f * t), Mathf.Lerp(15f, 3f, retract), t * 10f + 9f);
                if (warning is float x)
                    frame.Aim(x, t, suspendedY);
            });
            frame.HideWhip();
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

    private static void SpawnInk(DanmakuBulletField field, MonsterModel enemy, float x, float top, float bottom, int cut)
    {
        for (var i = 0; i < InkDotsPerCut; i++)
        {
            var goLeft = (cut + i) % 2 == 0;
            var y = Mathf.Lerp(top, bottom, (i + 1f) / (InkDotsPerCut + 1));
            var center = new Vector2(x + (goLeft ? -12f : 12f), y);
            if (field.SpawnAt(DanmakuKnightToothBullet.Create(center, goLeft, true, 1.65f, 0f, InkDamage, previewWound: false),
                    enemy, "vantom.dismember.spin.ink", (uint)(cut * InkDotsPerCut + i)) is { } ink)
                DanmakuKnightToothBullet.Activate(ink);
        }
    }
}
