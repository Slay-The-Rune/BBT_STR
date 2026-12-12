using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=104</c> <c>d=0</c> 盛碗虫（丝）毒性喷吐：
/// 先后喷出 6 团带绿色描边与原版虚弱图标的无伤黏液，节奏错开留出躲避通道；
/// 可消弹、可擦弹（1），每团命中立即给予该玩家 1 层虚弱，全躲免除虚弱。
/// </summary>
internal static class DanmakuBowlbugSpitPattern
{
    internal const int PatternId = 104;

    private const string SpitSfx = "event:/sfx/enemy/enemy_attacks/workbug_silk/workbug_silk_spit";
    private const int WaveCount = 2;
    private const int BlobsPerWave = 3;
    private const float CastLeadSeconds = 0.16f;
    private const float IntraWaveIntervalSeconds = 0.24f;
    private const float InterWavePauseSeconds = 0.62f;
    private const float GravityPxPerSec2 = 260f;
    private const float DrainMaxSeconds = 3.2f;

    private static readonly Vector2 BlobVisualSize = new(46f, 34f);
    private static readonly Vector2 BlobHitboxSize = new(24f, 20f);
    private static readonly Color GlowColor = new(0.32f, 1f, 0.28f, 0.34f);
    private static readonly Color OutlineColor = new(0.58f, 1f, 0.45f, 0.96f);
    private static readonly Color SlimeTint = new(0.56f, 1f, 0.44f, 1f);
    private static readonly Color BadgeBackdrop = new(0.06f, 0.18f, 0.06f, 0.78f);

    private static Texture2D? _cachedWeakIcon;
    private static bool _weakIconLoaded;

    internal static Task RunAsync(MonsterModel enemy, int _) =>
        DanmakuArenaHost.Arena is { } arena
            ? new Sequence(arena, enemy).RunAsync()
            : Task.CompletedTask;

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var center = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(center - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var size = data.VisualSize;
        var center = size * 0.5f;
        var root = new Control
        {
            Name = "Bullet_bowlbug_silk_spit",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = size,
            Size = size,
            Position = data.Position,
        };

        var bodyPivot = new Node2D
        {
            Name = "BodyPivot",
            Position = center,
            Rotation = data.Velocity.LengthSquared() > 1f ? data.Velocity.Angle() : Mathf.Pi,
        };
        bodyPivot.Draw += () => DrawGreenOutline(bodyPivot);
        root.AddChild(bodyPivot);

        var spitTexture = DanmakuBowlbugStage.SliceSpit();
        if (spitTexture != null)
        {
            // bowlbug.atlas 的 spit 为 rotate:90（逆时针存入图集），顺时针转 90° 还原水平朝向。
            var sprite = new Sprite2D
            {
                Name = "SpitSprite",
                Texture = spitTexture,
                Rotation = Mathf.Pi * 0.5f,
                Scale = new Vector2(0.86f, 0.86f),
                Modulate = SlimeTint,
            };
            bodyPivot.AddChild(sprite);
        }

        var badge = new Node2D
        {
            Name = "WeakBadge",
            Position = center,
            ZIndex = 1,
        };
        badge.Draw += () =>
        {
            badge.DrawCircle(Vector2.Zero, 10.5f, BadgeBackdrop, antialiased: true);
            badge.DrawArc(Vector2.Zero, 10.5f, 0f, Mathf.Tau, 24, OutlineColor, 1.5f, true);
        };
        root.AddChild(badge);

        var iconTexture = LoadWeakIcon();
        if (iconTexture != null)
        {
            const float iconSize = 18f;
            root.AddChild(new TextureRect
            {
                Name = "WeakIcon",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = iconTexture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Position = center - new Vector2(iconSize, iconSize) * 0.5f,
                Size = new Vector2(iconSize, iconSize),
                ZIndex = 2,
            });
        }

        SyncVisual(root, data);
        return root;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        if (node.GetNodeOrNull<Node2D>("BodyPivot") is { } pivot)
        {
            if (data.Velocity.LengthSquared() > 1f)
                pivot.Rotation = data.Velocity.Angle();
            var phase = data.BowlbugSpitRuntime?.Phase ?? 0f;
            var elapsed = data.BowlbugSpitRuntime?.Elapsed ?? 0f;
            var pulse = 1f + Mathf.Sin(elapsed * 14f + phase) * 0.06f;
            pivot.Scale = new Vector2(pulse, 2f - pulse);
        }
    }

    private static void DrawGreenOutline(Node2D node)
    {
        DrawEllipse(node, new Vector2(21f, 13.5f), GlowColor, filled: true);
        DrawEllipse(node, new Vector2(19f, 11.5f), OutlineColor, filled: false, width: 2.2f);
    }

    private static void DrawEllipse(Node2D node, Vector2 radii, Color color, bool filled, float width = 1f)
    {
        const int segments = 24;
        var points = new Vector2[filled ? segments : segments + 1];
        for (var i = 0; i < segments; i++)
        {
            var angle = i * Mathf.Tau / segments;
            points[i] = new Vector2(Mathf.Cos(angle) * radii.X, Mathf.Sin(angle) * radii.Y);
        }

        if (filled)
        {
            node.DrawColoredPolygon(points, color);
        }
        else
        {
            points[segments] = points[0];
            node.DrawPolyline(points, color, width, antialiased: true);
        }
    }

    internal static Texture2D? LoadWeakIcon()
    {
        if (_weakIconLoaded)
            return _cachedWeakIcon;

        _weakIconLoaded = true;
        try
        {
            var weak = ModelDb.Power<WeakPower>();
            _cachedWeakIcon = weak?.Icon ?? weak?.BigIcon;
        }
        catch
        {
            _cachedWeakIcon = null;
        }

        if (_cachedWeakIcon == null)
        {
            const string packed = "res://images/atlases/power_atlas.sprites/weak_power.tres";
            if (ResourceLoader.Exists(packed))
                _cachedWeakIcon = GD.Load<Texture2D>(packed);
        }

        return _cachedWeakIcon;
    }

    private sealed class Sequence(DanmakuArena arena, MonsterModel enemy)
    {
        private readonly DanmakuBulletField _field = arena.BulletField;
        private readonly List<DanmakuBullet> _spawned = [];

        internal async Task RunAsync()
        {
            if (!enemy.Creature.IsAlive)
                return;

            var combat = enemy.CombatState;
            var run = RunManager.Instance?.DebugOnlyGetState();
            var seed = unchecked((int)((run?.Rng.Seed ?? 0UL) ^ (uint)(run?.TotalFloor ?? 0) * 7919u
                ^ (uint)(combat?.RoundNumber ?? 0) * 104729u ^ (enemy.Creature.CombatId ?? 0u) ^ 0x104B));
            var random = new Random(seed);

            _field.BeginSimulation(enemy, arena.LocalSoul);
            var generation = _field.SimulationGeneration;
            try
            {
                var bounds = arena.BulletCoordinateBounds;
                var activeBox = ResolveActiveBox(combat, bounds);
                var origin = ResolveSpitOrigin(bounds);
                var cullMargin = Mathf.Max(220f, origin.DistanceTo(activeBox.GetCenter()) + 160f);

                uint ordinal = 0;
                int[] previousOrder = [-1, -1, -1];
                for (var wave = 0; wave < WaveCount; wave++)
                {
                    if (!CanContinue())
                        break;

                    PlaySpitCast();
                    if (!await WaitSecondsAsync(CastLeadSeconds))
                        break;

                    var lanes = BuildLaneOrder(random, previousOrder);
                    previousOrder = lanes;
                    for (var i = 0; i < BlobsPerWave; i++)
                    {
                        if (!CanContinue())
                            break;

                        SpawnBlob(origin, activeBox, lanes[i], wave, ordinal++, cullMargin, random);
                        if (i < BlobsPerWave - 1 && !await WaitSecondsAsync(IntraWaveIntervalSeconds))
                            break;
                    }

                    if (wave < WaveCount - 1 && !await WaitSecondsAsync(InterWavePauseSeconds))
                        break;
                }

                await DrainBlobsAsync();
            }
            finally
            {
                if (_field.SimulationGeneration == generation)
                {
                    _field.RemoveBulletsWhere(_spawned.Contains);
                    _field.EndSimulation();
                }
            }
        }

        private void SpawnBlob(
            Vector2 origin,
            Rect2 activeBox,
            int laneIndex,
            int wave,
            uint ordinal,
            float cullMargin,
            Random random)
        {
            // 三条错开高度带（上/中/下），每团时间错开 0.24s，给红魂留出明确穿行通道。
            var laneFraction = laneIndex switch
            {
                0 => 0.20f,
                1 => 0.50f,
                _ => 0.80f,
            };
            var jitterY = (float)((random.NextDouble() * 2.0 - 1.0) * activeBox.Size.Y * 0.055f);
            var targetX = activeBox.Position.X + activeBox.Size.X * (wave == 0 ? 0.44f : 0.38f);
            var targetY = Mathf.Clamp(
                activeBox.Position.Y + activeBox.Size.Y * laneFraction + jitterY,
                activeBox.Position.Y + 18f,
                activeBox.End.Y - 18f);
            var through = new Vector2(targetX, targetY);

            var flightSeconds = 0.78f + (float)random.NextDouble() * 0.16f;
            var vx = (through.X - origin.X) / flightSeconds;
            var vy = (through.Y - origin.Y - 0.5f * GravityPxPerSec2 * flightSeconds * flightSeconds) / flightSeconds;

            var spawnOrigin = origin + new Vector2(0f, (float)((random.NextDouble() * 2.0 - 1.0) * 10.0));
            var bullet = _field.SpawnAt(new DanmakuBullet
            {
                TypeId = DanmakuBulletResolveNetAction.WeakSpitTypeId,
                Position = spawnOrigin - BlobVisualSize * 0.5f,
                Velocity = new Vector2(vx, vy),
                Acceleration = new Vector2(0f, GravityPxPerSec2),
                VisualSize = BlobVisualSize,
                HitboxSize = BlobHitboxSize,
                TexturePath = string.Empty,
                EllipticalHitbox = true,
                CullMargin = cullMargin,
                Damage = 0,
                GrazePoints = 1f,
                Indestructible = false,
                SharedHitPlayers = null,
                BowlbugSpitRuntime = new DanmakuBowlbugSpitRuntime
                {
                    Phase = (float)(random.NextDouble() * Mathf.Tau),
                },
            }, enemy, DanmakuBulletResolveNetAction.WeakSpitTypeId, ordinal);

            if (bullet != null)
                _spawned.Add(bullet);
        }

        private async Task DrainBlobsAsync()
        {
            var exitRect = arena.BulletCoordinateBounds.Grow(64f);
            var elapsed = 0f;
            while (elapsed < DrainMaxSeconds && GodotObject.IsInstanceValid(arena.Node))
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                if (!_field.AnyUnconsumed(b => _spawned.Contains(b) && !HasClearedArena(b, exitRect)))
                    return;

                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }

        private static bool HasClearedArena(DanmakuBullet bullet, Rect2 exitRect)
        {
            var visual = new Rect2(bullet.Position, bullet.VisualSize);
            // 从框右侧飞入尚未进框的黏液不算已离场；飞出左缘或底缘即视为离场。
            return visual.End.X < exitRect.Position.X || visual.Position.Y > exitRect.End.Y;
        }

        private Vector2 ResolveSpitOrigin(Rect2 bounds)
        {
            if (DanmakuMonsterAnchor.TryGetSpitMouthFieldLocal(enemy) is { } mouth)
            {
                var clampedY = Mathf.Clamp(mouth.Y - 8f, bounds.Position.Y - 120f, bounds.End.Y + 80f);
                var originX = Mathf.Max(bounds.End.X + 44f, mouth.X - 24f);
                return new Vector2(originX, clampedY);
            }

            return new Vector2(bounds.End.X + 115f, bounds.GetCenter().Y - 24f);
        }

        private static Rect2 ResolveActiveBox(MegaCrit.Sts2.Core.Combat.ICombatState? combat, Rect2 fallback)
        {
            var poly = DanmakuBowlbugBiteBox.TryGetActivePolygon(combat);
            if (poly is not { Length: >= 3 })
                return fallback;

            var box = DanmakuVineShamblerChompGeometry.BoundsOf(poly);
            return box.Size.X >= 32f && box.Size.Y >= 32f ? box : fallback;
        }

        private static int[] BuildLaneOrder(Random random, int[] previous)
        {
            int[] lanes = [0, 1, 2];
            for (var i = lanes.Length - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (lanes[i], lanes[j]) = (lanes[j], lanes[i]);
            }

            if (lanes[0] == previous[0] && lanes[1] == previous[1])
                (lanes[0], lanes[2]) = (lanes[2], lanes[0]);
            return lanes;
        }

        private void PlaySpitCast()
        {
            if (enemy.Creature.IsDead)
                return;

            SfxCmd.Play(SpitSfx);
            _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0.35f);
        }

        private async Task<bool> WaitSecondsAsync(float seconds)
        {
            var elapsed = 0f;
            while (elapsed < seconds && CanContinue())
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            return CanContinue();
        }

        private bool CanContinue() =>
            enemy.Creature.IsAlive && GodotObject.IsInstanceValid(arena.Node);
    }
}

internal sealed class DanmakuBowlbugSpitRuntime
{
    internal float Phase { get; init; }

    internal float Elapsed { get; set; }
}
