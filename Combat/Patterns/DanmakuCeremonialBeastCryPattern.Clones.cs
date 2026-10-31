using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

// id=62 d=1 lives in this file. The class summary on the other part is the d=0 roar.
internal static partial class DanmakuCeremonialBeastCryPattern
{
    internal static async Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet)
    {
        CloneChargeRun.CheckStarTable();
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null || !soul.ParticipatesInDanmaku)
            return;

        var player = FindPlayer(soul);
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        if (player == null || rig == null || !rig.IsValid)
        {
            rig?.Restore();
            CloneChargeRun.Log("skip: player or rig missing");
            await DanmakuFrameWait.WaitSecondsAsync(0.5f);
            return;
        }

        var run = new CloneChargeRun(arena, soul, enemy, player, rig, damagePerBullet);
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            await run.ExecuteAsync();
            if (run.HitTask != null)
                await run.HitTask;
        }
        finally
        {
            run.Cleanup();
        }
    }

    private static Creature? FindPlayer(DanmakuSoul soul)
    {
        if (soul.BoundPlayerNetId is not ulong netId)
            return null;

        var state = CombatManager.Instance?.DebugOnlyGetState();
        return state?.Players.FirstOrDefault(p => p.NetId == netId)?.Creature;
    }

    private sealed class CloneChargeRun
    {
        internal const int CloneCount = 6;

        /// <summary>
        /// Logic frames from one clone's charge start to the next. Playtest knob.
        /// 4 frames at 30 Hz is about 0.13 s, so the six dashes overlap.
        /// </summary>
        private const int ChargeStartGapFrames = 4;

        /// <summary>One white flash on that fake, then it moves. Not a second warning and not a multi-flash beat.</summary>
        private const int FlashFrames = 8;

        /// <summary>Stars spawn this many logic frames after the selected charge has started.</summary>
        private const int StarsDelayFrames = 2;

        /// <summary>
        /// Star count after each charge, index 0 first. 0 spawns nothing.
        /// Not every charge. Every non-zero entry is 2 or 3.
        /// </summary>
        private static readonly int[] StarsAfterCharge = [0, 2, 0, 3, 0, 2];

        /// <summary>
        /// id=61 d=3 <c>PhantomScale</c>. The mesh hurtbox is that rig's skeleton times the node transform,
        /// so 0.5 shrinks the contact shape with the body. Not a second hit volume.
        /// </summary>
        private const float CloneScale = 0.5f;

        /// <summary>
        /// Permanent white fog on each fake (<c>fogalf</c> via <see cref="DanmakuCeremonialBeastRig.SetFogAlpha"/>).
        /// 0.22 is the id=61 d=3 rest constant: about a quarter of the 0.8 telegraph peak, still readable on the black box.
        /// The true body stays at 0. This file does not retune id=61.
        /// </summary>
        private const float CloneRestFog = 0.22f;

        /// <summary>id=61 charge speed: 20 DR px per logic frame.</summary>
        private const float ChargeSpeedPx = 20f * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;

        private const float ChargeAccelSec = 0.12f;

        private const float ChargeMinRamp = 0.5f;

        private const float EntryPadPx = 20f;

        private const float ExitPadPx = 12f;

        /// <summary>Extra rightward rest offset per clone so six bodies can be counted. Playtest knob.</summary>
        private const float RestStaggerPx = 18f;

        /// <summary>Screen pixels from the head bone toward the neck, past the skull. Playtest knob.</summary>
        private const float BehindHeadPadPx = 36f;

        /// <summary>Perpendicular gap between the 2 or 3 stars, still in the behind-head cluster.</summary>
        private const float HeadStarSpreadPx = 18f;

        private const float StarHoldSec = 3.2f;

        private const float TailAfterExitSec = 0.4f;

        private const float MaxRunSec = 9f;

        private const string ChargeSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

        private readonly DanmakuArena _arena;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly Creature _player;

        private readonly DanmakuCeremonialBeastRig _real;

        private readonly int _damage;

        private readonly List<Clone> _clones = [];

        private float _runTime;

        private float _logicFrames;

        private float _allOutAt = -1f;

        private float _lastStarAt = -1f;

        private int _starsSpawned;

        private bool _sim;

        private bool _loggedHead;

        internal Task? HitTask { get; private set; }

        internal CloneChargeRun(
            DanmakuArena arena,
            DanmakuSoul soul,
            MonsterModel enemy,
            Creature player,
            DanmakuCeremonialBeastRig real,
            int damagePerBullet)
        {
            _arena = arena;
            _soul = soul;
            _enemy = enemy;
            _player = player;
            _real = real;
            _damage = Math.Max(1, damagePerBullet > 0 ? damagePerBullet : StarContactDamage);
        }

        internal static void CheckStarTable()
        {
            if (StarsAfterCharge.Length != CloneCount)
                throw new InvalidOperationException("id=62 d=1 star table must have one entry per clone.");

            var any = false;
            var every = true;
            foreach (var n in StarsAfterCharge)
            {
                if (n == 0)
                {
                    every = false;
                    continue;
                }

                any = true;
                if (n is not (2 or 3))
                    throw new InvalidOperationException("id=62 d=1 star volley must be 2 or 3.");
            }

            if (!any || every)
                throw new InvalidOperationException("id=62 d=1 stars follow selected charges, not every charge and not none.");
        }

        internal async Task ExecuteAsync()
        {
            if (!Alive())
                return;

            OpenOrange();
            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            _sim = true;

            if (!await WaitUntilReadyAsync())
            {
                Log("skip: box or body not ready");
                return;
            }

            if (!TryBox(out var box) || !TrySpawnClones(box))
            {
                Log($"skip: spawned {_clones.Count}, need {CloneCount}");
                return;
            }

            while (Alive() && _runTime < MaxRunSec)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _runTime += dt;
                _logicFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
                if (!TryBox(out box))
                    break;

                // True body stays full size on its combat anchor. No permanent fog, and it never takes the charge anim.
                _real.SetVisualScale(1f);
                _real.SetFogAlpha(0f);
                _real.SetGhostAlpha(1f);
                _real.SetTelegraphFlash(0f);
                _real.Place(0f, 0f);
                _real.SustainAboveBox();

                var heart = HeartRect();
                var allExited = true;
                foreach (var clone in _clones)
                {
                    TickClone(clone, dt, box, heart);
                    if (!clone.Exited)
                        allExited = false;
                }

                if (!allExited)
                    continue;

                if (_allOutAt < 0f)
                    _allOutAt = _runTime;

                if (StarsSettled())
                    break;
            }

            Log($"done t={_runTime:0.00} stars={_starsSpawned} logic={_logicFrames:0.0}");
        }

        internal void Cleanup()
        {
            foreach (var clone in _clones)
            {
                clone.Rig.SetTelegraphFlash(0f);
                clone.Rig.Restore();
            }

            if (_sim && GodotObject.IsInstanceValid(_arena.BulletField.Node))
                _arena.BulletField.EndSimulation();

            _sim = false;
            _real.SetTelegraphFlash(0f);
            _real.Restore();
        }

        internal static void Log(string message) =>
            MainFile.Logger.Info("[BBT cry d1] " + message);

        private void OpenOrange()
        {
            if (!DanmakuOrangeSoulGameplay.IsActive)
            {
                DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
                _soul.StampActiveSoulColor();
            }

            DanmakuArenaHost.ExpandToOrangeFrame();
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            DanmakuOrangeSoulScroll.Restart();
            DanmakuOrangeSoulScroll.Alpha = 1f;
            _soul.ScriptedMotion = false;
            _arena.Node.Rotation = 0f;
            _real.PlayStand();
            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetGhostAlpha(1f);
            _real.SetTelegraphFlash(0f);
            _real.Place(0f, 0f);
            _real.Lift(BeastDrawZ);
            _real.SustainAboveBox();
        }

        private async Task<bool> WaitUntilReadyAsync()
        {
            for (var i = 0; i < 12; i++)
            {
                _real.Place(0f, 0f);
                _real.UpdateShape();
                if (TryBox(out _) && _real.Bounds.Size.X > 8f && _real.Bounds.Size.Y > 8f)
                    return true;

                await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            return false;
        }

        private bool TrySpawnClones(Rect2 box)
        {
            for (var i = 0; i < CloneCount; i++)
            {
                var rig = _real.SpawnPhantom(Vector2.Zero);
                if (rig == null || !rig.IsValid)
                    return false;

                _clones.Add(new Clone(i, rig));
            }

            for (var i = 0; i < _clones.Count; i++)
            {
                var rig = _clones[i].Rig;
                // Same clone rig as id=61 d=3: duplicated skeleton, half scale, white fog shader. Not a tinted sprite copy.
                rig.SetVisualScale(CloneScale);
                rig.AttachPhantomLook();
                rig.SetGhostAlpha(1f);
                rig.SetTelegraphFlash(0f);
                rig.SetFogAlpha(CloneRestFog);
                rig.Lift(BeastDrawZ);
                rig.SustainAboveBox();
                rig.Place(0f, 0f);
                rig.UpdateShape();
                var bounds = rig.Bounds;
                if (bounds.Size.X < 8f || bounds.Size.Y < 8f)
                    return false;

                // Six lanes just outside the right edge. Same first-pass seats as the previous d=1 layout.
                var laneY = Mathf.Lerp(box.Position.Y, box.End.Y, (i + 0.5f) / CloneCount);
                var shift = new Vector2(
                    box.End.X + EntryPadPx + i * RestStaggerPx - bounds.Position.X,
                    laneY - bounds.GetCenter().Y);
                rig.ShiftHome(shift);
                rig.Place(0f, 0f);
            }

            Log($"clones={_clones.Count} scale={CloneScale:0.00} fog={CloneRestFog:0.00} gapFrames={ChargeStartGapFrames}");
            return _clones.Count == CloneCount;
        }

        private void TickClone(Clone clone, float dt, Rect2 box, Rect2 heart)
        {
            var rig = clone.Rig;
            if (!rig.IsValid)
                return;

            var start = ChargeStartFrame(clone.Index);
            if (clone.Exited)
            {
                TrySpawnStars(clone, start);
                return;
            }

            rig.SustainAboveBox();
            // Opaque body. The white mark is fogalf, not a transparent ghost.
            rig.SetGhostAlpha(1f);
            rig.SetFogAlpha(CloneRestFog);
            if (!clone.Charging)
            {
                var into = _logicFrames - clone.Index * ChargeStartGapFrames;
                var weight = into >= 0f && into < FlashFrames ? 1f - into / FlashFrames : 0f;
                rig.SetTelegraphFlash(weight);
                rig.Place(0f, 0f);
                if (_logicFrames + 0.001f < start)
                    return;

                clone.Charging = true;
                rig.SetTelegraphFlash(0f);
                rig.SetFogAlpha(CloneRestFog);
                rig.PlayCharge();
                SfxCmd.Play(ChargeSfx);
                Log($"charge {clone.Index} t={_runTime:0.00}");
            }

            clone.ChargeTime += dt;
            var ramp = Mathf.Clamp(clone.ChargeTime / ChargeAccelSec, ChargeMinRamp, 1f);
            clone.X -= (ChargeSpeedPx * ramp + DashPushPxPerSec()) * dt;
            rig.Place(clone.X, 0f);
            rig.UpdateShape();

            TrySpawnStars(clone, start);

            if (!clone.Hit
                && !DanmakuInvulnerability.IsInvulnerable(_player)
                && rig.Overlaps(heart))
            {
                clone.Hit = true;
                var hit = DanmakuBulletHit.TryApplyHitAsync(_player, _enemy, _damage);
                HitTask = HitTask == null ? hit : Task.WhenAll(HitTask, hit);
            }

            if (rig.Bounds.End.X < box.Position.X - ExitPadPx)
            {
                clone.Exited = true;
                rig.SetTelegraphFlash(0f);
                rig.SetFogAlpha(0f);
                rig.SetGhostAlpha(0f);
            }
        }

        private void TrySpawnStars(Clone clone, float chargeStart)
        {
            if (clone.StarsSpawned || !clone.Charging)
                return;

            if (_logicFrames + 0.001f < chargeStart + StarsDelayFrames)
                return;

            var count = StarsAfterCharge[clone.Index];
            if (count == 0)
            {
                clone.StarsSpawned = true;
                return;
            }

            if (count is not (2 or 3))
                return;

            if (!TryBehindHead(out var behind, out var side, out var how))
                return;

            var locals = new Vector2[count];
            for (var s = 0; s < count; s++)
            {
                var slot = s - (count - 1) * 0.5f;
                var global = behind + side * (slot * HeadStarSpreadPx);
                if (!TryInteriorLocal(global, out locals[s]))
                    return;
            }

            var field = _arena.BulletField;
            var spawned = 0;
            for (var s = 0; s < count; s++)
            {
                var bullet = DanmakuCeremonialBeastDeathStarBullet.CreateImmediateSeek(
                    locals[s],
                    FanIndex(s, count),
                    PixelScale,
                    _damage);
                if (field.Spawn(bullet, _enemy) != null)
                    spawned++;
            }

            // One volley only. A short count is logged; retrying would stack another 2 or 3.
            clone.StarsSpawned = true;
            if (spawned <= 0)
            {
                Log($"star shortfall after charge {clone.Index}: 0/{count}");
                return;
            }

            _starsSpawned += spawned;
            _lastStarAt = _runTime;
            if (spawned != count)
            {
                Log($"star shortfall after charge {clone.Index}: {spawned}/{count}");
                return;
            }
            if (!_loggedHead)
            {
                _loggedHead = true;
                Log($"head-stars via {how} behind=({behind.X:0.0},{behind.Y:0.0})");
            }

            Log($"stars after charge {clone.Index} count={spawned}");
        }

        private bool TryBehindHead(out Vector2 behind, out Vector2 side, out string how)
        {
            behind = default;
            side = Vector2.Down;
            how = "none";
            if (_real.TryBoneGlobal("head", out var head))
            {
                var back = Vector2.Right;
                if (_real.TryBoneGlobal("face", out var face) && head.DistanceSquaredTo(face) > 16f)
                    back = (head - face).Normalized();
                else if (_real.TryBoneGlobal("neck", out var neck) && head.DistanceSquaredTo(neck) > 16f)
                    back = (neck - head).Normalized();

                behind = head + back * BehindHeadPadPx;
                side = new Vector2(-back.Y, back.X);
                how = "bone";
                return side.LengthSquared() > 0.01f;
            }

            _real.UpdateShape();
            var bounds = _real.Bounds;
            if (bounds.Size.X < 8f || bounds.Size.Y < 8f)
                return false;

            // Leading edge is min X (the charge faces the soul). Behind the skull is inward, not the rump.
            behind = new Vector2(
                bounds.Position.X + bounds.Size.X * 0.16f + BehindHeadPadPx,
                bounds.Position.Y + bounds.Size.Y * 0.30f);
            how = "bounds";
            return true;
        }

        private bool TryInteriorLocal(Vector2 global, out Vector2 local)
        {
            local = global;
            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return false;

            local = interior.GetGlobalTransform().AffineInverse() * global;
            return true;
        }

        private bool StarsSettled()
        {
            if (_allOutAt < 0f)
                return false;

            if (_lastStarAt < 0f)
                return _runTime >= _allOutAt + TailAfterExitSec;

            if (!_arena.BulletField.AnyUnconsumed(bullet =>
                    bullet.TypeId == DanmakuCeremonialBeastDeathStarBullet.TypeId))
                return true;

            return _runTime >= _lastStarAt + StarHoldSec;
        }

        private bool TryBox(out Rect2 box)
        {
            box = default;
            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return false;

            box = interior.GetGlobalRect();
            return box.Size.X > 64f && box.Size.Y > 64f;
        }

        private Rect2 HeartRect()
        {
            var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
            var half = DanmakuOrangeSoulAssets.HeartSourceSize * PixelScale * 0.5f;
            return new Rect2(center - Vector2.One * half, Vector2.One * half * 2f);
        }

        private static float ChargeStartFrame(int index) =>
            index * ChargeStartGapFrames + FlashFrames;

        private static int FanIndex(int slot, int count) =>
            count == 2 ? (slot == 0 ? 5 : 6) : 4 + slot;

        private static float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        private bool Alive() =>
            !_enemy.Creature.IsDead
            && !_player.IsDead
            && GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && _real.IsValid;

        private sealed class Clone
        {
            internal Clone(int index, DanmakuCeremonialBeastRig rig)
            {
                Index = index;
                Rig = rig;
            }

            internal int Index { get; }

            internal DanmakuCeremonialBeastRig Rig { get; }

            internal float X { get; set; }

            internal float ChargeTime { get; set; }

            internal bool Charging { get; set; }

            internal bool Exited { get; set; }

            internal bool Hit { get; set; }

            internal bool StarsSpawned { get; set; }
        }
    }
}
