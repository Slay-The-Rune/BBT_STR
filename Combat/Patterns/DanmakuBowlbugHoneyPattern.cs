using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuBowlbugHoneyPattern
{
    internal const int PatternId = 102;
    internal const string BulletType = "bowlbug_honey_drop";
    private const string ThrowSfx = "event:/sfx/enemy/enemy_attacks/workbug_goop/workbug_goop_spit";
    private const float Gravity = 750f;
    private static readonly Vector2 DropSize = new(84f, 78f);
    private static readonly Vector2 HitSize = DropSize * 0.87f;

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState is not { } combat || !enemy.Creature.IsAlive)
            return;

        var run = RunManager.Instance?.DebugOnlyGetState();
        var seed = unchecked((int)((run?.Rng.Seed ?? 0UL) ^ (uint)(run?.TotalFloor ?? 0) * 7919u
            ^ (uint)combat.RoundNumber * 104729u ^ (enemy.Creature.CombatId ?? 0u) ^ 0x102B));
        var random = new Random(seed);
        var count = random.Next(3, 5);
        var body = DanmakuBowlbugHoneyPose.Capture(enemy, arena.Interior);
        var drops = new HashSet<DanmakuBullet>();
        var field = arena.BulletField;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        try
        {
            var atlas = GD.Load<Texture2D>("res://animations/monsters/bowlbug/bowlbug.png");
            // goop/items is the mound on the bug's back, packed 90° counterclockwise.
            var skin = new AtlasTexture { Atlas = atlas, Region = new Rect2(690f, 25f, 112f, 120f), FilterClip = true };

            for (var i = 0; i < count; i++)
            {
                var first = i == 0;
                var windup = new DanmakuBowlbugHoneyPose.Pose(first ? -22f : -16f, first ? 0.82f : 0.91f, -6f);
                var release = new DanmakuBowlbugHoneyPose.Pose(24f, 1.09f, 9f);
                if (!await AnimateAsync(first ? 0.48f : 0.24f, windup)
                    || !await AnimateAsync(0.13f, release))
                    return;

                // ProcessFrame precedes the Spine update. Give the release pose a frame to reach the bowl bone.
                await AdvanceAsync();
                if (!CanThrow())
                    return;

                var bounds = arena.BulletCoordinateBounds;
                var rim = body?.GetRimPosition() ?? new Vector2(bounds.End.X + 83f, bounds.GetCenter().Y - 68f);
                var soul = DanmakuTunnelerPattern.PickTarget(arena, random);
                var current = soul?.GetTrailSampleCenter() ?? bounds.GetCenter();
                var lead = soul?.GetTrailSampleCenterAhead(i % 2 == 0 ? 0.07f : 0.18f) ?? current;
                var offset = Vector2.FromAngle(random.NextSingle() * Mathf.Tau) * random.NextSingle() * 16f;
                var margin = HitSize * 0.5f;
                var aim = (current.MoveToward(lead, 54f) + offset).Clamp(bounds.Position + margin, bounds.End - margin);
                if (DanmakuBowlbugHoneyGround.GetPlayablePolygon(arena) is { } polygon
                    && !Geometry2D.IsPointInPolygon(aim, polygon))
                    aim = current;
                var target = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, aim, PatternId, i);
                if (!CanThrow())
                    return;
                var travel = 0.78f + random.NextSingle() * 0.14f;
                var acceleration = new Vector2(0f, Gravity);
                var launch = (target - rim) / travel - acceleration * (travel * 0.5f);
                SfxCmd.Play(ThrowSfx);
                var drop = field.SpawnAt(new DanmakuBullet
                {
                    TypeId = BulletType,
                    Position = rim - HitSize * 0.5f,
                    Velocity = launch,
                    Acceleration = acceleration,
                    VisualSize = DropSize,
                    HitboxSize = HitSize,
                    TexturePath = string.Empty,
                    TextureOverride = skin,
                    EllipticalHitbox = true,
                    CullMargin = rim.DistanceTo(target) + 120f,
                    Damage = damage,
                    GrazePoints = 2f,
                    BowlbugHoney = new DanmakuBowlbugHoneyFlight(arena, combat, target, travel),
                }, enemy, BulletType, (uint)i);
                if (drop != null)
                    drops.Add(drop);

                if (!await AnimateAsync(0.16f, new(-7f, 0.96f, 0f)))
                    return;
            }

            await AnimateAsync(0.19f, DanmakuBowlbugHoneyPose.Rest);
            body?.Dispose();
            body = null;

            while (field.IsSimulationLive(generation) && field.AnyUnconsumed(drops.Contains))
                await AdvanceAsync();
            if (field.IsSimulationLive(generation))
                await DanmakuFrameWait.WaitSecondsAsync(0.55f);
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            body?.Dispose();
            if (field.IsSimulationLive(generation))
            {
                field.RemoveBulletsWhere(drops.Contains);
                field.EndSimulation();
            }
        }

        bool CanThrow() => enemy.Creature.IsAlive && field.IsSimulationLive(generation);

        async Task<bool> AnimateAsync(float seconds, DanmakuBowlbugHoneyPose.Pose finish)
        {
            var start = body?.Current ?? DanmakuBowlbugHoneyPose.Rest;
            var elapsed = 0f;
            while (elapsed < seconds && CanThrow())
            {
                elapsed += await AdvanceAsync();
                var weight = Mathf.SmoothStep(0f, seconds, elapsed);
                body?.Apply(start.Lerp(finish, weight));
            }
            return CanThrow();
        }
    }

    private static async Task<float> AdvanceAsync()
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        return await DanmakuFrameWait.NextClampedDeltaAsync();
    }
}
