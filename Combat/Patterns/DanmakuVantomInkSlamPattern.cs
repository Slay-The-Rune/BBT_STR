using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>墨迹二档：触手抓住上下双框，三次对拍把墨球喷入两框。</summary>
internal static class DanmakuVantomInkSlamPattern
{
    private const int Slams = 3;
    private const int DotsPerSlam = 4;
    private const int TickRate = 120;
    private const float Step = 1f / TickRate;
    private const float EntryGap = 28f;
    private const float Margin = 34f;
    private const float ReferenceScreenHeight = 1080f;
    private const float WallBounce = 0.32f;
    private const float InkBounce = 0.26f;
    private const float InkScale = 0.68f;
    private static readonly Vector2 FrameSize = new(309.4f, 192.4f);

    internal static (Rect2 Top, Rect2 Bottom) EntryFrames(DanmakuArena arena)
    {
        var center = arena.BulletCoordinateBounds.GetCenter() + Vector2.Left * 184f;
        var corner = center - FrameSize * 0.5f;
        var distance = (FrameSize.Y + DanmakuArena.FrameBorderWidth * 2f + EntryGap) * 0.5f;
        return (new Rect2(corner + Vector2.Up * distance, FrameSize),
            new Rect2(corner + Vector2.Down * distance, FrameSize));
    }

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        // dm 58 2 也能在首次肢解前独立试玩。正常战斗使用已有的跨回合双半魂。
        using var temporarySplit = arena.SplitSouls == null ? new DanmakuSplitSoulSession(arena, enemy.Creature) : null;
        var split = arena.SplitSouls!;
        arena.SetDefaultChromeVisible(false);
        var ready = EntryFrames(arena);
        if (temporarySplit != null)
        {
            await split.EnterAsync(DanmakuSplitSoulSession.DefaultFrameWidth, 0f, ready);
            if (!DanmakuArenaHost.IsCurrentArena(arena) || enemy.Creature.IsDead)
                return;
        }

        split.MoveFrames(ready.Top, ready.Bottom);
        var field = arena.BulletField;
        var topInk = new List<DanmakuBullet>();
        var bottomInk = new List<DanmakuBullet>();
        var border = DanmakuArena.FrameBorderWidth;
        var top = ready.Top;
        var bottom = ready.Bottom;
        var seam = top.GetCenter().Lerp(bottom.GetCenter(), 0.5f);
        var screen = arena.Interior.GetGlobalTransformWithCanvas().AffineInverse() * arena.Interior.GetViewportRect();
        // 超宽或竖屏扩展视野时沿用同一个逻辑挥动距离，避免联机轨迹随窗口形状变化。
        var halfHeight = Mathf.Min(screen.Size.Y, ReferenceScreenHeight) * 0.5f;
        var middleY = screen.GetCenter().Y;
        var outerTop = Mathf.Min(top.Position.Y, middleY - halfHeight + Margin + border);
        var outerBottom = Mathf.Max(bottom.Position.Y, middleY + halfHeight - Margin - border - FrameSize.Y);
        var contactTop = top with { Position = new Vector2(top.Position.X, seam.Y - FrameSize.Y - border) };
        var contactBottom = bottom with { Position = new Vector2(bottom.Position.X, seam.Y + border) };
        var topLimit = top with { Position = new Vector2(top.Position.X + 40f, outerTop) };
        var bottomLimit = bottom with { Position = new Vector2(bottom.Position.X + 40f, outerBottom) };
        var pending = 0d;
        var drive = new InkGripDrive();
        var flash = 0f;

        using var upperWhip = new DanmakuVantomInkGrip(arena.Interior, -1, trailing: false);
        using var lowerWhip = new DanmakuVantomInkGrip(arena.Interior, 1, trailing: true);
        using var impact = new DanmakuVantomInkImpact(arena.Interior, seam, FrameSize.X);
        var actor = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        field.ConfigureBounds(screen);
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        try
        {
            if (!await AnimateAsync(30))
                return;

            if (enemy is Vantom)
                _ = CreatureCmd.TriggerAnim(enemy.Creature, "CHARGE_UP", 0f);
            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_inky_lance");
            if (!await AnimateAsync(17, t => drive.Reach = t)
                || !await AnimateAsync(30, t => (drive.Wrap, drive.Tension) = (t, 0.3f * t)))
                return;

            for (var slam = 0; slam < Slams; slam++)
            {
                var startTop = top;
                var startBottom = bottom;
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_extend_2");
                if (!await AnimateAsync(59, t =>
                    {
                        var swing = Mathf.Sin(t * Mathf.Pi * 0.5f);
                        top = Slide(startTop, topLimit, swing);
                        bottom = Slide(startBottom, bottomLimit, swing);
                        (drive.Load, drive.Tension) = (Mathf.SmoothStep(0f, 1f, t), 0.15f);
                    })
                    || !await AnimateAsync(38, t =>
                    {
                        var swing = t * t;
                        top = Slide(topLimit, contactTop, swing);
                        bottom = Slide(bottomLimit, contactBottom, swing);
                        (drive.Load, drive.Tension) = (1f - Mathf.SmoothStep(0f, 0.5f, t), Mathf.SmoothStep(0.1f, 0.6f, t));
                    }))
                    return;

                flash = 1f;
                upperWhip.Impact();
                lowerWhip.Impact();
                SfxCmd.Play("event:/sfx/enemy/enemy_attacks/vantom/vantom_dismember");
                DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 1.9f);
                DanmakuCombatSounds.PlayInkletPoolBreak();
                NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short, 90f);
                NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
                var topCount = slam % 2 == 0 ? DotsPerSlam - 1 : 1;
                Spray(topInk, -1, slam, topCount, startIndex: 0);
                Spray(bottomInk, 1, slam, DotsPerSlam - topCount, startIndex: topCount);

                if (!await AnimateAsync(9) || !await AnimateAsync(26, t =>
                    {
                        var rebound = Mathf.Sin(t * Mathf.Pi * 0.5f);
                        top = Slide(contactTop, ready.Top, rebound);
                        bottom = Slide(contactBottom, ready.Bottom, rebound);
                        (drive.Load, drive.Tension) = (0f, 1f - 0.65f * t);
                    }))
                    return;
            }

            if (await AnimateAsync(30, t => (drive.Wrap, drive.Tension) = (1f - t, 0.35f * (1f - t))))
                await AnimateAsync(92, t => drive.Retract = Mathf.Min(t / 0.65f, 1f));
        }
        finally
        {
            if (split.DeathPlayback is { } playback)
                await playback;
            if (field.IsSimulationLive(generation))
            {
                foreach (var bullet in topInk.Concat(bottomInk))
                    bullet.Consumed = true;
                field.EndSimulation();
                field.ConfigureBounds(arena.BulletCoordinateBounds);
            }
        }

        async Task<bool> AnimateAsync(int ticks, Action<float>? animate = null)
        {
            var tick = 0;
            while (tick < ticks)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!DanmakuArenaHost.IsCurrentArena(arena) || !field.IsSimulationLive(generation)
                    || enemy.Creature.IsDead || split.DeathPlayback != null)
                    return false;

                var root = actor?.Visuals.SpineBody?.GetGlobalBoneTransform("whip_base")?.Origin
                    ?? DanmakuMonsterAnchor.TryGetVantomWhipRootGlobal(enemy.Creature);
                var localRoot = seam + Vector2.Right * 370f;
                if (root is Vector2 anchor)
                {
                    if (actor != null)
                        anchor = anchor.Lerp(actor.VfxSpawnPosition, 0.56f);
                    localRoot = arena.Interior.GetGlobalTransform().AffineInverse() * anchor;
                }

                pending += (double)delta * TickRate;
                while (pending >= 1d && tick < ticks)
                {
                    pending -= 1d;
                    var previousTop = top.Position;
                    var previousBottom = bottom.Position;
                    tick++;
                    animate?.Invoke(tick / (float)ticks);
                    StepInk(topInk, top, (top.Position - previousTop) * TickRate, -1);
                    StepInk(bottomInk, bottom, (bottom.Position - previousBottom) * TickRate, 1);
                    upperWhip.Advance(localRoot + new Vector2(18f, -20f), top.Grow(border), drive);
                    lowerWhip.Advance(localRoot + new Vector2(18f, 20f), bottom.Grow(border), drive);
                    flash = Mathf.Max(0f, flash - Step * 3.7f);
                }

                split.MoveFrames(top, bottom);
                upperWhip.Present();
                lowerWhip.Present();
                impact.Pose(flash);
            }
            return true;
        }

        void Spray(List<DanmakuBullet> ink, int direction, int slam, int count, int startIndex)
        {
            var opening = Mathf.DegToRad(61f);
            for (var i = 0; i < count; i++)
            {
                var spread = count == 1 ? 0f : i / (count - 1f) * 2f - 1f;
                var angle = spread * opening + Mathf.DegToRad((slam - 1) * 4f);
                var ray = new Vector2(Mathf.Sin(angle), direction * Mathf.Cos(angle));
                var speed = 248f + (i * 53 + slam * 41) % 100;
                var origin = seam + new Vector2(spread * 22f, direction * (border + 10f));
                var ordinal = (uint)(slam * DotsPerSlam + startIndex + i);
                if (DanmakuInkletRain.SpawnSplinter(field, enemy, damage, origin, ray * speed,
                        "vantom.ink.slam.splinter", ordinal, InkScale) is { } bullet)
                    ink.Add(bullet);
            }
        }
    }

    private static Rect2 Slide(Rect2 start, Rect2 end, float t) =>
        new(start.Position.Lerp(end.Position, t), start.Size);

    private static void StepInk(List<DanmakuBullet> ink, Rect2 bounds, Vector2 frameVelocity, int direction)
    {
        ink.RemoveAll(bullet => bullet.Consumed);
        for (var i = 0; i < ink.Count; i++)
        {
            var motion = ink[i].InkletRuntime!;
            motion.FallT += Step;
            var acceleration = frameVelocity * 0.72f + Vector2.Down * (direction * 42f) - motion.Velocity * 0.9f;
            motion.Velocity += acceleration * Step;
            motion.Center += motion.Velocity * Step;
            Contain(motion, bounds, frameVelocity);
        }

        // 等质量圆球。先修正重叠，再沿接触法线交换一部分动量。
        for (var i = 0; i < ink.Count; i++)
        {
            var a = ink[i].InkletRuntime!;
            for (var j = i + 1; j < ink.Count; j++)
            {
                var b = ink[j].InkletRuntime!;
                var separation = b.Center - a.Center;
                var diameter = a.Radius + b.Radius;
                if (separation.LengthSquared() >= diameter * diameter)
                    continue;

                var distance = separation.Length();
                var normal = distance > 0.001f ? separation / distance : Vector2.Right;
                var correction = normal * ((diameter - distance) * 0.5f);
                a.Center -= correction;
                b.Center += correction;
                var approach = (a.Velocity - b.Velocity).Dot(normal);
                if (approach > 0f)
                {
                    var impulse = normal * (approach * (1f + InkBounce) * 0.5f);
                    a.Velocity -= impulse;
                    b.Velocity += impulse;
                }
            }
        }

        foreach (var bullet in ink)
        {
            var motion = bullet.InkletRuntime!;
            Contain(motion, bounds, frameVelocity);
            bullet.Position = motion.Center - bullet.VisualSize * 0.5f;
        }
    }

    private static void Contain(DanmakuInkletRuntime ink, Rect2 bounds, Vector2 frameVelocity)
    {
        var safe = bounds.Grow(-ink.Radius);
        var clamped = ink.Center.Clamp(safe.Position, safe.End);
        var relative = ink.Velocity - frameVelocity;
        if ((ink.Center.X - clamped.X) * relative.X > 0f)
            ink.Velocity = ink.Velocity with { X = frameVelocity.X - relative.X * WallBounce };
        if ((ink.Center.Y - clamped.Y) * relative.Y > 0f)
            ink.Velocity = ink.Velocity with { Y = frameVelocity.Y - relative.Y * WallBounce };
        ink.Center = clamped;
    }
}
