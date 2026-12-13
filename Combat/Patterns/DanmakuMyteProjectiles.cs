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
        DanmakuBulletField field, MonsterModel enemy, Vector2 center, Vector2 target, bool reinforced, int shot)
    {
        var mine = DanmakuMytePlan.ProximityShot(shot);
        return Spawn(field, enemy, BubbleTypeId, center, new Vector2(34f, 34f), new Vector2(42f, 42f),
            DanmakuMytePlan.ThrowVelocity(center, target), DanmakuMyteSprites.Projectile,
            0, DanmakuMytePlan.GrazeToxic, indestructible: true,
            new Runtime
            {
                Kind = Kind.Bubble,
                Phase = shot * 1.38f,
                Mine = mine,
                FuseWave = mine ? DanmakuMytePlan.FuseWave(enemy.Creature.SlotName, shot) : 0u,
                Origin = center,
                Target = target,
                Center = center,
                Life = mine ? float.PositiveInfinity : DanmakuMytePlan.BubbleFlight + DanmakuMytePlan.BounceSeconds + DanmakuMytePlan.ChargeSeconds,
                FollowWind = true,
                Reinforced = reinforced,
            }, "myte.bubble");
    }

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
                MoveBubble(runtime, wind, dt, bounds);
            }
            else if (runtime.Kind == Kind.Drop)
            {
                var velocity = data.Velocity;
                var sway = DanmakuMytePlan.DropSway(runtime.Age, runtime.Phase);
                var shift = runtime.Side * (sway - runtime.LastSway);
                runtime.LastSway = sway;
                runtime.Center = DanmakuMytePlan.DriftDrop(runtime.Center + shift, ref velocity, wind, dt, bounds.Size);
                data.Velocity = velocity;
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
            Burst(field, data, runtime);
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

    private static void MoveBubble(Runtime r, float wind, float dt, Rect2 bounds)
    {
        if (r.Mine && float.IsFinite(r.Life))
            return;

        if (!r.FlightComplete)
        {
            r.Drift += wind * dt * (r.Mine ? 0.17f : 0.24f);
            r.Center = DanmakuMytePlan.BubblePosition(r.Origin, r.Target, r.Age, r.Drift, bounds.Size);
            if (r.Age >= DanmakuMytePlan.BubbleFlight)
            {
                r.Target = r.Center;
                r.FlightComplete = true;
            }
        }

        if (!r.Mine)
        {
            if (r.Age >= DanmakuMytePlan.BubbleFlight)
                r.Center = r.Target + Vector2.Up * DanmakuMytePlan.BounceHeight(r.Age);
            return;
        }

        if (r.Age < DanmakuMytePlan.BubbleFlight * 0.65f || DanmakuArenaHost.Arena is not { } arena)
            return;

        var closest = r.Center;
        var distance = float.PositiveInfinity;
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;
            var point = soul.GetTrailSampleCenter();
            var d = point.DistanceSquaredTo(r.Center);
            if (d < distance)
            {
                closest = point;
                distance = d;
            }
        }
        if (r.FlightComplete && float.IsFinite(distance))
        {
            var inset = bounds.Grow(-18f);
            r.Center = r.Center.MoveToward(closest, dt * (r.Reinforced ? 128f : 104f)).Clamp(inset.Position, inset.End);
        }

        var inRange = float.IsFinite(distance) && bounds.Grow(-17f).HasPoint(r.Center)
            && DanmakuMytePlan.InFuseRange(r.Center, closest);
        if (DanmakuTunnelerAimSync.TryArmMyteMine(bounds, r.Center, inRange, r.FuseWave, out var locked))
        {
            r.Center = locked;
            r.Life = r.Age + DanmakuMytePlan.MineFuse;
            DanmakuCombatSounds.PlayAlert();
        }
    }

    private static void Burst(DanmakuBulletField field, DanmakuBullet bubble, Runtime runtime)
    {
        if (bubble.DamageSource is not { } source)
            return;

        var center = runtime.Center;
        if (!runtime.Mine)
        {
            var size = Vector2.One * DanmakuMytePlan.PuddleRadius * 2f;
            Spawn(field, source, PuddleTypeId, center, size, size, Vector2.Zero, null, 0,
                DanmakuMytePlan.GrazeToxic, indestructible: true,
                new Runtime { Kind = Kind.Puddle, Center = center, Life = float.PositiveInfinity },
                "myte.puddle", bubble.NetworkKey?.ForChild("myte.puddle", 0));
        }
        DanmakuCombatSounds.PlaySlimeSplat(runtime.Mine ? 0.85f : 0.52f, runtime.Mine ? 1.15f : 1.48f);

        for (var i = 0; i < DanmakuMytePlan.DropCount; i++)
        {
            var velocity = DanmakuMytePlan.DropVelocity(i, runtime.Reinforced);
            var dropSize = Vector2.One * DanmakuMytePlan.DropRadius * 2f;
            var position = center + velocity.Normalized() * 12f;
            Spawn(field, source, DropTypeId, position, dropSize, dropSize, velocity, DanmakuMyteSprites.Projectile,
                0, DanmakuMytePlan.GrazeToxic, indestructible: true,
                new Runtime
                {
                    Kind = Kind.Drop,
                    Phase = runtime.Phase + 2.4f * i,
                    Side = velocity.Normalized().Orthogonal(),
                    Mine = runtime.Mine,
                    Center = position,
                    Life = float.PositiveInfinity,
                    FollowWind = true,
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
        runtime.Sprite = new Sprite2D { Position = center, Texture = data.TextureOverride };
        if (runtime.Kind is Kind.Drop or Kind.Bubble)
        {
            runtime.Sprite.Material = runtime.Surface = DanmakuMyteSprites.Liquid(runtime.Mine);
            runtime.Sprite.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        }
        if (runtime.Kind == Kind.Puddle)
        {
            var liquid = new Node2D { Position = center };
            var surface = new Vector2[40];
            liquid.Draw += () => PaintLiquid(liquid, surface, runtime.Age);
            runtime.Liquid = liquid;
            node.AddChild(liquid);
        }
        node.AddChild(runtime.Sprite);
        if (runtime.Kind == Kind.Bubble)
        {
            var glint = new Node2D { Position = center };
            runtime.Liquid = glint;
            node.AddChild(glint);
            glint.Draw += () => PaintCharge(glint, runtime);
        }
        else if (runtime.Kind == Kind.Debris)
        {
            var glint = new Node2D();
            runtime.Sprite.AddChild(glint);
            glint.Draw += () =>
            {
                glint.DrawColoredPolygon([new(-10f, -4f), new(-30f, -1f), new(-10f, 4f)], new Color(1f, 0.38f, 0.16f, 0.5f));
                glint.DrawLine(new(3f, -3.2f), new(11f, -3.0f), new Color(1f, 1f, 0.84f, 0.9f), 2f, true);
            };
        }
        Paint(runtime, data);
        return node;
    }

    private static void PaintLiquid(Node2D canvas, Vector2[] surface, float age)
    {
        var pulse = 0.5f + 0.5f * Mathf.Sin(8f * age);
        for (var i = 0; i < surface.Length; i++)
        {
            var angle = i * Mathf.Tau / surface.Length;
            surface[i] = Vector2.FromAngle(angle) * DanmakuMytePlan.PuddleRadius
                * (1f + Mathf.Sin(angle * 4f + age * 6f) * 0.067f + Mathf.Sin(angle * 7f - age * 3f) * 0.072f);
        }
        canvas.DrawColoredPolygon(surface, new Color(0.54f, 0.76f, 0.39f, 0.55f + pulse * 0.08f));
        for (var i = 0; i < surface.Length; i++)
            surface[i] = surface[i] * 0.82f + new Vector2(2f, 3f);
        canvas.DrawColoredPolygon(surface, new Color(0.22f, 0.42f, 0.17f, 0.71f));
        PaintFoam(canvas, age, 15f);
    }

    private static void PaintFoam(Node2D canvas, float age, float radius)
    {
        for (var i = 0; i < 5; i++)
        {
            var phase = (age * 1.6f + 0.37f * i) % 1f;
            var p = Vector2.FromAngle(i * 2.4f) * (0.4f + i * 0.17f) * radius + Vector2.Up * phase * 13f;
            var size = (2.6f + i * 0.55f) * Mathf.Sin(Mathf.Pi * phase);
            canvas.DrawCircle(p, size, new Color(0.77f, 0.91f, 0.55f, 0.76f), antialiased: true);
            canvas.DrawCircle(p - Vector2.One * size * 0.3f, size * 0.3f, Colors.White, antialiased: true);
        }
    }

    private static void PaintCharge(Node2D canvas, Runtime r)
    {
        var charge = r.Charge;
        if (!r.Mine && r.Age >= DanmakuMytePlan.BubbleFlight)
            PaintFoam(canvas, r.Age * 1.6f, 11f);
        if (charge <= 0f)
            return;

        // The five warning rays use the very same directions as the actual spray.
        var flash = 0.5f - 0.5f * Mathf.Cos(6f * Mathf.Pi * charge);
        var color = r.Mine ? new Color("ffa090") : new Color("c1e384");
        for (var i = 0; i < DanmakuMytePlan.DropCount; i++)
        {
            var axis = DanmakuMytePlan.DropVelocity(i, r.Reinforced).Normalized();
            canvas.DrawLine(axis * (25f + charge * 3f), axis * (28f + 12f * charge),
                color.Lerp(Colors.White, flash * 0.7f), 2f + charge, true);
        }
    }

    private static void Paint(Runtime runtime, DanmakuBullet data)
    {
        var sprite = runtime.Sprite!;
        var age = runtime.Age;
        if (runtime.Kind == Kind.Puddle)
        {
            runtime.Liquid!.QueueRedraw();
            var frame = Mathf.Clamp(Mathf.FloorToInt(age / 0.38f * 8f), 0, 7);
            sprite.Texture = DanmakuMyteSprites.GooFrame(frame);
            sprite.Scale = Vector2.One * (DanmakuMytePlan.PuddleRadius * 2f / 246f);
            sprite.Modulate = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0.27f, 0.42f, age));
            return;
        }

        if (runtime.Surface is { } material)
        {
            material.SetShaderParameter("phase", age + runtime.Phase);
            // Leave room for the animated contour outside the average hit radius.
            var size = data.HitboxSize * 1.25f;
            if (runtime.Kind == Kind.Bubble)
            {
                runtime.Liquid!.QueueRedraw();
                var squash = runtime.Mine ? 0f : Mathf.Max(0f, 1f - Mathf.Abs(age - DanmakuMytePlan.BubbleFlight) * 12f) * 0.21f;
                size *= new Vector2(1f + squash, 1f - squash) * (1f + 0.18f * runtime.Charge);
                if (runtime.Mine && runtime.Charge > 0f)
                    material.SetShaderParameter("flash", 0.4f * (1f - Mathf.Cos(6f * Mathf.Pi * runtime.Charge)));
            }
            sprite.Scale = size / sprite.Texture.GetSize();
            return;
        }

        sprite.Rotation = data.Velocity.Angle();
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
                _ => Colors.White,
            },
            EllipticalHitbox = typeId is not BiteTypeId,
            GrazePoints = graze,
            Indestructible = indestructible,
            Damage = damage,
            CullMargin = 720f,
        };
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
        internal Vector2 Origin;
        internal Vector2 Target;
        internal float Drift;
        internal float Phase;
        internal Vector2 Side;
        internal float LastSway;
        internal ShaderMaterial? Surface;
        internal Sprite2D? Sprite;
        internal bool Mine;
        internal uint FuseWave;
        internal bool FlightComplete;
        internal float Charge => Mathf.Clamp(1f - (Life - Age) /
            (Mine ? DanmakuMytePlan.MineFuse : DanmakuMytePlan.ChargeSeconds), 0f, 1f);
        internal Node2D? Liquid;
    }
}
