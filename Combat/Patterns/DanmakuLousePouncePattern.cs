using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=118</c> <c>d=0</c> 猛扑：血条和受击盒留在原位，只把躯干缩到约 31% 后连扑 3 次。
/// 扑中网斑会拆网并追加一次 0.38 秒预警的借力速扑；速扑再中网就停，不再连弹。
/// </summary>
internal static class DanmakuLousePouncePattern
{
    internal const int PatternId = 118;
    internal const string ContactTypeId = "louse_pounce_contact";
    internal const float HitRadius = 47f;
    internal const float StockScale = 0.194175f;
    internal const float PounceScale = 0.060f;
    internal const float ScaleRatio = PounceScale / StockScale;
    internal const float TorsoLift = 46f;

    private static float AboveScreen(DanmakuArena arena) =>
        (arena.Interior.GetGlobalTransformWithCanvas().AffineInverse()
            * arena.Interior.GetViewportRect().Position).Y - 94f;
    private const float ContactSeconds = 0.16f;
    private const float EmptyPauseSeconds = 0.35f;

    internal static async Task RunAsync(MonsterModel enemy, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena || enemy.CombatState is not { } combat || !enemy.Creature.IsAlive)
            return;

        await DanmakuLouseCue.UncurlAsync(enemy);
        if (!enemy.Creature.IsAlive || DanmakuArenaHost.Arena != arena)
            return;

        var bounds = arena.BulletCoordinateBounds;
        var field = arena.BulletField;
        field.BeginSimulation(enemy, arena.LocalSoul);
        var generation = field.SimulationGeneration;
        DanmakuLousePounceActor? actor = null;
        Shadow? shadow = null;
        var random = CreateRandom(enemy);
        var wave = 0;
        try
        {
            shadow = new Shadow(arena.Interior);
            actor = DanmakuLousePounceActor.Create(arena, enemy);
            if (actor != null)
            {
                actor.Play("idle_loop");
                await Animate(enemy, 0.34f, (t, _) => actor.PlaceHome(t));
                var shrunk = actor.Position;
                var hover = new Vector2(shrunk.X, AboveScreen(arena) + TorsoLift);
                await Animate(enemy, 0.28f, (t, _) => actor.Fly(shrunk, hover, t));
            }

            var airborne = true;
            for (var i = 0; i < 3 && enemy.Creature.IsAlive; i++)
            {
                var smashed = await StrikeAsync(
                    actor, shadow!, arena, field, enemy, combat, bounds, random, damage,
                    warning: 0.55f, fall: 0.22f, airborne, wave);
                wave++;
                if (!enemy.Creature.IsAlive)
                    break;

                if (!smashed)
                {
                    actor?.Play("idle_loop");
                    await Animate(enemy, EmptyPauseSeconds, (_, _) => { });
                    airborne = false;
                    continue;
                }

                await BounceAsync(actor, enemy, AboveScreen(arena));
                if (!enemy.Creature.IsAlive)
                    break;

                // 借力只有一记。再砸中网也只拆掉，不从这里再弹出去。
                var chased = await StrikeAsync(
                    actor, shadow!, arena, field, enemy, combat, bounds, random, damage,
                    warning: 0.38f, fall: 0.14f, airborne: true, wave);
                wave++;
                actor?.Play("idle_loop");
                await Animate(enemy, chased ? 0.20f : EmptyPauseSeconds, (_, _) => { });
                airborne = false;
            }

            if (actor != null && enemy.Creature.IsAlive)
            {
                var from = actor.Position;
                var fromScale = actor.Scale;
                await Animate(enemy, 0.42f, (t, _) => actor.Blend(from, fromScale, t));
            }
        }
        catch (OperationCanceledException) when (!enemy.Creature.IsAlive)
        {
        }
        finally
        {
            shadow?.Dispose();
            actor?.Dispose();
            if (field.SimulationGeneration == generation)
                field.EndSimulation();
        }
    }

    private static async Task<bool> StrikeAsync(
        DanmakuLousePounceActor? actor, Shadow shadow, DanmakuArena arena, DanmakuBulletField field,
        MonsterModel enemy, MegaCrit.Sts2.Core.Combat.ICombatState combat, Rect2 bounds, Random random,
        int damage, float warning, float fall, bool airborne, int wave)
    {
        var soul = DanmakuTunnelerPattern.PickTarget(arena, random);
        var raw = soul?.GetTrailSampleCenter() ?? bounds.GetCenter();
        var aim = DanmakuSlimeAim.ClampInside(bounds, raw, HitRadius);
        var target = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, aim, PatternId, wave);
        var warningMark = DanmakuExclamationWarning.TryShow(
            arena.Interior, new DanmakuExclamationWarning.Spec(target + new Vector2(0f, -34f), warning));
        var start = actor?.Torso ?? target;
        var hoverY = AboveScreen(arena);
        DanmakuBullet? contact = null;
        try
        {
            actor?.Play("idle_loop");
            await Animate(enemy, warning, (t, dt) =>
            {
                shadow.Show(target, t);
                if (warningMark != null && !warningMark.Tick(dt))
                    warningMark = null;

                if (actor == null)
                    return;

                var rise = airborne ? 1f : Mathf.SmoothStep(0f, 0.34f, t);
                var x = Mathf.Lerp(start.X, target.X, Mathf.SmoothStep(0f, 0.5f, t));
                var y = Mathf.Lerp(start.Y, hoverY, rise);
                actor.PlaceTorso(new Vector2(x, y), 1f + 0.22f * Mathf.Sin(Mathf.Pi * rise));
            });

            SfxCmd.Play(DanmakuLouseCue.AttackSfx);
            actor?.Play("attack", fall);
            await Animate(enemy, fall, (t, _) =>
            {
                var y = Mathf.Lerp(hoverY, target.Y, t * t);
                shadow.Show(target, 1f, y);
                actor?.PlaceTorso(new Vector2(target.X, y), 1f + 0.23f * t);
            });
            shadow.Hide();

            var smashed = DanmakuLouseWebGround.TrySmash(arena, combat, target, HitRadius);
            if (smashed)
                DanmakuCombatSounds.PlaySlimeSplat(0.8f, 1.6f);
            else
            {
                DanmakuCombatSounds.PlayPhrogLandImpact();
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
            }

            contact = SpawnContact(field, enemy, target, damage, (uint)wave);
            await Animate(enemy, ContactSeconds, (t, _) =>
            {
                shadow.Impact(target, t, smashed);
                var recovery = 1f - 0.33f * (1f - t) + 0.14f * Mathf.Sin(t * Mathf.Pi);
                actor?.PlaceTorso(target, smashed ? 0.78f - 0.09f * t : recovery);
            });
            return smashed;
        }
        finally
        {
            warningMark?.Dispose();
            shadow.Hide();
            if (contact != null)
                field.RemoveBulletsWhere(bullet => ReferenceEquals(bullet, contact));
        }
    }

    private static Task BounceAsync(DanmakuLousePounceActor? actor, MonsterModel enemy, float hoverY)
    {
        if (actor == null)
            return Task.CompletedTask;

        var landed = actor.Torso;
        return Animate(enemy, 0.20f, (t, _) =>
        {
            var y = Mathf.Lerp(landed.Y, hoverY, 1f - (1f - t) * (1f - t));
            var stretch = t < 0.35f
                ? Mathf.Lerp(0.72f, 1.18f, t / 0.35f)
                : Mathf.Lerp(1.18f, 1f, (t - 0.35f) / 0.65f);
            actor.PlaceTorso(new Vector2(landed.X, y), stretch);
        });
    }

    private static DanmakuBullet? SpawnContact(
        DanmakuBulletField field, MonsterModel enemy, Vector2 center, int damage, uint ordinal)
    {
        var size = Vector2.One * (HitRadius * 2f);
        return field.SpawnAt(new DanmakuBullet
        {
            TypeId = ContactTypeId,
            Position = center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size,
            TexturePath = string.Empty,
            EllipticalHitbox = true,
            Indestructible = true,
            Damage = damage,
            GrazePoints = 3f,
            CullMargin = 80f,
        }, enemy, "louse.pounce", ordinal);
    }

    private static Random CreateRandom(MonsterModel enemy)
    {
        var run = RunManager.Instance?.DebugOnlyGetState();
        var round = enemy.CombatState?.RoundNumber ?? 0;
        var mixed = (run?.Rng.Seed ?? 1UL)
            ^ (ulong)(run?.TotalFloor ?? 0) * 7919UL
            ^ (ulong)round * 104729UL
            ^ (enemy.Creature.CombatId ?? 0u)
            ^ 0x4C5031UL;
        return new Random(unchecked((int)mixed ^ (int)(mixed >> 32)));
    }

    private static async Task Animate(MonsterModel enemy, float seconds, Action<float, float> update)
    {
        DanmakuTunnelerPattern.ThrowIfAttackerDied(enemy);
        var elapsed = 0f;
        update(0f, 0f);
        while (elapsed < seconds)
        {
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed = Mathf.Min(seconds, elapsed + dt);
            DanmakuTunnelerPattern.ThrowIfAttackerDied(enemy);
            update(elapsed / seconds, dt);
        }
    }

    private sealed class Shadow : IDisposable
    {
        private readonly Node2D _node;
        private Vector2 _center;
        private float _grow = -1f;
        private float? _fallY;
        private float _impact = -1f;
        private bool _smashed;

        internal Shadow(Control parent)
        {
            _node = new Node2D { Name = "LousePounceShadow", ZIndex = 1 };
            parent.AddChild(_node);
            _node.Draw += Draw;
        }

        internal void Show(Vector2 center, float grow, float? fallY = null)
        {
            _center = center;
            _grow = Mathf.Clamp(grow, 0f, 1f);
            _impact = -1f;
            _fallY = fallY;
            _node.QueueRedraw();
        }

        internal void Impact(Vector2 center, float t, bool smashed)
        {
            _center = center;
            _grow = 1f;
            _smashed = smashed;
            _impact = t;
            _fallY = null;
            _node.QueueRedraw();
        }

        internal void Hide()
        {
            if (_grow < 0f)
                return;

            _grow = -1f;
            if (GodotObject.IsInstanceValid(_node))
                _node.QueueRedraw();
        }

        private void Draw()
        {
            if (_grow < 0f)
                return;

            var t = _grow * _grow * (3f - 2f * _grow);
            var hot = new Color(1f, 0.37f, 0.18f);
            if (_impact >= 0f)
            {
                var fade = 1f - _impact;
                var color = _smashed ? new Color(0.68f, 0.9f, 1f) : new Color(1f, 0.77f, 0.37f);
                _node.DrawCircle(_center, HitRadius, new Color(hot, 0.38f));
                _node.DrawArc(_center, HitRadius, 0f, Mathf.Tau, 48, hot, 3f, true);
                for (var i = 0; i < 12; i++)
                {
                    var ray = Vector2.FromAngle(i * Mathf.Tau / 12f);
                    var start = _center + ray * (HitRadius + _impact * 37f);
                    _node.DrawLine(start, start + ray * (fade * (18f + i % 3 * 9f)),
                        new Color(color, fade), 3f, true);
                }
                return;
            }

            // 黑色战斗框中阴影本身不可见。标出实际碰撞圆，倒计时收束到圆边。
            _node.DrawCircle(_center, HitRadius, new Color(hot, 0.10f + t * 0.28f));
            _node.DrawArc(_center, HitRadius, 0f, Mathf.Tau, 52, new Color(hot, 0.42f + 0.5f * t), 2f, true);
            var size = new Vector2(Mathf.Lerp(18f, 132f, t), Mathf.Lerp(8f, 48f, t));
            var rect = new Rect2(_center - size * 0.5f, size);
            if (DanmakuLouseArt.Shadow is { } texture)
                _node.DrawTextureRect(texture, rect, false, new Color(1f, 1f, 1f, 0.88f));
            else
                _node.DrawCircle(_center, size.X * 0.28f, new Color(0f, 0f, 0f, 0.45f));
            for (var i = 0; i < 4; i++)
            {
                var angle = (i + 0.5f) * Mathf.Pi * 0.5f;
                _node.DrawArc(_center, HitRadius + (1f - t) * 31f, angle - 0.31f, angle + 0.31f, 12,
                    new Color(1f, 0.89f, 0.59f, 0.5f + 0.5f * t), 3f, true);
            }

            if (_fallY is float y)
            {
                for (var i = -3; i <= 3; i++)
                {
                    var point = new Vector2(_center.X + 17f * i, y - 14f * (i & 1));
                    var end = point + Vector2.Up * (76f + 14f * (i & 3));
                    _node.DrawLine(point, end, new Color(1f, 0.88f, 0.62f, 0.63f), 2f, true);
                }
            }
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

/// <summary>原位血条和判定不动，只搬运一份躯干进框。结束或中断时把原躯干的位置和缩放放回去。</summary>
internal sealed class DanmakuLousePounceActor : IDisposable
{
    private readonly Node2D _original;
    private readonly Node2D _actor;
    private readonly MegaSprite _spine;
    private readonly Vector2 _home;
    private readonly Vector2 _fullScale;
    private readonly Vector2 _pounceScale;
    private readonly Vector2 _savedPosition;
    private readonly Vector2 _savedScale;
    private readonly float _savedRotation;
    private readonly bool _savedVisible;
    private bool _disposed;

    internal Vector2 Torso { get; private set; }
    internal Vector2 Position => _actor.Position;
    internal Vector2 Scale => _actor.Scale;

    internal static DanmakuLousePounceActor? Create(DanmakuArena arena, MonsterModel enemy)
    {
        if (enemy is not MegaCrit.Sts2.Core.Models.Monsters.LouseProgenitor
            || NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody() is not { } body
            || !body.IsClass(MegaSprite.spineClassName)
            || ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D actor)
            return null;

        // 从空 SpineSprite 开始，保留扩展管理的内部网格。
        actor.Name = "LousePounceVisuals";
        actor.Hide();
        arena.Interior.AddChild(actor);
        try
        {
            using var resource = body.Call("get_skeleton_data_res");
            actor.Call("set_skeleton_data_res", resource).Dispose();
            return new DanmakuLousePounceActor(arena, body, actor);
        }
        catch (Exception error)
        {
            actor.QueueFree();
            MainFile.Logger.Warn($"虱虫之祖骨架载入失败：{error.Message}");
            return null;
        }
    }

    private DanmakuLousePounceActor(DanmakuArena arena, Node2D original, Node2D actor)
    {
        _original = original;
        _actor = actor;
        _spine = new MegaSprite(actor);
        var placed = arena.Interior.GetGlobalTransformWithCanvas().AffineInverse() * original.GetGlobalTransformWithCanvas();
        _home = placed.Origin;
        _fullScale = placed.Scale;
        _pounceScale = _fullScale * DanmakuLousePouncePattern.ScaleRatio;
        _savedPosition = original.Position;
        _savedScale = original.Scale;
        _savedRotation = original.Rotation;
        _savedVisible = original.Visible;
        _actor.Rotation = placed.Rotation;
        _actor.ZAsRelative = true;
        _actor.ZIndex = 1;
        PlaceHome(0f);
        original.Hide();
    }

    internal void PlaceHome(float weight)
    {
        if (!Alive)
            return;

        var t = Smooth(weight);
        _actor.Position = _home;
        var load = Mathf.Sin(Mathf.Pi * weight) * 0.2f;
        _actor.Scale = _fullScale.Lerp(_pounceScale, t) * new Vector2(1f + load, 1f - load);
        _actor.Visible = true;
        var lift = Mathf.Lerp(DanmakuLousePouncePattern.TorsoLift / DanmakuLousePouncePattern.ScaleRatio,
            DanmakuLousePouncePattern.TorsoLift, t);
        Torso = _home - new Vector2(0f, lift);
    }

    internal void Fly(Vector2 from, Vector2 to, float weight)
    {
        if (!Alive)
            return;

        _actor.Position = from.Lerp(to, weight * weight);
        var spring = Mathf.Sin(weight * Mathf.Pi);
        _actor.Scale = _pounceScale * new Vector2(1f - 0.18f * spring, 1f + 0.32f * spring);
        _actor.Visible = true;
        Torso = _actor.Position - new Vector2(0f, DanmakuLousePouncePattern.TorsoLift);
    }

    internal void PlaceTorso(Vector2 torso, float squash = 1f)
    {
        if (!Alive)
            return;

        Torso = torso;
        _actor.Position = torso + new Vector2(0f, DanmakuLousePouncePattern.TorsoLift);
        _actor.Scale = new Vector2(_pounceScale.X / Mathf.Sqrt(squash), _pounceScale.Y * squash);
        _actor.Visible = true;
    }

    internal void Blend(Vector2 from, Vector2 fromScale, float weight)
    {
        if (!Alive)
            return;

        var t = Smooth(weight);
        _actor.Position = from.Lerp(_home, t) + Vector2.Up * (158f * Mathf.Sin(weight * Mathf.Pi));
        _actor.Scale = fromScale.Lerp(_fullScale, t);
        _actor.Visible = true;
    }

    internal void Play(string animation, float seconds = 0f)
    {
        if (!Alive)
            return;

        try
        {
            using var state = _spine.TryGetAnimationState();
            if (state == null)
                return;
            state.SetAnimation(animation, loop: seconds <= 0f);
            if (seconds <= 0f)
                return;

            using var entry = state?.GetCurrent(0);
            if (entry == null)
                return;

            entry.SetMixDuration(0.05f);
            var duration = entry.GetAnimationDuration();
            if (duration > 0.01f)
                entry.SetTimeScale(duration / seconds);
        }
        catch (Exception error)
        {
            MainFile.Logger.Warn($"虱虫之祖弹幕动作播放失败：{error.Message}");
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (GodotObject.IsInstanceValid(_actor))
        {
            _actor.Hide();
            _actor.QueueFree();
        }

        if (!GodotObject.IsInstanceValid(_original))
            return;

        _original.Position = _savedPosition;
        _original.Scale = _savedScale;
        _original.Rotation = _savedRotation;
        _original.Visible = _savedVisible;
    }

    private bool Alive => GodotObject.IsInstanceValid(_actor);

    private static float Smooth(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
