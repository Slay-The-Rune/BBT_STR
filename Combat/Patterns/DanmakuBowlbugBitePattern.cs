using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=101</c> <c>d=0</c> 盛碗虫啃咬／撕扯（卵、丝共用）：
/// 不搬动也不旋转战斗框，施放者以高频小碎步绕框啃食 3 口（每口约 4.5% 初始面积，牙印跨回合保留），
/// 啃中灵魂则隐藏咀嚼鼓肚皮，再按当前咬点泛化四向斜向吐出、撞击对面绿边触发二段伤害。
/// </summary>
internal static class DanmakuBowlbugBitePattern
{
    internal const int PatternId = 101;

    private const int BiteCount = 3;
    private const float StaggerPerSlotSeconds = 0.36f;
    private const float ScurryMinSeconds = 0.24f;
    private const float ScurryMaxSeconds = 0.42f;
    private const float ReturnSeconds = 0.36f;
    private const float TelegraphSeconds = 0.45f;
    private const float BiteWindupSeconds = 0.24f;
    private const float DigestSeconds = 0.50f;
    private const float SpitWindupSeconds = 0.16f;
    private const float BetweenBiteSeconds = 0.12f;
    private const float MouthEatBiasPx = 14f;
    private const float SpitSpeedPxPerSec = 780f;
    private const float SpitSpinRadiansPerSec = 8.2f;
    private const float SpitMaxSeconds = 0.65f;

    private static readonly Func<MonsterModel, string?> ReadAttackSfx =
        AccessTools.MethodDelegate<Func<MonsterModel, string?>>(
            AccessTools.PropertyGetter(typeof(MonsterModel), "AttackSfx"));

    internal static Task RunAsync(MonsterModel enemy, int damagePerHit) =>
        DanmakuArenaHost.Arena is { } arena
            ? new Sequence(arena, enemy, Math.Max(1, damagePerHit)).RunAsync()
            : Task.CompletedTask;

    private sealed class Sequence(DanmakuArena arena, MonsterModel enemy, int damage)
    {
        private readonly List<Eaten> _activeEaten = [];
        private DanmakuBowlbugBiteBox.Session _box = null!;
        private Node2D _stageLayer = null!;
        private DanmakuBowlbugPuppet? _puppet;
        private Random _random = null!;
        private Vector2 _currentFeet;
        private float _currentMini;
        private bool _currentFlipX;
        private float _currentAngle;
        private int? _lastSide;

        private int _staggerSlot;

        internal async Task RunAsync()
        {
            if (!enemy.Creature.IsAlive || enemy.CombatState is not { } combat)
                return;

            var run = RunManager.Instance?.DebugOnlyGetState();
            var seed = unchecked((int)((run?.Rng.Seed ?? 0UL) ^ (uint)(run?.TotalFloor ?? 0) * 7919u
                ^ (uint)combat.RoundNumber * 104729u ^ (enemy.Creature.CombatId ?? 0u) ^ 0x51A7));
            _random = new Random(seed);

            _box = DanmakuBowlbugBiteBox.AcquireForBite(combat, arena);
            _box.EnterRunner();
            _stageLayer = new Node2D { Name = "BowlbugBiteStage", ZIndex = 6 };
            _stageLayer.Draw += DrawCrumbs;
            arena.Interior.AddChild(_stageLayer);

            var field = arena.BulletField;
            field.BeginSimulation(enemy, arena.LocalSoul);
            var generation = field.SimulationGeneration;
            var staggerSlot = _staggerSlot = _box.ResolveStaggerSlot(enemy);

            try
            {
                _puppet = DanmakuBowlbugPuppet.Capture(enemy, _stageLayer);
                _currentFeet = _puppet?.Home ?? (_box.Core + Vector2.Right * 260f);
                _currentMini = 0f;
                _currentFlipX = false;
                _currentAngle = 0f;

                if (staggerSlot > 0 && !await HoldAsync(staggerSlot * StaggerPerSlotSeconds))
                    return;

                for (var bite = 0; bite < BiteCount; bite++)
                {
                    if (!CanContinue())
                        break;

                    if (!await ExecuteSingleBiteAsync(bite))
                        break;

                    if (bite < BiteCount - 1 && CanContinue())
                        await HoldAsync(BetweenBiteSeconds);
                }

                if (CanContinue() && _puppet != null)
                {
                    var returnFlip = _puppet.Home.X > _currentFeet.X + 8f;
                    await ScurryAsync(_currentFeet, _puppet.Home, ReturnSeconds, _currentMini, 0f,
                        moveFlipX: returnFlip, endFlipX: false, endAngle: 0f, orbitOutward: false);
                }
            }
            finally
            {
                ReleaseOwnedEaten();
                _puppet?.Dispose();
                if (GodotObject.IsInstanceValid(_stageLayer))
                {
                    _stageLayer.Hide();
                    _stageLayer.QueueFree();
                }

                _box.LeaveRunner();
                if (field.SimulationGeneration == generation)
                    field.EndSimulation();
            }
        }

        private async Task<bool> ExecuteSingleBiteAsync(int biteIndex)
        {
            var token = DanmakuPhase.WorkCancellation;
            var locked = false;
            var lockedSide = -1;
            DanmakuBowlbugBiteGeometry.BitePlan plan;
            List<Eaten> eaten;
            var waveOrdinal = 0;

            try
            {
                locked = await _box.AcquireBiteLockAsync(token);
                if (!locked || !CanContinue())
                    return false;

                waveOrdinal = Math.Min(7, _staggerSlot * BiteCount + biteIndex);
                var rawTarget = PickSoulTarget();
                var bounds = arena.BulletCoordinateBounds;
                var target = await DanmakuTunnelerAimSync.LockAsync(enemy, bounds, rawTarget, PatternId, waveOrdinal);
                if (!CanContinue())
                    return false;

                var orderedSides = DanmakuBowlbugBiteGeometry.OrderSidesToward(
                    _box.Polygon, target, _box.BusySides, _lastSide, _random);
                plan = DanmakuBowlbugBiteGeometry.PlanBite(
                    _box.Polygon, orderedSides, _box.InitialArea, target, _random);
                lockedSide = AxisToSide(plan.MouthAxis);
                _lastSide = lockedSide;
                _box.MarkSideBusy(lockedSide);

                var (standFeet, standFlipX, standAngle) = ComputeBiteStand(plan.MouthAnchor, plan.MouthAxis, _box.Core);
                var travelDist = _currentFeet.DistanceTo(standFeet);
                var scurryDuration = Mathf.Clamp(travelDist / 560f, ScurryMinSeconds, ScurryMaxSeconds);
                var runFlip = standFeet.X > _currentFeet.X + 8f;
                if (!await ScurryAsync(_currentFeet, standFeet, scurryDuration, _currentMini, 1f,
                    moveFlipX: runFlip, endFlipX: standFlipX, endAngle: standAngle, orbitOutward: _currentMini > 0.5f))
                    return false;

                _box.ShowChunk(plan.Chunk);
                if (!await ShowTelegraphAsync(standFeet, standFlipX, standAngle, plan.MouthAxis))
                {
                    _box.HideChunk();
                    return false;
                }

                PlayBiteAnim();
                if (!await LungeAsync(standFeet, standFlipX, standAngle, plan.MouthAxis))
                {
                    _box.HideChunk();
                    return false;
                }

                var previousPoly = _box.Polygon;
                eaten = CaptureEaten(previousPoly, plan);
                BeginEaten(eaten);
                _activeEaten.AddRange(eaten);
                _box.CommitBite(plan);
                _impact = plan.MouthAnchor;
                _axis = plan.MouthAxis;
                _crumbAge = 0;
                _stageLayer.QueueRedraw();
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
            }
            catch (OperationCanceledException) when (!CanContinue())
            {
                return false;
            }
            finally
            {
                if (lockedSide >= 0)
                    _box.ReleaseSide(lockedSide);
                if (locked)
                    _box.ReleaseBiteLock();
            }

            if (eaten.Count == 0)
                return CanContinue();

            await DamageEatenAsync(eaten, "bowlbug.bite.eat", (uint)waveOrdinal, ignoreInvulnerability: false);
            var livingEaten = eaten.Where(h => !h.Creature.IsDead && GodotObject.IsInstanceValid(h.Soul.Node)).ToList();
            if (livingEaten.Count > 0 && CanContinue())
            {
                await DigestAsync();
                if (CanContinue())
                    await SpitAsync(livingEaten, plan, (uint)waveOrdinal);
            }

            ReleaseEatenBatch(eaten);
            return CanContinue();
        }

        private Vector2 _impact, _axis;
        private float _crumbAge = 1;

        private void DrawCrumbs()
        {
            if (_crumbAge >= 1)
                return;
            var tangent = new Vector2(-_axis.Y, _axis.X);
            for (var i = -4; i <= 4; i++)
            {
                var dir = _axis.Rotated(i * 0.34f);
                var p = _impact + tangent * (i * 8) + dir * ((i % 2 == 0 ? 42 : 63) * _crumbAge)
                    + Vector2.Down * (22 * _crumbAge * _crumbAge);
                var scale = (1 - _crumbAge) * (i % 2 == 0 ? 4 : 6);
                _stageLayer.DrawSetTransform(p, _crumbAge * (i + 4));
                _stageLayer.DrawRect(new Rect2(-scale, -scale, 2 * scale, 2 * scale),
                    i % 2 == 0 ? Colors.White : DanmakuArena.FrameGreen);
            }
        }

        private async Task<bool> ShowTelegraphAsync(Vector2 standFeet, bool flipX, float angle, Vector2 mouthAxis)
        {
            var elapsed = 0f;
            while (CanContinue())
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                _box.PulseChunk(elapsed);
                var shake = Mathf.Sin(elapsed * 42f) * 1.8f;
                var pullBack = mouthAxis * (4f * Mathf.Clamp(elapsed / TelegraphSeconds, 0f, 1f));
                PosePuppet(standFeet + pullBack + new Vector2(shake, 0f), 1f, angle, 1f - 0.06f * Mathf.Clamp(elapsed / TelegraphSeconds, 0f, 1f), flipX);
                if (elapsed >= TelegraphSeconds)
                    return true;

                var dt = await StepAsync();
                elapsed = Mathf.Min(TelegraphSeconds, elapsed + dt);
                _box.Tick(dt);
            }

            return false;
        }

        private async Task<bool> LungeAsync(Vector2 standFeet, bool flipX, float angle, Vector2 mouthAxis)
        {
            var elapsed = 0f;
            while (CanContinue())
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var t = Mathf.Clamp(elapsed / BiteWindupSeconds, 0f, 1f);
                _box.PulseChunk(TelegraphSeconds + elapsed);
                var strike = Mathf.Sin(t * Mathf.Pi);
                var offset = -mouthAxis * (15f * strike);
                PosePuppet(standFeet + offset, 1f, angle, 1f + 0.12f * strike, flipX);
                if (elapsed >= BiteWindupSeconds)
                    return true;

                var dt = await StepAsync();
                elapsed = Mathf.Min(BiteWindupSeconds, elapsed + dt);
                _box.Tick(dt);
            }

            return false;
        }

        private async Task DigestAsync()
        {
            var baseFeet = _currentFeet;
            var baseAngle = _currentAngle;
            var baseFlip = _currentFlipX;
            var elapsed = 0f;
            while (elapsed < DigestSeconds && CanContinue())
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var dt = await StepAsync();
                elapsed += dt;
                _box.Tick(dt);
                var belly = 1f + Mathf.Sin(elapsed * 2.8f * Mathf.Tau) * 0.14f;
                var chewWobble = Mathf.Sin(elapsed * 6.5f * Mathf.Tau) * 0.06f;
                PosePuppet(baseFeet, 1f, baseAngle + chewWobble, belly, baseFlip);
            }

            PosePuppet(baseFeet, 1f, baseAngle, 1f, baseFlip);
        }

        private async Task SpitAsync(List<Eaten> eaten, DanmakuBowlbugBiteGeometry.BitePlan plan, uint ordinal)
        {
            if (eaten.Count == 0 || !CanContinue())
                return;

            PlaySpitAnim();
            if (!await HoldAsync(SpitWindupSeconds))
                return;

            var polygon = _box.Polygon;
            var slantSign = _random.Next(2) == 0 ? 1f : -1f;
            foreach (var hit in eaten)
            {
                if (hit.Creature.IsDead || !GodotObject.IsInstanceValid(hit.Soul.Node))
                {
                    hit.Done = true;
                    continue;
                }

                if (!DanmakuBowlbugBiteGeometry.TryPlanSpit(
                    polygon, plan.MouthAxis, plan.MouthAnchor, slantSign, out var spawn, out var impact, out var inward))
                {
                    ReleaseSingle(hit);
                    continue;
                }

                LaunchSpit(hit, polygon, spawn, impact, inward, plan.MouthAxis);
                slantSign = -slantSign;
            }

            var limit = SpitMaxSeconds;
            foreach (var hit in eaten)
            {
                if (!hit.Launched || !GodotObject.IsInstanceValid(hit.Soul.Node))
                    continue;

                var speed = Mathf.Max(1f, hit.Velocity.Length());
                var need = CenterOf(hit.Soul).DistanceTo(hit.Impact) / speed + 0.12f;
                if (need > limit)
                    limit = need;
            }

            var elapsed = 0f;
            while (elapsed < limit && eaten.Exists(h => !h.Done) && GodotObject.IsInstanceValid(arena.Node))
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var dt = await StepAsync();
                elapsed += dt;
                _box.Tick(dt);
                foreach (var hit in eaten)
                {
                    if (hit.Done || !GodotObject.IsInstanceValid(hit.Soul.Node))
                    {
                        hit.Done = true;
                        continue;
                    }

                    hit.Flown += dt;
                    hit.Soul.SetSpriteRotation(hit.Tilt + hit.Spin * hit.Flown);
                    if (StepFlight(hit, dt))
                        await ImpactSpitAsync(hit, polygon, ordinal);
                }
            }

            foreach (var hit in eaten)
            {
                if (hit.Done)
                    continue;

                if (GodotObject.IsInstanceValid(hit.Soul.Node))
                    await ImpactSpitAsync(hit, polygon, ordinal);
                else
                    hit.Done = true;
            }
        }

        private async Task ImpactSpitAsync(Eaten hit, Vector2[] polygon, uint ordinal)
        {
            hit.Done = true;
            if (GodotObject.IsInstanceValid(hit.Soul.Node))
            {
                PlaceInsideImpact(hit, polygon);
                hit.Soul.SetSpriteRotation(hit.Tilt + hit.Spin * hit.Flown);
            }

            _box.FlashBorder();
            DanmakuCombatSounds.PlayPhrogLandImpact();
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);

            if (!hit.Creature.IsDead)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                await ResolveContactDamageAsync(hit.Creature, "bowlbug.bite.spit", ordinal, ignoreInvulnerability: hit.Landed);
            }

            ReleaseSingle(hit);
        }

        private async Task<bool> ScurryAsync(
            Vector2 from,
            Vector2 to,
            float duration,
            float startMini,
            float endMini,
            bool moveFlipX,
            bool endFlipX,
            float endAngle,
            bool orbitOutward)
        {
            var control = ComputeScurryControl(from, to, _box.Core, orbitOutward);
            var steps = Mathf.Max(3f, Mathf.Round(duration * 13.5f));
            var startAngle = _currentAngle;
            var elapsed = 0f;
            while (CanContinue())
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var t = duration <= 0.001f ? 1f : Mathf.Clamp(elapsed / duration, 0f, 1f);
                var smooth = Smooth(t);
                var pos = Quad(from, control, to, smooth);
                var envelope = Mathf.Sin(t * Mathf.Pi);
                var stepPhase = t * steps * Mathf.Pi;
                var hop = -Mathf.Abs(Mathf.Sin(stepPhase)) * 7f * envelope;
                var sway = Mathf.Sin(stepPhase) * 0.09f * envelope;
                var squash = 1f - 0.08f * Mathf.Abs(Mathf.Sin(stepPhase)) * envelope;
                var mini = Mathf.Lerp(startMini, endMini, smooth);
                var flip = t < 0.85f ? moveFlipX : endFlipX;
                var angle = Mathf.Lerp(startAngle, endAngle, smooth) + sway;

                PosePuppet(pos + new Vector2(0f, hop), mini, angle, squash, flip);
                if (t >= 1f)
                {
                    PosePuppet(to, endMini, endAngle, 1f, endFlipX);
                    return true;
                }

                var dt = await StepAsync();
                elapsed = Mathf.Min(duration, elapsed + dt);
                _box.Tick(dt);
            }

            return false;
        }

        private void PosePuppet(Vector2 feet, float mini, float angle, float squash, bool flipX)
        {
            _currentFeet = feet;
            _currentMini = mini;
            _currentAngle = angle;
            _currentFlipX = flipX;
            _puppet?.Pose(_stageLayer, feet, mini, angle, squash, flipX);
        }

        private Vector2 PickSoulTarget()
        {
            var local = arena.LocalSoul;
            if (local != null && local.ParticipatesInDanmaku && GodotObject.IsInstanceValid(local.Node) && !local.ScriptedMotion)
                return local.GetPlayableClampWorldRect().GetCenter();

            foreach (var soul in arena.Souls)
            {
                if (soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node) && !soul.ScriptedMotion)
                    return soul.GetPlayableClampWorldRect().GetCenter();
            }

            return DanmakuVineShamblerChompGeometry.SafeInteriorPoint(_box.Polygon, _box.Core);
        }

        private List<Eaten> CaptureEaten(Vector2[] previous, DanmakuBowlbugBiteGeometry.BitePlan plan)
        {
            var eaten = new List<Eaten>();
            var combatState = CombatManager.Instance?.DebugOnlyGetState();
            foreach (var soul in arena.Souls)
            {
                if (!soul.ParticipatesInDanmaku || soul.ScriptedMotion || !GodotObject.IsInstanceValid(soul.Node))
                    continue;
                if (soul.BoundPlayerNetId is not ulong netId)
                    continue;

                var rect = soul.GetPlayableClampWorldRect();
                var center = rect.GetCenter();
                var caught = plan.FullCover
                    ? DanmakuVineShamblerChompGeometry.ContainsPoint(previous, center)
                        || DanmakuVineShamblerChompGeometry.RectOverlapsPolygon(rect, previous)
                    : WasBitten(previous, plan.Kept, center)
                        || WasBitten(previous, plan.Kept, center + plan.MouthAxis * MouthEatBiasPx);
                if (!caught)
                    continue;

                var creature = combatState?.Players.FirstOrDefault(p => p.NetId == netId)?.Creature;
                if (creature == null || creature.IsDead)
                    continue;

                eaten.Add(new Eaten(soul, creature));
            }

            return eaten;
        }

        private async Task DamageEatenAsync(List<Eaten> eaten, string site, uint ordinal, bool ignoreInvulnerability)
        {
            foreach (var hit in eaten)
            {
                if (hit.Creature.IsDead)
                    continue;

                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                hit.Landed |= await ResolveContactDamageAsync(hit.Creature, site, ordinal, ignoreInvulnerability);
                if (hit.Creature.IsDead && GodotObject.IsInstanceValid(hit.Soul.Node))
                    hit.Soul.SetScriptHidden(false);
            }
        }

        private async Task<bool> ResolveContactDamageAsync(Creature target, string site, uint ordinal, bool ignoreInvulnerability)
        {
            if (target.IsDead)
                return false;

            if (!DanmakuBulletResolveAction.UsesActionQueue)
                return await DanmakuBulletHit.TryApplyHitAsync(target, enemy, damage, ignoreInvulnerability: ignoreInvulnerability);

            if (target.Player is not { } player || !LocalContext.IsMe(player))
                return false;

            var willLand = ignoreInvulnerability || !DanmakuInvulnerability.IsInvulnerable(target);
            await DanmakuBulletResolveAction.ResolveContactAsync(
                target, enemy, damage, site, ordinal, ignoreInvulnerability: ignoreInvulnerability);
            return willLand;
        }

        private void BeginEaten(List<Eaten> eaten)
        {
            foreach (var hit in eaten)
            {
                if (!GodotObject.IsInstanceValid(hit.Soul.Node))
                    continue;

                hit.Soul.ScriptedMotion = true;
                hit.Soul.SetInputEnabled(false);
                hit.Soul.SetScriptHidden(true);
                HaltLocalMotion(hit.Soul);
            }
        }

        private void ReleaseEatenBatch(List<Eaten> eaten)
        {
            foreach (var hit in eaten)
            {
                ReleaseSingle(hit);
                _activeEaten.Remove(hit);
            }
        }

        private void ReleaseOwnedEaten()
        {
            foreach (var hit in _activeEaten)
                ReleaseSingle(hit);
            _activeEaten.Clear();
        }

        private static void ReleaseSingle(Eaten hit)
        {
            hit.Done = true;
            if (!GodotObject.IsInstanceValid(hit.Soul.Node))
                return;

            hit.Soul.ClearSpriteRotation();
            hit.Soul.SetScriptHidden(false);
            if (!hit.Creature.IsDead)
                hit.Soul.SetDanmakuParticipation(true);
            hit.Soul.ScriptedMotion = false;
            if (!hit.Creature.IsDead)
            {
                HaltLocalMotion(hit.Soul);
                hit.Soul.ClampPolygonPlayable();
                hit.Soul.SetSoulVisible(true);
                if (hit.Soul.IsBoundToLocalPlayer())
                    hit.Soul.SetInputEnabled(true);
            }
        }

        private void PlayBiteAnim()
        {
            if (enemy.Creature.IsDead)
                return;

            // Silk inherits the generic bowlbug_silk path, which is absent from the shipped bank.
            var sfx = enemy is BowlbugSilk ? "event:/sfx/enemy/enemy_attacks/workbug_egg/workbug_egg_attack" : ReadAttackSfx(enemy);
            if (!string.IsNullOrEmpty(sfx))
                SfxCmd.Play(sfx);
            _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", BiteWindupSeconds);
        }

        private void PlaySpitAnim()
        {
            if (enemy.Creature.IsDead)
                return;

            var trigger = enemy is BowlbugSilk or BowlbugEgg ? "Cast" : "Attack";
            _ = CreatureCmd.TriggerAnim(enemy.Creature, trigger, SpitWindupSeconds);
        }

        private async Task<bool> HoldAsync(float seconds)
        {
            var elapsed = 0f;
            while (elapsed < seconds && CanContinue())
            {
                DanmakuPhase.ThrowIfWorkCancelled();
                var dt = await StepAsync();
                elapsed += dt;
                _box.Tick(dt);
            }

            return CanContinue();
        }

        private bool CanContinue() =>
            enemy.Creature.IsAlive && GodotObject.IsInstanceValid(arena.Node) && GodotObject.IsInstanceValid(_stageLayer);

        private static (Vector2 Feet, bool FlipX, float Angle) ComputeBiteStand(
            Vector2 anchor, Vector2 mouthAxis, Vector2 core)
        {
            if (Mathf.Abs(mouthAxis.X) >= Mathf.Abs(mouthAxis.Y))
            {
                if (mouthAxis.X >= 0f)
                    return (anchor + new Vector2(40f, 22f), false, 0f);
                return (anchor + new Vector2(-40f, 22f), true, 0f);
            }

            var faceRight = anchor.X < core.X;
            var angle = (faceRight ? 1 : -1) * (mouthAxis.Y < 0 ? 0.70f : -0.88f);
            var mouth = new Vector2(faceRight ? 33 : -33, -14).Rotated(angle);
            return (anchor - mouth + mouthAxis * 6, faceRight, angle);
        }

        private static Vector2 ComputeScurryControl(Vector2 from, Vector2 to, Vector2 core, bool orbitOutward)
        {
            var mid = (from + to) * 0.5f;
            if (!orbitOutward)
                return mid + Vector2.Up * 26f;

            var away = mid - core;
            if (away.LengthSquared() < 16f)
            {
                var perp = (to - from).Rotated(-Mathf.Pi * 0.5f);
                away = perp.LengthSquared() < 1f ? Vector2.Up : perp;
            }

            var push = Mathf.Clamp(from.DistanceTo(to) * 0.38f, 34f, 150f);
            return mid + away.Normalized() * push;
        }

        private static int AxisToSide(Vector2 axis)
        {
            if (Mathf.Abs(axis.X) >= Mathf.Abs(axis.Y))
                return axis.X >= 0f ? 0 : 1;
            return axis.Y < 0f ? 2 : 3;
        }

        private static bool WasBitten(Vector2[] previous, Vector2[] next, Vector2 point) =>
            DanmakuVineShamblerChompGeometry.ContainsPoint(previous, point)
            && !DanmakuVineShamblerChompGeometry.ContainsPoint(next, point);

        private static void LaunchSpit(
            Eaten hit, Vector2[] polygon, Vector2 spawn, Vector2 impact, Vector2 inward, Vector2 mouthAxis)
        {
            PlaceCenter(hit.Soul, spawn);
            var outDir = mouthAxis.LengthSquared() < 0.0001f ? Vector2.Right : mouthAxis.Normalized();
            for (var step = 0; step < 20 && Overlaps(hit.Soul, polygon); step++)
                PlaceCenter(hit.Soul, CenterOf(hit.Soul) + outDir * 8f);

            var direction = impact - CenterOf(hit.Soul);
            if (direction.LengthSquared() < 1f)
                direction = -outDir;
            direction = direction.Normalized();

            hit.Impact = impact;
            hit.Inward = inward.LengthSquared() < 0.0001f ? outDir : inward.Normalized();
            hit.Velocity = direction * SpitSpeedPxPerSec;
            hit.Tilt = direction.Angle();
            hit.Spin = (direction.X >= 0f ? 1f : -1f) * SpitSpinRadiansPerSec;
            hit.Flown = 0f;
            hit.Launched = true;
            hit.Soul.SetDanmakuParticipation(false);
            hit.Soul.SetSpriteRotation(hit.Tilt);
            hit.Soul.SetScriptHidden(false);
            hit.Soul.SetSoulVisible(true);
        }

        private static bool StepFlight(Eaten hit, float delta)
        {
            if (!GodotObject.IsInstanceValid(hit.Soul.Node))
                return true;

            var speed = hit.Velocity.Length();
            if (speed < 1f)
                return true;

            var dir = hit.Velocity / speed;
            var remaining = (hit.Impact - CenterOf(hit.Soul)).Dot(dir);
            if (remaining <= 3f)
                return true;

            var step = Mathf.Min(speed * delta, remaining);
            hit.Soul.Node.Position += dir * step;
            return remaining - step <= 3f;
        }

        private static void PlaceInsideImpact(Eaten hit, Vector2[] polygon)
        {
            if (!GodotObject.IsInstanceValid(hit.Soul.Node))
                return;

            var inward = hit.Inward.LengthSquared() < 0.0001f ? Vector2.Right : hit.Inward.Normalized();
            if (!TrySeatInside(hit, polygon, inward))
                TrySeatInside(hit, polygon, -inward);
        }

        private static bool TrySeatInside(Eaten hit, Vector2[] polygon, Vector2 inward)
        {
            var rect = hit.Soul.GetPlayableClampWorldRect();
            var half = Mathf.Abs(inward.X) * rect.Size.X * 0.5f + Mathf.Abs(inward.Y) * rect.Size.Y * 0.5f;
            PlaceCenter(hit.Soul, hit.Impact + inward * (half + 4f));
            for (var i = 0; i < 8 && !DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, CenterOf(hit.Soul)); i++)
                PlaceCenter(hit.Soul, CenterOf(hit.Soul) + inward * 8f);

            return DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, CenterOf(hit.Soul));
        }

        private static bool Overlaps(DanmakuSoul soul, Vector2[] polygon)
        {
            var rect = soul.GetPlayableClampWorldRect();
            return DanmakuVineShamblerChompGeometry.ContainsPoint(polygon, rect.GetCenter())
                || DanmakuVineShamblerChompGeometry.RectOverlapsPolygon(rect, polygon);
        }

        private static Vector2 CenterOf(DanmakuSoul soul) => soul.GetPlayableClampWorldRect().GetCenter();

        private static void PlaceCenter(DanmakuSoul soul, Vector2 center)
        {
            var bounds = soul.GetPlayableClampBoundsInNode();
            soul.Node.Position = center - bounds.GetCenter();
        }

        private static void HaltLocalMotion(DanmakuSoul soul)
        {
            soul.SetPhysicsDucking(false);
            if (soul.IsBoundToLocalPlayer())
                DanmakuBlueSoulGameplay.HaltScripted();
        }

        private async Task<float> StepAsync()
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (_crumbAge < 1 && GodotObject.IsInstanceValid(_stageLayer))
            {
                _crumbAge += dt / 0.28f;
                _stageLayer.QueueRedraw();
            }
            return dt;
        }

        private static Vector2 Quad(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            var u = 1f - t;
            return a * (u * u) + b * (2f * u * t) + c * (t * t);
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private sealed class Eaten(DanmakuSoul soul, Creature creature)
        {
            internal DanmakuSoul Soul { get; } = soul;
            internal Creature Creature { get; } = creature;
            internal bool Landed { get; set; }
            internal bool Done { get; set; }
            internal bool Launched { get; set; }
            internal Vector2 Velocity { get; set; }
            internal Vector2 Impact { get; set; }
            internal Vector2 Inward { get; set; }
            internal float Tilt { get; set; }
            internal float Spin { get; set; }
            internal float Flown { get; set; }
        }
    }
}
