using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>异螨弹体、定向风和毒素塞牌。风场由吸吮写入，浓毒的泡和滴在同一帧读它。</summary>
internal static class DanmakuMyteProjectiles
{
    internal const string BubbleTypeId = "myte_bubble";
    internal const string DropTypeId = "myte_drop";
    internal const string PuddleTypeId = "myte_puddle";
    internal const string DebrisTypeId = "myte_debris";
    internal const string BiteTypeId = "myte_bite";
    internal const string MouthTypeId = "myte_mouth";

    private static readonly DanmakuMytePlan.ToxicBudget Budget = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DanmakuBullet, Runtime> Runtimes = new();

    internal static float SignedWind { get; private set; }

    internal static void Register()
    {
        MegaCrit.Sts2.Core.Combat.CombatManager.Instance!.CombatEnded += _ => Reset();
        if (!Mathf.IsEqualApprox(DanmakuSoul.MoveSpeedPxPerSec, DanmakuMytePlan.SoulSpeed))
            MainFile.Logger.Error("异螨吸力按 300 px/s 红魂计算，当前移速已经对不上。");
    }

    internal static void Reset()
    {
        SignedWind = 0f;
        Budget.Clear();
    }

    internal static void SetWind(float signed) => SignedWind = signed;

    internal static bool Nudge(DanmakuSoul soul, float dt)
    {
        if (soul.ScriptedMotion || Mathf.IsZeroApprox(SignedWind) || !GodotObject.IsInstanceValid(soul.Node))
            return false;

        soul.TranslateBy(new Vector2(SignedWind * dt, 0f));
        return true;
    }

    internal static bool IsToxic(string typeId) =>
        typeId is BubbleTypeId or DropTypeId or PuddleTypeId;

    internal static bool Owns(DanmakuBullet bullet, MonsterModel enemy) =>
        ReferenceEquals(bullet.DamageSource, enemy) && IsMyte(bullet.TypeId);

    internal static void ClearToxic(MonsterModel enemy) =>
        Budget.ClearMite(enemy.Creature.CombatId.GetValueOrDefault());

    internal static void Grant(MonsterModel source, Creature target)
    {
        if (target.IsDead || target.Player == null)
            return;

        var now = (long)Time.GetTicksMsec();
        if (!Budget.TryGrant(source.Creature.CombatId.GetValueOrDefault(), target.Player.NetId, now,
            replay: DanmakuBulletResolveAction.UsesActionQueue))
            return;

        TaskHelper.RunSafely(CardPileCmd.AddToCombatAndPreview<Toxic>(target, PileType.Hand, 1, null));
    }

    internal static DanmakuBullet? Bubble(
        DanmakuBulletField field, MonsterModel enemy, Vector2 center, Vector2 target, bool reinforced) =>
        Spawn(field, enemy, BubbleTypeId, center, new Vector2(32f, 32f), new Vector2(42f, 42f),
            DanmakuMytePlan.ThrowVelocity(center, target), DanmakuMyteSprites.Projectile, 0, DanmakuMytePlan.GrazeToxic, indestructible: false,
            new Runtime
            {
                Kind = Kind.Bubble,
                Origin = center,
                Target = target,
                Center = center,
                Life = DanmakuMytePlan.BubbleFlight,
                FollowWind = true,
                Reinforced = reinforced,
            }, "myte.bubble");

    internal static DanmakuBullet? Mouth(DanmakuBulletField field, MonsterModel enemy, Vector2 center, int damage)
    {
        var size = Vector2.One * DanmakuMytePlan.MouthRadius * 2f;
        return Spawn(field, enemy, MouthTypeId, center, size, size, Vector2.Zero, null, damage,
            DanmakuMytePlan.GrazeSuck, indestructible: true,
            new Runtime { Kind = Kind.Mouth, Center = center, Life = 30f, Driven = true }, "myte.mouth");
    }

    internal static DanmakuBullet? Bite(DanmakuBulletField field, MonsterModel enemy, Vector2 center, int damage)
    {
        var size = new Vector2(78f, 42f);
        return Spawn(field, enemy, BiteTypeId, center, size, size, Vector2.Zero, null, damage,
            DanmakuMytePlan.GrazeBite, indestructible: true,
            new Runtime { Kind = Kind.Bite, Center = center, Life = 2f, Driven = true }, "myte.bite");
    }

    internal static DanmakuBullet? Debris(
        DanmakuBulletField field, MonsterModel enemy, Vector2 center, Vector2 velocity, float mouthX, bool mouthOnRight, int damage)
    {
        var size = new Vector2(22f, 16f);
        return Spawn(field, enemy, DebrisTypeId, center, size, new Vector2(31f, 18f), velocity, DanmakuMyteSprites.Drop, damage,
            DanmakuMytePlan.GrazeSuck, indestructible: false,
            new Runtime
            {
                Kind = Kind.Debris,
                Center = center,
                Life = 3.2f,
                FollowWind = true,
                CullOutside = true,
                MouthX = mouthX,
                MouthOnRight = mouthOnRight,
            }, "myte.debris");
    }

    internal static void Drive(DanmakuBullet bullet, Vector2 center, bool vertical = false)
    {
        if (vertical)
        {
            bullet.HitboxSize = new Vector2(42f, 78f);
            bullet.VisualSize = bullet.HitboxSize;
        }

        if (Runtimes.TryGetValue(bullet, out var runtime))
            runtime.Center = center;
        bullet.Position = center - bullet.HitboxSize * 0.5f;
    }

    internal static bool TryTick(
        DanmakuBulletField field, DanmakuBullet data, float dt, Rect2 bounds, DanmakuSoul? soul, out bool remove)
    {
        remove = false;
        if (!Runtimes.TryGetValue(data, out var runtime))
            return false;

        runtime.Age += dt;
        if (!runtime.Driven && !data.Consumed)
        {
            var wind = runtime.FollowWind ? SignedWind : 0f;
            if (runtime.Kind == Kind.Bubble)
            {
                runtime.Drift += wind * dt * 0.65f;
                runtime.Center = DanmakuMytePlan.BubblePosition(
                    runtime.Origin, runtime.Target, runtime.Age, runtime.Drift, bounds.Size);
            }
            else if (runtime.Kind == Kind.Debris)
            {
                // 风向反转时，留在框里的碎屑也跟着折回，朝新吸口收束。
                if (!Mathf.IsZeroApprox(wind))
                {
                    runtime.MouthOnRight = wind > 0f;
                    runtime.MouthX = wind > 0f ? bounds.Size.X : 0f;
                    var dx = runtime.MouthX - runtime.Center.X;
                    var speed = DanmakuMytePlan.DebrisSpeed(wind, Mathf.Abs(dx), bounds.Size.X);
                    var vy = (bounds.Size.Y * 0.5f - runtime.Center.Y) * Mathf.Abs(speed) / Mathf.Max(1f, Mathf.Abs(dx));
                    data.Velocity = new Vector2(speed, vy + Mathf.Sin(runtime.Age * 7f) * 30f);
                    runtime.Center += data.Velocity * dt;
                }
            }
            else
            {
                runtime.Center = DanmakuMytePlan.Step(runtime.Center, data.Velocity, wind, dt);
            }
            data.Position = runtime.Center - data.HitboxSize * 0.5f;
        }

        if (runtime.Sprite != null)
            Paint(runtime, data);

        if (runtime.Kind == Kind.Mouth)
            Repel(runtime, data, soul, bounds);

        if (data.SharedHitPlayers is { Count: > 0 } && soul?.BoundPlayerNetId is ulong local
            && data.DamageSource?.Creature.CombatId is uint mite)
            Budget.Reopen(mite, local, (long)Time.GetTicksMsec());

        if (runtime.Kind == Kind.Puddle)
            ReleasePuddleHits(data);

        if (runtime.Kind == Kind.Bubble && runtime.Age >= runtime.Life && !data.Consumed)
        {
            Burst(field, data, runtime, bounds);
            remove = true;
            return true;
        }

        var passedMouth = runtime.Kind == Kind.Debris && (runtime.MouthOnRight
            ? runtime.Center.X > runtime.MouthX
            : runtime.Center.X < runtime.MouthX);
        if (runtime.Age >= runtime.Life || passedMouth || (runtime.CullOutside && Outside(runtime.Center, bounds)))
        {
            remove = true;
        }

        return true;
    }

    internal static void ReleaseOwned(DanmakuBulletField field, MonsterModel enemy)
    {
        field.RemoveBulletsWhere(bullet => Owns(bullet, enemy));
    }

    internal static bool AnyOwned(DanmakuBulletField field, MonsterModel enemy) =>
        field.AnyUnconsumed(bullet => Owns(bullet, enemy));

    internal static async Task Animate(
        MonsterModel enemy, DanmakuBulletField field, int generation, float seconds, Action<float, float> frame)
    {
        var elapsed = 0f;
        while (enemy.Creature.IsAlive && field.IsSimulationLive(generation))
        {
            frame(Mathf.Min(elapsed / Mathf.Max(0.0001f, seconds), 1f), elapsed);
            if (elapsed >= seconds)
                return;

            elapsed = Mathf.Min(seconds, elapsed + await DanmakuFrameWait.NextClampedDeltaAsync());
        }

        if (!enemy.Creature.IsAlive)
            throw new OperationCanceledException();
    }

    internal static Vector2 SoulPoint(DanmakuArena arena, Rect2 bounds)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return bounds.GetCenter();

        return soul.Node.Position + soul.Node.Size * 0.5f;
    }

    internal static float Along(DanmakuArena arena, Rect2 bounds, DanmakuMyteSide side)
    {
        var point = SoulPoint(arena, bounds);
        return DanmakuMytePlan.Horizontal(side) ? point.Y : point.X;
    }

    internal static Vector2 BodyPoint(DanmakuArena arena, MonsterModel enemy, Rect2 bounds)
    {
        var body = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody();
        if (body != null && GodotObject.IsInstanceValid(body))
        {
            return arena.Interior.GetGlobalTransformWithCanvas().AffineInverse()
                * body.GetGlobalTransformWithCanvas().Origin;
        }

        return new Vector2(bounds.Size.X * 0.5f, -24f);
    }

    private static void Burst(DanmakuBulletField field, DanmakuBullet bubble, Runtime runtime, Rect2 bounds)
    {
        if (bubble.DamageSource is not { } source)
            return;

        var radius = DanmakuMytePlan.PuddleRadius;
        var center = new Vector2(
            Mathf.Clamp(runtime.Center.X, radius, Mathf.Max(radius, bounds.Size.X - radius)),
            Mathf.Clamp(runtime.Center.Y, radius, Mathf.Max(radius, bounds.Size.Y - radius)));
        var size = Vector2.One * radius * 2f;
        Spawn(field, source, PuddleTypeId, center, size, size, Vector2.Zero, null, 0,
            DanmakuMytePlan.GrazeToxic, indestructible: true,
            new Runtime { Kind = Kind.Puddle, Center = center, Life = DanmakuMytePlan.PuddleLife },
            "myte.puddle", bubble.NetworkKey?.ForChild("myte.puddle", 0));
        if (!runtime.Reinforced)
            return;

        for (var i = 0; i < DanmakuMytePlan.DropCount; i++)
        {
            var angle = Mathf.Pi * 0.25f + i * Mathf.Pi * 0.5f;
            var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * DanmakuMytePlan.DropSpeed;
            var dropSize = new Vector2(18f, 18f);
            Spawn(field, source, DropTypeId, center, dropSize, new Vector2(40f, 18f), velocity, DanmakuMyteSprites.Drop,
                0, DanmakuMytePlan.GrazeToxic, indestructible: false,
                new Runtime
                {
                    Kind = Kind.Drop,
                    Center = center,
                    Life = DanmakuMytePlan.DropLife,
                    FollowWind = true,
                    CullOutside = true,
                }, "myte.drop", bubble.NetworkKey?.ForChild("myte.drop", (uint)i));
        }
    }

    // 整套视觉挂在弹体控件下，消弹、时停、强制结束和普通回收共用生命周期。
    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            Position = data.Position,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = data.TypeId == PuddleTypeId ? 0 : 1,
        };
        if (!Runtimes.TryGetValue(data, out var runtime))
            return node;

        var center = data.HitboxSize * 0.5f;
        if (runtime.Kind is Kind.Puddle or Kind.Bubble)
        {
            var radius = DanmakuMytePlan.PuddleRadius;
            var rim = new Vector2[48];
            for (var i = 0; i < rim.Length; i++)
                rim[i] = Vector2.FromAngle(Mathf.Tau * i / rim.Length) * radius;

            if (runtime.Kind == Kind.Puddle)
            {
                var liquid = new Node2D { Position = center };
                liquid.Draw += () => PaintLiquid(liquid, rim, runtime.Age);
                runtime.Liquid = liquid;
                node.AddChild(liquid);
                node.AddChild(new Polygon2D
                {
                    Position = center, Polygon = rim, Color = new Color(0.34f, 0.72f, 0.03f, 0.21f),
                });
                runtime.Foam = new Sprite2D[5];
                for (var i = 0; i < runtime.Foam.Length; i++)
                {
                    var bead = new Sprite2D { Texture = DanmakuMyteSprites.Projectile };
                    runtime.Foam[i] = bead;
                    node.AddChild(bead);
                }
            }
            runtime.Rim = new Line2D
            {
                Position = center, Points = rim, Closed = true, Width = 2f, Antialiased = true,
            };
            node.AddChild(runtime.Rim);
        }

        runtime.Sprite = new Sprite2D { Position = center, Texture = data.TextureOverride };
        node.AddChild(runtime.Sprite);
        if (runtime.Kind == Kind.Bubble)
        {
            var glint = new Node2D { Position = center };
            node.AddChild(glint);
            glint.Draw += () =>
            {
                glint.DrawArc(Vector2.Zero, 15.5f, 3.50f, 4.64f, 14, new Color(1f, 1f, 0.85f, 0.87f), 3.5f, true);
                glint.DrawCircle(new Vector2(4f, -15f), 2f, Colors.White);
            };
        }
        else if (runtime.Kind is Kind.Drop or Kind.Debris)
        {
            // 水滴朝风向拉出短尾，伤害弹为琥珀色，有白色反光。
            var glint = new Node2D();
            runtime.Sprite.AddChild(glint);
            var debris = runtime.Kind == Kind.Debris;
            var color = debris ? new Color(1f, 0.38f, 0.16f, 0.50f) : new Color(0.65f, 1f, 0.16f, 0.48f);
            glint.Draw += () =>
            {
                glint.DrawColoredPolygon([new(-10f, -4f), new(-30f, -1f), new(-10f, 4f)], color);
                glint.DrawLine(new(3f, -3.2f), new(11f, -3.0f), new Color(1f, 1f, 0.84f, 0.9f), 2f, true);
            };
        }
        Paint(runtime, data);
        return node;
    }

    private static void PaintLiquid(Node2D canvas, Vector2[] rim, float age)
    {
        var pulse = 0.5f + 0.5f * Mathf.Sin(8f * age);
        // 判定外沿固定，内层液面沿周向起伏，保持爆浆八帧播完后的动态。
        var surface = new Vector2[rim.Length];
        for (var i = 0; i < rim.Length; i++)
        {
            var angle = i * Mathf.Tau / rim.Length;
            surface[i] = rim[i] * (0.82f + Mathf.Sin(angle * 4f + age * 6f) * 0.055f
                + Mathf.Sin(angle * 7f - age * 3f) * 0.04f);
        }
        canvas.DrawColoredPolygon(surface, new Color(0.46f, 0.85f, 0.05f, 0.35f + pulse * 0.09f));
        canvas.DrawArc(Vector2.Zero, 41f, 3.6f + pulse * 0.2f, 4.56f, 20, new Color(0.92f, 1f, 0.5f, 0.76f), 2.4f, true);
        canvas.DrawArc(Vector2.Zero, 41f, 0.2f, 0.53f + pulse * 0.2f, 10, new Color(0.83f, 1f, 0.24f, 0.75f), 2f, true);
    }

    private static void Paint(Runtime runtime, DanmakuBullet data)
    {
        var sprite = runtime.Sprite!;
        var age = runtime.Age;
        var t = age / runtime.Life;
        if (runtime.Kind == Kind.Puddle)
        {
            runtime.Liquid!.QueueRedraw();
            var frame = Mathf.Clamp(Mathf.FloorToInt(age / 0.52f * 8f), 0, 7);
            sprite.Texture = DanmakuMyteSprites.GooFrame(frame);
            sprite.Scale = Vector2.One * (DanmakuMytePlan.PuddleRadius * 2f / 272f);
            var pulse = Mathf.Sin(age * 11f);
            runtime.Rim!.DefaultColor = new Color(0.78f, 1f, 0.26f, 0.86f + 0.12f * pulse);
            sprite.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp((1f - t) * 3f, 0f, 1f));
            // 毒潭判定持续到消失，外沿不提前淡掉。
            for (var i = 0; i < runtime.Foam!.Length; i++)
            {
                var bead = runtime.Foam[i];
                var phase = (age * 1.6f + 0.37f * i) % 1f;
                bead.Position = sprite.Position + Vector2.FromAngle(i * 2.4f) * (11f + i * 4f)
                    + Vector2.Up * phase * 9f;
                bead.Scale = Vector2.One * ((0.06f + i * 0.014f) * Mathf.Sin(Mathf.Pi * phase));
            }
            return;
        }

        if (runtime.Kind == Kind.Bubble)
        {
            var pulse = Mathf.Sin(age * 19f) * 0.07f;
            var swell = Mathf.SmoothStep(0.68f, 1f, t);
            sprite.Scale = new Vector2(1f - pulse, 1f + pulse) * (0.45f + 0.08f * swell);
            runtime.Rim!.Scale = Vector2.One * (0.5f + 0.5f * swell);
            runtime.Rim.DefaultColor = new Color(0.83f, 1f, 0.25f, 0.65f * swell);
            return;
        }

        var drift = runtime.Kind == Kind.Drop ? SignedWind : 0f;
        sprite.Rotation = (data.Velocity + new Vector2(drift, 0f)).Angle();
        sprite.Scale = data.VisualSize / DanmakuMyteSprites.Drop.GetSize();
        sprite.Modulate = data.TextureTint;
    }

    private static void ReleasePuddleHits(DanmakuBullet data)
    {
        if (data.DamageSource == null || data.HitPlayerNetIds.Count == 0)
            return;

        var now = (long)Time.GetTicksMsec();
        var mite = data.DamageSource.Creature.CombatId.GetValueOrDefault();
        List<ulong>? reopen = null;
        foreach (var player in data.HitPlayerNetIds)
        {
            if (!Budget.AllowRepeat(mite, player, now))
                continue;
            reopen ??= [];
            reopen.Add(player);
        }

        if (reopen == null)
            return;
        foreach (var player in reopen)
            data.HitPlayerNetIds.Remove(player);
    }

    private static void Repel(Runtime runtime, DanmakuBullet data, DanmakuSoul? soul, Rect2 bounds)
    {
        if (soul?.BoundPlayerNetId is not ulong player || !data.HitPlayerNetIds.Contains(player) || runtime.Repelled)
            return;

        runtime.Repelled = true;
        var away = runtime.Center.X < bounds.Size.X * 0.5f ? DanmakuMytePlan.RepelPx : -DanmakuMytePlan.RepelPx;
        soul.TranslateBy(new Vector2(away, 0f));
    }

    private static DanmakuBullet? Spawn(
        DanmakuBulletField field, MonsterModel enemy, string typeId, Vector2 center, Vector2 hitbox, Vector2 visual,
        Vector2 velocity, Texture2D? texture, int damage, float graze, bool indestructible, Runtime runtime, string site,
        DanmakuBulletKey? key = null)
    {
        var bullet = new DanmakuBullet
        {
            TypeId = typeId,
            NetworkKey = key,
            SharedHitPlayers = IsToxic(typeId) && enemy.Creature.CombatId is uint mite
                ? Budget.Pending(mite)
                : null,
            Position = center - hitbox * 0.5f,
            Velocity = velocity,
            VisualSize = visual,
            HitboxSize = hitbox,
            TexturePath = string.Empty,
            TextureOverride = texture,
            TextureTint = typeId switch
            {
                DebrisTypeId => new Color(1.5f, 0.67f, 0.75f),
                DropTypeId => new Color(0.70f, 1.35f, 0.88f),
                _ => Colors.White,
            },
            EllipticalHitbox = typeId is not BiteTypeId,
            GrazePoints = graze,
            Indestructible = indestructible,
            Damage = damage,
            CullMargin = 720f,
        };
        runtime.Damage = damage;
        Runtimes.Add(bullet, runtime);
        return field.Spawn(bullet, enemy, site);
    }

    private static bool Outside(Vector2 center, Rect2 bounds) =>
        center.X < -80f || center.Y < -80f || center.X > bounds.Size.X + 80f || center.Y > bounds.Size.Y + 80f;

    private static bool IsMyte(string typeId) =>
        typeId is BubbleTypeId or DropTypeId or PuddleTypeId or DebrisTypeId or BiteTypeId or MouthTypeId;

    private enum Kind { Bubble, Drop, Puddle, Debris, Bite, Mouth }

    private sealed class Runtime
    {
        internal Kind Kind;
        internal Vector2 Center;
        internal float Age;
        internal float Life;
        internal bool FollowWind;
        internal bool Driven;
        internal bool Reinforced;
        internal bool CullOutside;
        internal bool Repelled;
        internal bool MouthOnRight;
        internal float MouthX;
        internal int Damage;
        internal Vector2 Origin;
        internal Vector2 Target;
        internal float Drift;
        internal Sprite2D? Sprite;
        internal Sprite2D[]? Foam;
        internal Line2D? Rim;
        internal Node2D? Liquid;
    }
}
