using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using static BBT_STR.Combat.Patterns.DanmakuFogmogChargeSequence;

namespace BBT_STR.Combat.Patterns;

/// <summary>雾菇 id=27，d=1/2/3：八向假身、分组闪白与冲盾。d=0 的轨迹变魂见 DanmakuFogmogIntroPattern。</summary>
internal static class DanmakuFogmogChargePattern
{
    internal const int PatternId = 27;
    internal const string ChargeTypeId = "fogmog_charge";
    internal static float BodySize(int difficulty) => UsesPolishedPresentation(difficulty) ? 152f : 76f;
    // 调试覆盖可能借用无伤害的召唤回合；攻击不能因此生成零伤害碰撞弹。
    internal static int ResolveDamage(int damage) => damage > 0 ? damage : 8;
    private const float CopyOpacity = 0.45f;
    private const float OrbitStepSeconds = 0.15f;

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damage) => RunAsync(enemy, damage, 1);
    internal static Task RunDifficulty2Async(MonsterModel enemy, int damage) => RunAsync(enemy, damage, 2);
    internal static Task RunDifficulty3Async(MonsterModel enemy, int damage) => RunAsync(enemy, damage, 3);

    private static async Task RunAsync(MonsterModel enemy, int damage, int difficulty)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;
        damage = ResolveDamage(damage);
        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var center = bounds.GetCenter();
        var bodySize = BodySize(difficulty);
        var radius = Mathf.Max(bounds.Size.X, bounds.Size.Y) * 0.5f + bodySize;
        var actors = new Dictionary<Direction, DanmakuFogmogActor>();
        var copies = new List<DanmakuFogmogActor>();
        using var real = DanmakuFogmogActor.Capture(enemy);
        var eyeMonster = enemy.CombatState?.Enemies
            .FirstOrDefault(c => c.IsAlive && c.Monster is EyeWithTeeth)?.Monster;
        using var eye = eyeMonster == null ? null : DanmakuFogmogActor.Capture(eyeMonster);
        if (real == null)
        {
            MainFile.Logger.Error("雾菇冲撞缺少场上身体，无法播放骨骼演出。");
            return;
        }

        var soul = DanmakuGreenSoulTurn.FindActiveSoul() ?? arena.LocalSoul;
        if (soul?.BoundPlayerNetId is not ulong ownerId)
            return;
        var contactLimit = ForDifficulty(difficulty).Sum(group => group.Count(beat => !beat.Feint));
        var hits = DanmakuFogmogHitSession.Begin(enemy, ownerId, damage, contactLimit);
        var eyeContacts = new List<DanmakuFogmogHitSession.Contact>();
        var participation = new DanmakuFogmogEyeParticipation(
            () => eyeMonster?.Creature.IsAlive == true,
            () =>
            {
                foreach (var contact in eyeContacts)
                    contact.Retire();
                foreach (var copy in copies)
                    copy.Dispose();
                copies.Clear();
                foreach (var direction in actors.Keys.Where(d => d != Direction.Up).ToArray())
                    actors.Remove(direction);
                // 尽早送回眼睛，避免死亡／复活期间仍被绕圈代码拖动。
                eye?.Dispose();
            });
        void OnEyeDied(Creature _) => participation.Withdraw();
        if (eyeMonster != null)
            eyeMonster.Creature.Died += OnEyeDied;

        var simulationStarted = false;
        try
        {
            field.ConfigureBounds(bounds);
            // 旁观端只渲染、执行同步动作；本地碰撞权威仅属于独战玩家。
            field.BeginSimulation(enemy, soul.IsBoundToLocalPlayer() ? soul : null);
            simulationStarted = true;
            real.SetSize(bodySize, 1f);
            real.Place(center + Vector2.Up * radius);
            actors[Direction.Up] = real;
            eye?.SetSize(bodySize * (UsesPolishedPresentation(difficulty) ? 0.7f : 0.6f), 1f);

            // 每经过 45° 留下一只动态半透明假身（含绕满 360° 的上方假身）。
            // 上方冲撞由真身执行；完整的一圈仍保留第八只假身。
            for (var step = 1; participation.Check() && step <= 8; step++)
            {
                var start = (step - 1) * Mathf.Pi / 4f;
                var end = step * Mathf.Pi / 4f;
                await Animate(field, enemy, OrbitStepSeconds, t =>
                {
                    var angle = Mathf.Lerp(start, end, t);
                    var point = center + Vector2.Up.Rotated(angle) * radius;
                    // 触手端靠近雾菇；走过半圈后翻转，避免倒挂方向不协调。
                    eye?.Place(point + (point - center).Normalized() * (bodySize * 0.4f),
                        angle > Mathf.Pi ? Mathf.Pi : 0f);
                }, participation, requiresEye: true);
                if (!IsActive(field, enemy))
                    return;
                if (!participation.Check())
                    break;
                var copy = real.Clone();
                if (copy == null)
                    throw new InvalidOperationException("雾菇假身骨架复制失败。");
                copies.Add(copy);
                copy.SetSize(bodySize, CopyOpacity);
                var direction = (Direction)(step % 8);
                copy.Place(center + FromDirection(direction) * radius);
                if (direction != Direction.Up)
                    actors[direction] = copy;
            }

            foreach (var group in ForDifficulty(difficulty))
            {
                // 「/」之前的闪白序列全部完成后，立刻执行本组冲撞。
                for (var i = 0; i < group.Length; i++)
                {
                    participation.Check();
                    // 幻象的来源必须存活。眼睛被直接击杀、等待原版复活的回合，不凭空补假身。
                    actors.TryGetValue(group[i].From, out var actor);
                    var flash = FlashSeconds(difficulty);
                    if (actor != null && IsActive(field, enemy))
                        DanmakuCombatSounds.PlayGreenBlock(); // bell.wav：每次闪白起点单独提示，包含假动作。
                    await Animate(field, enemy, flash,
                        t => actor?.Flash(Mathf.Min(1f, t / 0.15f) * Mathf.Min(1f, (1f - t) / 0.2f)), participation);
                    actor?.Flash(0f);
                    if (i + 1 < group.Length)
                        await Animate(field, enemy, IntervalSeconds(difficulty) - flash, _ => { }, participation);
                }

                foreach (var beat in group)
                {
                    participation.Check();
                    if (!IsActive(field, enemy))
                        return;
                    if (!actors.TryGetValue(beat.From, out var actor))
                        continue;
                    await Charge(field, enemy, actor, center,
                        FromDirection(beat.From), radius, bodySize, beat.Feint,
                        damage,
                        hits, participation, eyeContacts, requiresEye: beat.From != Direction.Up,
                        polished: UsesPolishedPresentation(difficulty));
                }
                // 本组所有冲撞（含归位）完成，下一组才恢复闪白。
            }
        }
        catch (Exception error)
        {
            hits.Abort(error);
            throw;
        }
        finally
        {
            try
            {
                if (eyeMonster != null)
                    eyeMonster.Creature.Died -= OnEyeDied;
                foreach (var contact in eyeContacts)
                    contact.Retire();
                foreach (var copy in copies)
                    copy.Dispose();
            }
            catch (Exception error)
            {
                hits.Abort(error);
                throw;
            }
            finally
            {
                // 失败不是成功结算，但不能因此遗留 simulation 租约。
                await hits.FinishPatternAsync(() =>
                {
                    if (simulationStarted && GodotObject.IsInstanceValid(field.Node))
                        field.EndSimulation();
                });
            }
        }
    }

    private static async Task Charge(DanmakuBulletField field, MonsterModel enemy,
        DanmakuFogmogActor actor, Vector2 center, Vector2 from, float radius, float bodySize,
        bool feint, int damage, DanmakuFogmogHitSession hits,
        DanmakuFogmogEyeParticipation participation,
        List<DanmakuFogmogHitSession.Contact> eyeContacts, bool requiresEye, bool polished)
    {
        var origin = center + from * radius;
        if (feint)
        {
            // 假动作从不生成判伤弹；只短移，下一撞在更短的间隔后发起。
            await Animate(field, enemy, FeintIntervalSeconds, t =>
                actor.Place(origin - from * (bodySize * 0.18f * Mathf.Sin(t * Mathf.Pi))),
                participation, requiresEye);
            if (IsActive(field, enemy) && (!requiresEye || participation.Check()))
                actor.Place(origin);
            return;
        }

        if (requiresEye && !participation.Check())
            return;
        var impact = new ImpactFeedback(actor);
        var approachSeconds = polished ? 0.18f : 0.075f;
        actor.SetCharging(true);
        try
        {
            var contact = hits.CreateContact(damage, () => !requiresEye || participation.Check(), impact.Trigger);
            if (requiresEye)
                eyeContacts.Add(contact);
            var colliderSize = new Vector2(24f, 24f);
            var contactOffset = actor.ChargeContactOffset(from, colliderSize.X * 0.5f);
            var bullet = field.Spawn(new DanmakuBullet
            {
                TypeId = ChargeTypeId,
                Position = origin - contactOffset - colliderSize * 0.5f,
                Velocity = Vector2.Zero,
                VisualSize = colliderSize, // 小判定盒跟随身体前沿，避免身体中心碰盾时已大幅穿入轨道。
                HitboxSize = colliderSize,
                TexturePath = string.Empty,
                Damage = damage,
                Indestructible = false,
                GrazePoints = 0f,
                FogmogContact = contact,
            }, enemy, "fogmog.charge.body");

            var stopped = origin;
            void MoveTo(Vector2 position)
            {
                // 挡住或命中后即收步，不让已消弹的身体继续穿过盾。
                if (bullet == null || bullet.Consumed || !contact.CanCollide)
                    return;
                stopped = position;
                actor.Place(stopped);
                bullet.Position = stopped - contactOffset - colliderSize * 0.5f;
            }

            // 身体前沿刚接触盾外缘时必采样一次；1px 重叠避免浮点边界漏判。
            var shieldPoint = center + contactOffset
                + from * (DanmakuGreenSoulGameplay.ShieldOuterRadius + colliderSize.X * 0.5f - 1f);
            await Animate(field, enemy, approachSeconds,
                t => MoveTo(origin.Lerp(shieldPoint, t * t)), participation, requiresEye, impact);
            await Animate(field, enemy, polished ? 0.045f : 0.025f,
                t => MoveTo(shieldPoint.Lerp(center + contactOffset, t)), participation, requiresEye, impact);
            await Animate(field, enemy, 0.025f, _ => { }, participation, requiresEye, impact);
            contact.Retire();
            actor.SetCharging(false);
            await Animate(field, enemy, polished ? 0.22f : 0.09f,
                t => actor.Place(stopped.Lerp(origin, 1f - (1f - t) * (1f - t))), participation, requiresEye, impact);
            if (IsActive(field, enemy) && (!requiresEye || participation.Check()))
                actor.Place(origin);
        }
        finally { actor.SetCharging(false); actor.SetAnimationSpeed(1f); }
    }

    private sealed class ImpactFeedback(DanmakuFogmogActor actor)
    {
        private float _remaining;
        private bool _played;
        internal void Trigger()
        {
            if (_played) return;
            _played = true;
            _remaining = 0.1f;
            actor.SetAnimationSpeed(0f);
            MegaCrit.Sts2.Core.Nodes.NGame.Instance?.ScreenShake(
                MegaCrit.Sts2.Core.Nodes.Vfx.Utilities.ShakeStrength.Medium,
                MegaCrit.Sts2.Core.Nodes.Vfx.Utilities.ShakeDuration.Short, 90f);
        }
        internal float Advance(float delta)
        {
            var held = Mathf.Min(delta, _remaining);
            _remaining -= held;
            if (held > 0f && _remaining <= 0f) actor.SetAnimationSpeed(1f);
            return delta - held;
        }
    }

    private static Vector2 FromDirection(Direction direction) =>
        Vector2.Up.Rotated((int)direction * Mathf.Pi / 4f);

    private static bool IsActive(DanmakuBulletField field, MonsterModel enemy) =>
        enemy.Creature.IsAlive && DanmakuArenaHost.Arena?.BulletField == field
        && GodotObject.IsInstanceValid(field.Node) && field.Node.IsInsideTree();

    private static async Task Animate(DanmakuBulletField field, MonsterModel enemy,
        float seconds, Action<float> update, DanmakuFogmogEyeParticipation participation, bool requiresEye = false, ImpactFeedback? impact = null)
    {
        bool CanUpdate()
        {
            var eyeAlive = participation.Check();
            return IsActive(field, enemy) && (!requiresEye || eyeAlive);
        }
        var elapsed = 0f;
        if (CanUpdate())
            update(0f);
        while (elapsed < seconds && CanUpdate())
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!CanUpdate())
                return;
            var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += impact?.Advance(delta) ?? delta;
            if (!CanUpdate())
                return;
            update(Mathf.Min(1f, elapsed / seconds));
        }
    }
}
