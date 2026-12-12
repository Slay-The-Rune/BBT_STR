using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=117</c> <c>d=0</c> 吐网炮：同 seed 抛 3 发黏网弹，砸落 0.18 秒内伤害并上脆弱，之后网斑只减速并跨回合保留。
/// </summary>
internal static class DanmakuLouseWebPattern
{
    internal const int PatternId = 117;

    private const int ShotCount = 3;
    private const float Windup = 0.34f;
    private const float ShotInterval = 0.65f;
    private const float FlightSeconds = 0.55f;
    private const float MinSeparation = 96f;
    private static readonly Vector2[] Fallback =
    [
        new(0.22f, 0.28f), new(0.78f, 0.30f), new(0.50f, 0.76f),
    ];

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState is not { } combat || !enemy.Creature.IsAlive)
            return;

        await DanmakuLouseCue.UncurlAsync(enemy);
        if (!enemy.Creature.IsAlive || DanmakuArenaHost.Arena != arena)
            return;

        using var spine = enemy is LouseProgenitor ? DanmakuSlimeSpine.TryCreate(enemy.Creature) : null;
        // 原版的装饰网会横穿整个战场。只保留吐网动作，实际抛物线由鼻尖起算。
        spine?.HideSlot("web");
        var bounds = arena.BulletCoordinateBounds;
        var random = CreateRandom(enemy);
        var targets = PickLandings(bounds, random);
        var field = arena.BulletField;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        var shots = new Shot[ShotCount];
        try
        {
            using var fx = new CannonFx(arena.Interior);
            for (var i = 0; i < ShotCount; i++)
                shots[i] = new Shot { Target = targets[i], Start = i * ShotInterval + Windup };

            var total = shots[^1].Start + FlightSeconds + DanmakuLouseWebGround.SettleSeconds;
            var elapsed = 0f;
            while (elapsed < total && field.IsSimulationLive(generation))
            {
                DanmakuTunnelerPattern.ThrowIfAttackerDied(enemy);
                fx.Clear();
                for (var i = 0; i < shots.Length; i++)
                {
                    var shot = shots[i];
                    var local = elapsed - shot.Start;
                    if (local < -Windup)
                        continue;

                    if (!shot.WindingUp)
                    {
                        shot.WindingUp = true;
                        SfxCmd.Play(DanmakuLouseCue.WebSfx);
                        // 0.83 秒的动作在第 0.34 秒出膛。下一发从同一轨道的蓄力段再起。
                        using var track = spine?.CurrentTrack();
                        if (track?.GetAnimationName() == "attack_web")
                            track.SetTrackTime(0f);
                        else
                            _ = CreatureCmd.TriggerAnim(enemy.Creature, "Web", 0.2f);
                    }

                    if (local < 0f)
                        continue;

                    if (!shot.Alerted)
                    {
                        shot.Alerted = true;
                        shot.Launch = spine != null && spine.TryBoneField("nose", out var nose)
                            ? nose + Vector2.Left * 16f
                            : new Vector2(bounds.End.X + 90f, bounds.GetCenter().Y);
                        DanmakuCombatSounds.PlayAlert();
                    }

                    if (local < FlightSeconds)
                    {
                        fx.Show(shot.Launch, shot.Target, local / FlightSeconds);
                        continue;
                    }

                    if (!shot.Landed)
                    {
                        shot.Landed = true;
                        DanmakuCombatSounds.PlaySlimeSplat(0.55f, 1.3f);
                        DanmakuLouseWebGround.Land(arena, combat, shot.Target);
                        shot.Contact = SpawnImpact(field, enemy, shot.Target, damage, (uint)i);
                    }

                    if (local >= FlightSeconds + DanmakuLouseWebGround.SettleSeconds)
                        ClearContact(field, shot);
                }

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            if (spine?.IsValid == true)
                spine.ShowSlot("web");
            foreach (var shot in shots)
                if (shot != null)
                    ClearContact(field, shot);
            DanmakuLouseWebGround.SettleAll(combat);
            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    internal static Vector2[] PickLandings(Rect2 bounds, Random random)
    {
        var margin = DanmakuLouseWebGround.Radius + 4f;
        var min = bounds.Position + new Vector2(margin, margin);
        var max = bounds.End - new Vector2(margin, margin);
        if (max.X < min.X + 8f || max.Y < min.Y + 8f)
        {
            var center = bounds.GetCenter();
            return [center, center, center];
        }

        var points = new Vector2[ShotCount];
        var span = max - min;
        for (var i = 0; i < ShotCount; i++)
        {
            var placed = false;
            for (var attempt = 0; attempt < 28; attempt++)
            {
                var candidate = new Vector2(
                    Mathf.Lerp(min.X, max.X, random.NextSingle()),
                    Mathf.Lerp(min.Y, max.Y, random.NextSingle()));
                if (!Separated(points, i, candidate))
                    continue;

                points[i] = candidate;
                placed = true;
                break;
            }

            if (!placed)
            {
                // 重排整组三角落点，避免补位时恰好压在已有的一发上。
                for (var k = 0; k < ShotCount; k++)
                    points[k] = min + span * Fallback[k];
                break;
            }
        }

        return points;
    }

    private static bool Separated(Vector2[] points, int count, Vector2 candidate)
    {
        for (var i = 0; i < count; i++)
        {
            if (points[i].DistanceTo(candidate) < MinSeparation)
                return false;
        }

        return true;
    }

    private static Random CreateRandom(MonsterModel enemy)
    {
        var run = RunManager.Instance?.DebugOnlyGetState();
        var round = enemy.CombatState?.RoundNumber ?? 0;
        var mixed = (run?.Rng.Seed ?? 1UL)
            ^ (ulong)(run?.TotalFloor ?? 0) * 7919UL
            ^ (ulong)round * 104729UL
            ^ (enemy.Creature.CombatId ?? 0u)
            ^ 0x4C5711UL;
        return new Random(unchecked((int)mixed ^ (int)(mixed >> 32)));
    }

    private static Vector2 Arc(Vector2 start, Vector2 end, float t)
    {
        var control = new Vector2(Mathf.Lerp(start.X, end.X, 0.78f), Mathf.Min(start.Y, end.Y) - 255f);
        return start.Lerp(control, t).Lerp(control.Lerp(end, t), t);
    }

    private static DanmakuBullet? SpawnImpact(
        DanmakuBulletField field, MonsterModel enemy, Vector2 center, int damage, uint ordinal)
    {
        var size = Vector2.One * (DanmakuLouseWebGround.Radius * 2f);
        return field.SpawnAt(new DanmakuBullet
        {
            TypeId = DanmakuLouseWebHit.TypeId,
            Position = center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size,
            TexturePath = string.Empty,
            EllipticalHitbox = true,
            Indestructible = true,
            Damage = damage,
            GrazePoints = 2f,
            CullMargin = 48f,
        }, enemy, "louse.web", ordinal);
    }

    private static void ClearContact(DanmakuBulletField field, Shot shot)
    {
        if (shot.Contact == null)
            return;

        var contact = shot.Contact;
        shot.Contact = null;
        field.RemoveBulletsWhere(bullet => ReferenceEquals(bullet, contact));
    }

    private sealed class Shot
    {
        internal required Vector2 Target { get; init; }
        internal required float Start { get; init; }
        internal Vector2 Launch { get; set; }
        internal bool WindingUp { get; set; }
        internal bool Alerted { get; set; }
        internal bool Landed { get; set; }
        internal DanmakuBullet? Contact { get; set; }
    }

    // 两发间距大于飞行时间，空中只有一枚。丝带沿同一条抛物线向后采样。
    private sealed class CannonFx : IDisposable
    {
        private readonly Node2D _node = new()
        {
            Name = "LouseWebCannon", ZIndex = 1,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
        };
        private Vector2 _launch;
        private Vector2 _target;
        private float _progress = -1f;

        internal CannonFx(Control parent)
        {
            parent.AddChild(_node);
            _node.Draw += Draw;
        }

        internal void Clear()
        {
            if (_progress < 0f)
                return;
            _progress = -1f;
            _node.QueueRedraw();
        }

        internal void Show(Vector2 launch, Vector2 target, float progress)
        {
            _launch = launch;
            _target = target;
            _progress = progress;
            _node.QueueRedraw();
        }

        private void Draw()
        {
            if (_progress < 0f)
                return;

            const float radius = DanmakuLouseWebGround.Radius;
            var t = _progress;
            var ring = radius + 34f * (1f - t);
            var bright = Mathf.PosMod(t * FlightSeconds, 0.16f) < 0.08f;
            var red = new Color(1f, 0.23f, 0.23f);
            _node.DrawCircle(_target, radius, new Color(red, 0.08f + 0.17f * t));
            _node.DrawArc(_target, radius, 0f, Mathf.Tau, 64, bright ? Colors.White : red, 2.5f, true);
            for (var i = 0; i < 6; i++)
            {
                var angle = i * Mathf.Tau / 6f + 1.25f * t;
                _node.DrawArc(_target, ring, angle - 0.29f, angle + 0.29f, 10,
                    bright ? red : Colors.White, 3f, true);
                var direction = Vector2.FromAngle(angle);
                _node.DrawLine(_target + direction * (ring - 4f), _target + direction * (ring + 4f),
                    Colors.White, 2f, true);
            }

            var head = Arc(_launch, _target, t);
            var tail = head;
            var strand = head;
            var tangent = (head - Arc(_launch, _target, Mathf.Max(0f, t - 0.03f))).Normalized();
            var normal = tangent.Orthogonal();
            var silk = new Color(0.63f, 0.84f, 1f);
            for (var i = 1; i <= 10; i++)
            {
                var u = i * 0.018f;
                var opacity = 1f - i / 11f;
                var prev = Arc(_launch, _target, Mathf.Max(0f, t - u));
                _node.DrawLine(tail, prev, new Color(silk, 0.48f * opacity), 9f * opacity, true);
                var drift = normal * (7f + 3f * Mathf.Sin(41f * t + i));
                _node.DrawLine(strand, prev + drift, new Color(1f, 1f, 1f, 0.78f * opacity), 1.4f, true);
                strand = prev + drift;
                tail = prev;
                if (t < u)
                    break;
            }

            _node.DrawCircle(head, 14f, new Color(0.12f, 0.32f, 0.56f), antialiased: true);
            _node.DrawSetTransform(head, t * 7.5f);
            if (DanmakuLouseArt.Web is { } texture)
                _node.DrawTextureRect(texture, new Rect2(-16f, -17f, 32f, 34f), false);
            _node.DrawArc(Vector2.Zero, 13.5f, 0f, Mathf.Tau, 24, silk, 2.4f, true);
            _node.DrawArc(Vector2.Zero, 10f, -1.5f, -0.2f, 9, Colors.White, 2.8f, true);
            _node.DrawSetTransform(Vector2.Zero);
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_node))
            {
                _node.Hide();
                _node.QueueFree();
            }
        }
    }
}

internal static class DanmakuLouseCue
{
    internal const string UncurlSfx = "event:/sfx/enemy/enemy_attacks/giant_louse/giant_louse_uncurl";
    internal const string WebSfx = "event:/sfx/enemy/enemy_attacks/giant_louse/giant_louse_attack_web";
    internal const string AttackSfx = "event:/sfx/enemy/enemy_attacks/giant_louse/giant_louse_attack";

    internal static async Task UncurlAsync(MonsterModel enemy)
    {
        if (enemy is not LouseProgenitor { Curled: true } louse)
            return;

        SfxCmd.Play(UncurlSfx);
        await CreatureCmd.TriggerAnim(louse.Creature, "Uncurl", 0.9f);
        if (louse.Creature.IsAlive)
            louse.Curled = false;
    }
}
