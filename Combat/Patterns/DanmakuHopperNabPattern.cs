using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuHopperNabPattern
{
    internal const int PatternId = 109;
    private const float FlightSeconds = 1.38f;
    private const float FirstImpact = 0.52f;
    private const float SecondImpact = 0.88f;
    private const string HoverSfx = "event:/sfx/ui/clicks/ui_hover";

    private sealed class Throw(DanmakuHopperUiFragment visual, Vector2 start, float landingX, int index, bool heavy)
    {
        internal DanmakuHopperUiFragment Visual { get; } = visual;
        internal Vector2 Start { get; } = start;
        internal float LandingX { get; } = landingX;
        internal int Index { get; } = index;
        internal bool Heavy { get; } = heavy;
        internal float Age { get; set; }
        internal DanmakuBullet? Contact { get; set; }
    }

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        using var stage = new DanmakuHopperStage(arena, enemy);
        using var topBar = new DanmakuHopperTopBar(stage);
        using var antenna = new DanmakuHopperAntenna(stage.Layer);
        var random = DanmakuPatternRandom.Create("hopper.nab.slots");
        var candidates = Enumerable.Range(0, DanmakuHopperTopBar.SlotCount).Where(slot => slot != DanmakuHopperTopBar.Health).ToArray();
        random.Shuffle(candidates.AsSpan());
        // Keep the same shuffle and throw indices even if a local HUD mod hides
        // a slot. Only the missing icon borrows a visible spare.
        int[] slots = [.. candidates.Take(7), DanmakuHopperTopBar.Health];
        var spare = new Queue<int>(candidates.Skip(7).Where(topBar.HasIcon));
        for (var i = 0; i < slots.Length - 1; i++)
            if (!topBar.HasIcon(slots[i]) && spare.TryDequeue(out var alternate))
                slots[i] = alternate;
        var originalHeight = arena.OuterSize.Y;
        var canResize = DanmakuPhase.CanChangeLayout;
        var flights = new List<Throw>(2);
        var time = 0f;

        try
        {
            if (canResize)
            {
                await DanmakuHopperStage.AnimateAsync(enemy, 0.35f, t =>
                {
                    ResizeArena(arena, Mathf.Lerp(originalHeight, 180f, DanmakuHopperStage.Smooth(t)));
                    stage.UpdateLayerTransform();
                });
            }

            var bounds = arena.BulletCoordinateBounds;
            var tip = stage.AntennaRoot(bounds);
            var outline = new Line2D { Closed = true, Width = 2.5f, Antialiased = true, DefaultColor = new Color("ffe0a4") };
            var aimLine = new Line2D { Width = 2f, DefaultColor = new Color(1f, 0.76f, 0.41f, 0.60f) };
            stage.Layer.AddChild(outline);
            stage.Layer.AddChild(aimLine);
            var lastTime = 0f;

            async Task Animate(float seconds, Action<float> update)
            {
                var start = time;
                await DanmakuHopperStage.AnimateAsync(enemy, seconds, t =>
                {
                    time = start + t * seconds;
                    var step = time - lastTime;
                    lastTime = time;
                    stage.UpdateLayerTransform();
                    for (var i = flights.Count - 1; i >= 0; i--)
                        if (UpdateThrow(stage, enemy, bounds, flights[i], step, damage))
                            flights.RemoveAt(i);

                    update(t);
                });
            }

            void Pose(Vector2 position, bool grab = false)
            {
                tip = position;
                antenna.SetPose(stage.AntennaRoot(bounds), tip, time, grab);
            }

            for (var i = 0; i < slots.Length; i++)
            {
                var slot = slots[i];
                var heavy = slot == DanmakuHopperTopBar.Health;
                foreach (var neighbor in NearbySlots(slot))
                {
                    var from = tip;
                    SfxCmd.Play(HoverSfx);
                    await Animate(0.11f, t =>
                    {
                        var destination = topBar.PositionOf(neighbor);
                        Pose(from.Lerp(destination, DanmakuHopperStage.Smooth(t)));
                        PointOut(outline, destination, topBar.SizeOf(neighbor), Mathf.Sin(t * Mathf.Pi) * 0.15f);
                    });
                }

                var alive = enemy.CombatState?.PlayerCreatures.Where(creature => creature.IsAlive && creature.Player != null).ToArray() ?? [];
                var target = alive.Length == 0 ? null : alive[random.Next(alive.Length)].Player?.NetId;
                var sampled = DanmakuHopperStage.SoulCenter(arena, target, bounds);
                var locked = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, sampled, PatternId, i);
                var landing = Mathf.Clamp(locked.X, bounds.Position.X + 40f, bounds.End.X - 40f);
                var origin = tip;
                var strain = false;
                SfxCmd.Play(HoverSfx);
                await Animate(heavy ? 0.45f : 0.30f, t =>
                {
                    var source = topBar.PositionOf(slot);
                    var wobble = new Vector2(Mathf.Sin(t * Mathf.Tau * 3f), t * t) * (heavy ? 13f : 3f);
                    Pose(origin.Lerp(source, DanmakuHopperStage.Smooth(Mathf.Min(1f, t * 4f))) + wobble, grab: t > 0.35f);
                    PointOut(outline, source + wobble, topBar.SizeOf(slot) * (1.12f + t * 0.12f), wobble.X * 0.015f);
                    aimLine.Points = [tip, new Vector2(landing, bounds.End.Y - 7f)];
                    if (heavy && !strain && t >= 0.66f)
                    {
                        strain = true;
                        SfxCmd.Play(HoverSfx);
                    }
                });

                outline.Points = [];
                aimLine.Points = [];
                SfxCmd.Play(DanmakuHopperStage.StealSfx);
                var visual = topBar.Take(slot);
                visual.Root.Position = tip;
                flights.Add(new Throw(visual, tip, landing, i, heavy));
                var release = tip;
                await Animate(heavy ? FlightSeconds : 0.21f, t =>
                    Pose(release.Lerp(stage.AntennaRoot(bounds), DanmakuHopperStage.Smooth(Mathf.Min(1f, t * (heavy ? 1.4f : 0.75f))))));
            }

            await Animate(0.30f, t =>
            {
                if (canResize)
                    ResizeArena(arena, Mathf.Lerp(180f, originalHeight, DanmakuHopperStage.Smooth(t)));
                stage.UpdateLayerTransform();
                Pose(stage.AntennaRoot(arena.BulletCoordinateBounds));
                topBar.RestoreAlpha(DanmakuHopperStage.Smooth(t));
            });
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // Restore the bars and the battle box if a reaction kills the Hopper mid-throw.
        }
        finally
        {
            foreach (var flight in flights)
                if (flight.Contact is { } hitbox)
                    stage.RemoveContact(hitbox);

            if (canResize && GodotObject.IsInstanceValid(arena.Node))
                ResizeArena(arena, originalHeight);
        }
    }

    private static void ResizeArena(DanmakuArena arena, float height)
    {
        var topDelta = arena.SetOuterHeightKeepBottom(height);
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.Node.Position -= Vector2.Down * topDelta;
            soul.ClampIntoPlayable();
        }
    }

    private static IEnumerable<int> NearbySlots(int slot)
    {
        yield return (slot + DanmakuHopperTopBar.SlotCount - 2) % DanmakuHopperTopBar.SlotCount;
        yield return (slot + DanmakuHopperTopBar.SlotCount - 1) % DanmakuHopperTopBar.SlotCount;
    }

    private static void PointOut(Line2D outline, Vector2 center, Vector2 size, float angle)
    {
        var half = size * 0.5f;
        outline.Points = [center + (-half).Rotated(angle), center + new Vector2(half.X, -half.Y).Rotated(angle),
            center + half.Rotated(angle), center + new Vector2(-half.X, half.Y).Rotated(angle)];
    }

    private static bool UpdateThrow(DanmakuHopperStage stage, MonsterModel enemy, Rect2 bounds, Throw flight, float delta, int damage)
    {
        if (flight.Age < FirstImpact && flight.Age + delta >= FirstImpact && flight.Heavy)
        {
            DanmakuCombatSounds.PlaySoulHurt();
            NGame.Instance?.ScreenShake(ShakeStrength.VeryWeak, ShakeDuration.Short, 90f);
        }

        flight.Age += delta;
        var age = flight.Age;
        if (age >= FlightSeconds - 0.0001f)
        {
            if (flight.Contact is { } done)
                stage.RemoveContact(done);
            flight.Visual.Root.Hide();
            flight.Visual.Root.QueueFree();
            return true;
        }

        var size = flight.Visual.FragmentSize;
        var floor = bounds.End.Y - size.Y * 0.57f;
        var direction = flight.LandingX < bounds.GetCenter().X ? -1f : 1f;
        var entrance = new Vector2(flight.LandingX - direction * 54f, -size.Y);
        var secondX = flight.LandingX + direction * 33f;
        Vector2 point;
        if (age < 0.20f)
            point = flight.Start.Lerp(entrance, DanmakuHopperStage.Smooth(age / 0.20f));
        else if (age < FirstImpact)
        {
            var t = (age - 0.20f) / (FirstImpact - 0.20f);
            point = new Vector2(Mathf.Lerp(entrance.X, flight.LandingX, t), Mathf.Lerp(entrance.Y, floor, t * t));
        }
        else if (age < SecondImpact)
        {
            var t = (age - FirstImpact) / (SecondImpact - FirstImpact);
            point = new Vector2(Mathf.Lerp(flight.LandingX, secondX, t), floor - 4f * t * (1f - t) * (flight.Heavy ? 52f : 66f));
        }
        else
        {
            var t = (age - SecondImpact) / (FlightSeconds - SecondImpact);
            var end = direction < 0f ? bounds.Position.X - size.X : bounds.End.X + size.X;
            point = new Vector2(Mathf.Lerp(secondX, end, t), floor - 4f * t * (1f - t) * 38f);
            flight.Visual.Root.Modulate = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0.58f, 1f, t));
        }

        flight.Visual.Root.Position = point;
        flight.Visual.Root.Rotation = direction * Mathf.Sin(age * 12f) * (flight.Heavy ? 0.17f : 0.28f);
        if (age >= 0.20f)
        {
            var hitbox = size * 0.85f;
            flight.Contact ??= stage.Contact(enemy, "hopper.top_bar", (uint)flight.Index, point, hitbox, damage, flight.Heavy ? 3f : 2f);
            flight.Contact.Position = point - hitbox * 0.5f;
        }

        return false;
    }
}
