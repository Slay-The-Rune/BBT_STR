using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuTunnelerBitePattern
{
    internal const int PatternId = 110;
    internal const string DirtType = "tunneler_dirt";

    private const float FlatHeightRatio = 0.66f;
    private const float FlattenSeconds = 0.35f;
    private const float RestoreSeconds = 0.30f;
    private const float BurrowSeconds = 0.42f;
    private const float TunnelSeconds = 0.64f;
    private const float EmergeSeconds = 0.47f;
    private const float DigSeconds = 2.15f;
    private const int DirtCount = 12;
    private const float DigLead = 0.12f;
    private const float DigSpan = 0.82f;
    private const float Gravity = 980f;
    private const float CullMargin = 640f;
    private const float SpineAboveFeet = 26f;
    private const float OutsideGap = 148f;
    private static readonly Vector2 StandingOffset = Vector2.Up * SpineAboveFeet;
    private const string BurrowSfx = "event:/sfx/enemy/enemy_attacks/burrowing_bug/burrowing_bug_burrow";
    private const string AttackSfx = "event:/sfx/enemy/enemy_attacks/burrowing_bug/burrowing_bug_attack";

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena)
            return;

        var field = arena.BulletField;
        var random = DanmakuPatternRandom.Create("tunneler.bite");
        var originalSize = arena.OuterSize;
        var originalOffset = arena.LayoutOffset;
        Node2D? mound = null;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;

        try
        {
            await TweenHeight(arena, field, enemy, originalSize.Y * FlatHeightRatio, FlattenSeconds);

            using (var actor = DanmakuTunnelerVisuals.Create(arena, enemy, DanmakuTunnelerVisuals.Presentation.Grounded))
            {
                var bounds = arena.BulletCoordinateBounds;
                var stand = new Vector2(bounds.End.X + OutsideGap, bounds.End.Y - SpineAboveFeet);
                if (actor != null)
                {
                    mound = CreateMound(arena);
                    actor.Play("idle_loop");
                    await TravelUnderground(actor, mound, enemy, actor.HomePosition, stand, faceRightAtStart: false);
                }

                await Dig(field, enemy, damage, random, bounds, stand, actor);

                if (actor != null && mound != null)
                    await TravelUnderground(actor, mound, enemy, stand, actor.HomePosition, faceRightAtStart: true);
            }

            await TweenHeight(arena, field, enemy, originalSize.Y, RestoreSeconds);
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
            // A counterattack can kill the attacker while the arena is still open.
        }
        finally
        {
            if (GodotObject.IsInstanceValid(mound))
            {
                mound!.Hide();
                mound.QueueFree();
            }

            if (GodotObject.IsInstanceValid(arena.Node)
                && !Mathf.IsEqualApprox(arena.OuterSize.Y, originalSize.Y))
            {
                var down = arena.SetOuterHeightKeepBottom(originalSize.Y);
                ShiftFrame(arena, field, -down);
            }

            if (GodotObject.IsInstanceValid(arena.Node))
                arena.ApplyLayoutOffset(originalOffset);

            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static async Task TweenHeight(DanmakuArena arena, DanmakuBulletField field, MonsterModel enemy, float height, float seconds)
    {
        var from = arena.OuterSize.Y;
        await DanmakuTunnelerPattern.Animate(enemy, seconds, t =>
        {
            var down = arena.SetOuterHeightKeepBottom(Mathf.Lerp(from, height, Smooth(t)));
            ShiftFrame(arena, field, -down);
        });
    }

    private static void ShiftFrame(DanmakuArena arena, DanmakuBulletField field, float dy)
    {
        if (Mathf.IsZeroApprox(dy))
            return;

        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.ShiftInteriorPosition(dy);
            soul.ClampIntoPlayable();
        }

        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId == "tunneler_dirt")
                bullet.Position += new Vector2(0f, dy);
        });
    }

    private static Node2D CreateMound(DanmakuArena arena)
    {
        var mound = new Node2D { Name = "TunnelerBiteMound", ZAsRelative = false, ZIndex = 3, Visible = false };
        mound.AddChild(new Sprite2D
        {
            Name = "Wake",
            Texture = DanmakuTunnelerVisuals.DirtBack,
            Scale = new Vector2(0.29f, 0.22f),
        });
        mound.AddChild(new Sprite2D
        {
            Texture = DanmakuTunnelerVisuals.DirtBack,
            Position = new Vector2(0f, -6f),
            Scale = new Vector2(0.42f, 0.42f),
        });
        mound.AddChild(new Sprite2D
        {
            Texture = DanmakuTunnelerVisuals.DirtTop,
            Position = new Vector2(0f, 5f),
            Scale = new Vector2(0.42f, 0.42f),
        });
        arena.Interior.AddChild(mound);
        return mound;
    }

    private static async Task TravelUnderground(DanmakuTunnelerVisuals actor, Node2D mound, MonsterModel enemy,
        Vector2 from, Vector2 to, bool faceRightAtStart)
    {
        var entry = from - StandingOffset;
        var exit = to - StandingOffset;
        actor.PlaceAtGround(entry, StandingOffset, 1f, faceRightAtStart, 4);
        actor.SetVisible(true);
        actor.Play("burrow", BurrowSeconds, mixSeconds: 0.06f);
        SfxCmd.Play(BurrowSfx);
        await DanmakuTunnelerPattern.Animate(enemy, BurrowSeconds);
        actor.SetVisible(false);

        var wake = mound.GetNode<Sprite2D>("Wake");
        mound.Show();
        await DanmakuTunnelerPattern.Animate(enemy, TunnelSeconds, t =>
        {
            var travel = Smooth(t);
            mound.Position = SurfaceAt(travel);
            var compression = 0.72f + 0.16f * Mathf.Sin(t * Mathf.Pi);
            mound.Scale = new Vector2(1f + 0.11f * Mathf.Sin(t * Mathf.Pi), compression);
            mound.Modulate = Colors.White;
            wake.Position = (SurfaceAt(Smooth(Mathf.Max(0f, t - 0.20f))) - mound.Position) / mound.Scale;
            wake.Modulate = new Color(1f, 1f, 1f, 0.65f * Mathf.Sin(t * Mathf.Pi));
        });

        // Turn while buried. The body emerges at the same ground point where the wake stops.
        var faceRight = !faceRightAtStart;
        actor.PlaceAtGround(exit, Vector2.Down * 190f, 1f, faceRight, 4);
        actor.Play("idle_loop");
        actor.SetVisible(true);
        SfxCmd.Play(BurrowSfx);
        await DanmakuTunnelerPattern.Animate(enemy, EmergeSeconds, t =>
        {
            const float crestAt = 0.70f;
            var rise = t < crestAt
                ? Mathf.Lerp(190f, StandingOffset.Y - 12f, Smooth(t / crestAt))
                : Mathf.Lerp(StandingOffset.Y - 12f, StandingOffset.Y, Smooth((t - crestAt) / (1f - crestAt)));
            var lean = (faceRight ? 1f : -1f) * 0.09f * Mathf.Sin(t * Mathf.Pi);
            actor.PlaceAtGround(exit, new Vector2(0f, rise), 1f, faceRight, 4, lean);
            var lift = Mathf.Sin(t * Mathf.Pi);
            mound.Scale = new Vector2(1f + 0.18f * lift, 0.72f + 0.20f * lift);
            mound.Modulate = new Color(1f, 1f, 1f, 1f - Smooth(t));
        });
        mound.Hide();

        Vector2 SurfaceAt(float t) => entry.Lerp(exit, t) + Vector2.Down * (14f * Mathf.Sin(t * Mathf.Pi));
    }

    private static async Task Dig(DanmakuBulletField field, MonsterModel enemy, int damage, Random random, Rect2 bounds,
        Vector2 stand, DanmakuTunnelerVisuals? actor)
    {
        var thrown = 0;
        SfxCmd.Play(AttackSfx);
        await DanmakuTunnelerPattern.Animate(enemy, DigSeconds, t =>
        {
            var scrape = new Vector2(Mathf.Sin(t * Mathf.Tau * 3f) * 9f, Mathf.Abs(Mathf.Sin(t * Mathf.Tau * 2.2f)) * 6f);
            actor?.PlaceAtGround(stand - StandingOffset, StandingOffset + scrape * Mathf.Sin(t * Mathf.Pi), 1f, faceRight: true, 4);
            var slot = DigLead + thrown * (DigSpan / DirtCount);
            while (thrown < DirtCount && t >= slot)
            {
                ThrowDirt(field, enemy, damage, random, bounds, stand);
                thrown++;
                slot = DigLead + thrown * (DigSpan / DirtCount);
            }
        });
    }

    private static void ThrowDirt(DanmakuBulletField field, MonsterModel enemy, int damage, Random random, Rect2 bounds, Vector2 stand)
    {
        var large = random.Next(3) == 1;
        var size = large ? new Vector2(24f, 22f) : new Vector2(15f, 13f);
        var hitbox = size * 0.76f;
        var start = stand + new Vector2(-104f, -52f) + new Vector2(random.NextSingle() * 18f, random.NextSingle() * 12f);
        var target = new Vector2(
            Mathf.Lerp(bounds.Position.X + 36f, bounds.End.X - 28f, random.NextSingle()),
            Mathf.Lerp(bounds.Position.Y + 28f, bounds.End.Y - 28f, random.NextSingle()));
        var flight = Mathf.Lerp(0.55f, 1.12f, random.NextSingle());
        var delta = target - start;
        var velocity = new Vector2(delta.X / flight, (delta.Y - 0.5f * Gravity * flight * flight) / flight);
        field.Spawn(new DanmakuBullet
        {
            TypeId = DirtType,
            Position = start - hitbox * 0.5f,
            Velocity = velocity,
            Acceleration = new Vector2(0f, Gravity),
            CullMargin = CullMargin,
            VisualSize = size,
            HitboxSize = hitbox,
            TexturePath = string.Empty,
            TextureOverride = DanmakuTunnelerVisuals.Chunk(large),
            Damage = damage,
            GrazePoints = 2,
        }, enemy, "tunneler.bite.dirt");
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
