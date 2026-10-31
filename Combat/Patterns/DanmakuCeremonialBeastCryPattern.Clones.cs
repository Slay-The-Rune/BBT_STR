using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

// id=62 难度 1 在这个文件，对齐 tip b132155（2026-10-31 续锁）。另一半类注释写的是难度 0 的咆哮，这里不动那一套，也不做难度 2 及以上。
internal static partial class DanmakuCeremonialBeastCryPattern
{
    internal static async Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet)
    {
        CloneChargeRun.CheckLockedShape();
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null || !soul.ParticipatesInDanmaku)
            return;

        var player = FindPlayer(soul);
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        if (player == null || rig == null || !rig.IsValid)
        {
            rig?.Restore();
            CloneChargeRun.Log("跳过：没有玩家或没有鹿骨架");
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

        /// <summary>整回合冲撞次数。和假身数量相同，但是另一条锁：每次从六只里随机抽，可以重复抽到同一只。</summary>
        private const int ChargeCount = 6;

        /// <summary>每一次冲撞结束都掷这么多颗。锁死为两颗，不再按「某几次才出、两到三颗」挑。</summary>
        private const int StarsPerCharge = 2;

        /// <summary>
        /// 当次冲撞前的短闪，单位是逻辑帧（30 帧为 1 秒）。闪满就立刻撞，中间不再插扬身或一串预告。
        /// 实战可调。初值 6 帧，大约 0.2 秒。
        /// </summary>
        private const int FlashFrames = 6;

        /// <summary>
        /// 两颗星掷出之后，至少再过这么多逻辑帧，才允许下一次短闪。
        /// 上一只还在回程时，若抽到的是别的已经站好的假身，下一次不必干等它跑完。
        /// 实战可调。初值 14 帧，大约 0.47 秒，六次偏紧，但还能看清短闪、冲撞和头后两颗星。
        /// </summary>
        private const int AfterStarsReadFrames = 14;

        /// <summary>
        /// 冲出框后再回到自己原站位的速度，相对去程冲撞速度的倍率。
        /// 实战可调。大于 1 是为了回程不要把六次间隔拖松。
        /// </summary>
        private const float ReturnSpeedScale = 1.45f;

        /// <summary>
        /// 开场变白、缩半、分裂的帧数，跟 id=61 难度 3（难度 4 及以上同一套）的出场一致。
        /// 这是分身生成，不是冲撞间隔，不要拿去当短闪。
        /// </summary>
        private const int IntroWhiteFrames = 8;

        private const int IntroShrinkFrames = 22;

        private const int IntroSplitFrames = 28;

        /// <summary>跟 id=61 难度 3 的半身比例相同。判定网格乘节点缩放，半身就是半个接触范围。</summary>
        private const float CloneScale = 0.5f;

        /// <summary>
        /// 假身常驻白雾。0.22 大约是预告峰值 0.8 的四分之一，黑底上还能看见。
        /// 真身冲撞阶段保持 0，开场那一下变白会自己褪掉。
        /// </summary>
        private const float CloneRestFog = 0.22f;

        /// <summary>跟 id=61 冲撞相同：每逻辑帧 20 DR 像素。</summary>
        private const float ChargeSpeedPx = 20f * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;

        private const float ChargeAccelSec = 0.12f;

        private const float ChargeMinRamp = 0.5f;

        private const float EntryPadPx = 20f;

        private const float ExitPadPx = 12f;

        /// <summary>六只在框右缘再逐个往右错开，方便数清。实战可调，不是 id=61 右下角那一只的位置。</summary>
        private const float RestStaggerPx = 18f;

        /// <summary>从头骨再往脖子反方向多推出的屏幕像素，星从后脑勺出来。</summary>
        private const float BehindHeadPadPx = 36f;

        /// <summary>两颗星中心的间隔。只把一对星分开，不排成身后那面墙。实战可调。</summary>
        private const float HeadStarGapPx = 32f;

        private const float StarHoldSec = 3.2f;

        private const float TailAfterExitSec = 0.4f;

        private const float MaxRunSec = 32f;

        private const string ChargeSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

        private const string CrySfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";

        private readonly DanmakuArena _arena;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly Creature _player;

        private readonly DanmakuCeremonialBeastRig _real;

        private readonly int _damage;

        private readonly List<Clone> _clones = [];

        private readonly List<int> _picks = [];

        private readonly RandomNumberGenerator _rng = new();

        private float _runTime;

        private float _logicFrames;

        private float _introTime;

        private float _splitTime;

        private float _lastStarAt = -1f;

        private float _nextFlashNotBefore;

        private int _chargesStarted;

        private int _unresolvedCharges;

        private int _starsSpawned;

        private int _starSerial;

        private int _spawnTries;

        private bool _sim;

        private bool _cryPlayed;

        private bool _spawned;

        private bool _introDone;

        private bool _abort;

        private bool _loggedHead;

        private Clone? _pending;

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
            _rng.Randomize();
        }

        internal static void CheckLockedShape()
        {
            if (CloneCount != 6 || ChargeCount != 6)
                throw new InvalidOperationException("仪式兽 id=62 难度 1 要一次摆出六只假身，并且整回合正好冲撞六次。");

            if (StarsPerCharge != 2)
                throw new InvalidOperationException("仪式兽 id=62 难度 1 每次冲撞结束后，真身都要从后脑勺掷出两颗追踪星。");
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
            Log($"难度 1 锁定：六只假身，冲撞 {ChargeCount} 次，每次结束后 {StarsPerCharge} 颗星。短闪 {FlashFrames} 帧，两颗星出现后再隔至少 {AfterStarsReadFrames} 帧。回程速度是去程的 {ReturnSpeedScale:0.00} 倍，两颗星中心相距 {HeadStarGapPx:0} 像素。");

            if (!await WaitUntilReadyAsync())
            {
                Log("跳过：战斗框或身体还没准备好");
                return;
            }

            while (Alive() && _runTime < MaxRunSec && !_abort)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _runTime += dt;
                if (!TryBox(out var box))
                    break;

                if (!_introDone)
                {
                    _introTime += dt;
                    TickIntro(box, dt);
                    if (_abort || !_introDone)
                        continue;
                }

                _logicFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
                HoldTrueBody();
                var heart = HeartRect();
                foreach (var clone in _clones)
                    TickMover(clone, dt, box, heart);

                ConsiderNextFlash();
                if (FightFinished())
                    break;
            }

            Log($"结束 t={_runTime:0.00} 冲={_chargesStarted} 星={_starsSpawned} 抽取={string.Join(",", _picks)}");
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
            _real.SetFogAlpha(0f);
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

        /// <summary>
        /// 跟 id=61 难度 3 一样：先咆哮变白并缩到一半，再一次分出假身，从叠位滑到各自站位。
        /// 站位仍是框外右侧六条车道，不把六只都塞进右下角那一个偏移。
        /// 滑开的同时真身缩回原大，白雾褪尽。真身不留下常驻白雾，之后也不参加冲撞。
        /// </summary>
        private void TickIntro(Rect2 box, float dt)
        {
            if (!_cryPlayed)
            {
                _cryPlayed = true;
                _real.PlayCry();
                SfxCmd.Play(CrySfx);
                Log($"开场咆哮 t={_runTime:0.00}");
            }

            var shrinkSec = IntroShrinkFrames / DanmakuOrangeSoulGameplay.LogicFps;
            var splitSec = IntroSplitFrames / DanmakuOrangeSoulGameplay.LogicFps;
            var whiteSec = IntroWhiteFrames / DanmakuOrangeSoulGameplay.LogicFps;
            var shrinkU = Smooth(_introTime / shrinkSec);
            var whiteU = Smooth(whiteSec <= 0.0001f ? 1f : _introTime / whiteSec);
            whiteU = Mathf.Clamp(whiteU * 1.15f, 0f, 1f);

            _real.SustainAboveBox();
            _real.Place(0f, 0f);
            _real.SetGhostAlpha(1f);

            if (!_spawned)
            {
                _real.SetVisualScale(Mathf.Lerp(1f, CloneScale, shrinkU));
                _real.SetFogAlpha(whiteU);
                _real.SetTelegraphFlash(whiteU);
                _real.UpdateShape();
                if (shrinkU < 0.999f)
                    return;

                if (!TrySpawnClones(box))
                {
                    if (++_spawnTries < 8)
                        return;

                    Log($"跳过：分身只出来 {_clones.Count} 只，需要 {CloneCount}");
                    _abort = true;
                    return;
                }

                _spawned = true;
                Log($"分身={_clones.Count} 比例={CloneScale:0.00} 常驻雾={CloneRestFog:0.00}");
            }
            else
            {
                _splitTime += dt;
            }

            var splitU = Smooth(splitSec <= 0.0001f ? 1f : _splitTime / splitSec);
            var fade = 1f - splitU;
            _real.SetVisualScale(Mathf.Lerp(CloneScale, 1f, splitU));
            _real.SetFogAlpha(fade);
            _real.SetTelegraphFlash(fade);
            _real.UpdateShape();

            foreach (var clone in _clones)
            {
                var rig = clone.Rig;
                if (!rig.IsValid)
                    continue;

                rig.SustainAboveBox();
                rig.SetVisualScale(CloneScale);
                rig.SetGhostAlpha(1f);
                rig.SetFogAlpha(Mathf.Lerp(1f, CloneRestFog, splitU));
                rig.SetTelegraphFlash(fade);
                rig.Place(clone.Seat.X * splitU, clone.Seat.Y * splitU);
                rig.UpdateShape();
            }

            if (splitU < 0.999f)
                return;

            foreach (var clone in _clones)
            {
                var rig = clone.Rig;
                if (!rig.IsValid)
                    continue;

                rig.ShiftHome(clone.Seat);
                rig.Place(0f, 0f);
                rig.SetVisualScale(CloneScale);
                rig.SetGhostAlpha(1f);
                rig.SetFogAlpha(CloneRestFog);
                rig.SetTelegraphFlash(0f);
                clone.X = 0f;
            }

            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetTelegraphFlash(0f);
            _real.PlayStand();
            _introDone = true;
            Log($"开场结束 t={_runTime:0.00}");
        }

        private bool TrySpawnClones(Rect2 box)
        {
            var spawned = new List<Clone>();
            for (var i = 0; i < CloneCount; i++)
            {
                var rig = _real.SpawnPhantom(Vector2.Zero);
                if (rig == null || !rig.IsValid)
                {
                    ReleasePartial(spawned);
                    return false;
                }

                rig.SetVisualScale(CloneScale);
                rig.AttachPhantomLook();
                rig.SetGhostAlpha(1f);
                rig.SetTelegraphFlash(1f);
                rig.SetFogAlpha(1f);
                rig.Lift(BeastDrawZ);
                rig.SustainAboveBox();
                rig.Place(0f, 0f);
                rig.UpdateShape();
                var bounds = rig.Bounds;
                if (bounds.Size.X < 8f || bounds.Size.Y < 8f)
                {
                    spawned.Add(new Clone(i, rig, Vector2.Zero));
                    ReleasePartial(spawned);
                    return false;
                }

                var laneY = Mathf.Lerp(box.Position.Y, box.End.Y, (i + 0.5f) / CloneCount);
                var seat = new Vector2(
                    box.End.X + EntryPadPx + i * RestStaggerPx - bounds.Position.X,
                    laneY - bounds.GetCenter().Y);
                spawned.Add(new Clone(i, rig, seat));
            }

            _clones.AddRange(spawned);
            return _clones.Count == CloneCount;
        }

        private static void ReleasePartial(List<Clone> spawned)
        {
            foreach (var clone in spawned)
                clone.Rig.Restore();
        }

        private void HoldTrueBody()
        {
            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetGhostAlpha(1f);
            _real.SetTelegraphFlash(0f);
            _real.Place(0f, 0f);
            _real.SustainAboveBox();
        }

        private void TickMover(Clone clone, float dt, Rect2 box, Rect2 heart)
        {
            var rig = clone.Rig;
            if (!rig.IsValid)
                return;

            if (clone.Move == Move.Wait)
            {
                HoldClone(clone, 0f);
                return;
            }

            if (clone.Move == Move.Flash)
            {
                HoldClone(clone, 1f);
                if (_logicFrames + 0.001f < clone.FlashStart + FlashFrames)
                    return;

                clone.Move = Move.Out;
                clone.ChargeTime = 0f;
                rig.SetTelegraphFlash(0f);
                rig.SetFogAlpha(CloneRestFog);
                rig.PlayCharge();
                SfxCmd.Play(ChargeSfx);
                Log($"冲撞 {clone.Index} 第{_picks.Count}次 t={_runTime:0.00}");
            }

            if (clone.Move == Move.Out)
            {
                clone.ChargeTime += dt;
                var ramp = Mathf.Clamp(clone.ChargeTime / ChargeAccelSec, ChargeMinRamp, 1f);
                clone.X -= (ChargeSpeedPx * ramp + DashPushPxPerSec()) * dt;
                HoldClone(clone, 0f);
                rig.UpdateShape();
                TryHit(clone, heart);
                if (rig.Bounds.End.X < box.Position.X - ExitPadPx)
                {
                    clone.Move = Move.Back;
                    rig.PlayStand();
                    TrySpawnStars(clone);
                }

                return;
            }

            var back = ChargeSpeedPx * ReturnSpeedScale * dt;
            clone.X = Mathf.Min(0f, clone.X + back);
            HoldClone(clone, 0f);
            rig.UpdateShape();
            TryHit(clone, heart);
            if (clone.X < -0.5f)
                return;

            clone.X = 0f;
            clone.Move = Move.Wait;
            HoldClone(clone, 0f);
            if (!clone.StarsSent)
            {
                TrySpawnStars(clone);
                if (!clone.StarsSent)
                {
                    clone.StarsSent = true;
                    _unresolvedCharges = Math.Max(0, _unresolvedCharges - 1);
                    ArmNextFlashGap();
                    Log($"冲撞 {clone.Index} 结束后没有掷出星");
                }
            }
        }

        private void ConsiderNextFlash()
        {
            if (_chargesStarted >= ChargeCount || _unresolvedCharges > 0)
                return;

            if (_logicFrames + 0.001f < _nextFlashNotBefore)
                return;

            if (_pending == null)
            {
                var index = _rng.RandiRange(0, _clones.Count - 1);
                _pending = _clones[index];
                Log($"抽中假身 {_pending.Index}");
            }

            if (_pending.Move != Move.Wait)
                return;

            var clone = _pending!;
            _pending = null;
            _chargesStarted++;
            _unresolvedCharges++;
            _picks.Add(clone.Index);
            clone.Move = Move.Flash;
            clone.FlashStart = _logicFrames;
            clone.Struck = false;
            clone.StarsSent = false;
            clone.ChargeTime = 0f;
            HoldClone(clone, 1f);
            Log($"短闪 {clone.Index} 第{_chargesStarted}次");
        }

        private void HoldClone(Clone clone, float flash)
        {
            var rig = clone.Rig;
            if (!rig.IsValid)
                return;

            rig.SustainAboveBox();
            rig.SetVisualScale(CloneScale);
            rig.SetGhostAlpha(1f);
            rig.SetFogAlpha(CloneRestFog);
            rig.SetTelegraphFlash(flash);
            rig.Place(clone.X, 0f);
        }

        private void TryHit(Clone clone, Rect2 heart)
        {
            if (clone.Struck
                || DanmakuInvulnerability.IsInvulnerable(_player)
                || !clone.Rig.Overlaps(heart))
                return;

            clone.Struck = true;
            var hit = DanmakuBulletHit.TryApplyHitAsync(_player, _enemy, _damage);
            HitTask = HitTask == null ? hit : Task.WhenAll(HitTask, hit);
        }

        private void TrySpawnStars(Clone clone)
        {
            if (clone.StarsSent)
                return;

            if (!TryBehindHead(out var behind, out var side, out var how))
                return;

            var globals = new[]
            {
                behind - side * (HeadStarGapPx * 0.5f),
                behind + side * (HeadStarGapPx * 0.5f),
            };
            var locals = new Vector2[StarsPerCharge];
            for (var s = 0; s < StarsPerCharge; s++)
            {
                if (!TryInteriorLocal(globals[s], out locals[s]))
                    return;
            }

            var field = _arena.BulletField;
            var spawned = 0;
            for (var s = 0; s < StarsPerCharge; s++)
            {
                // 单颗星的贴图、青色加法色、边长和 75% 判定都在死亡星弹体上，这里不排十二颗的墙。
                var bullet = DanmakuCeremonialBeastDeathStarBullet.CreateImmediateSeek(
                    locals[s],
                    _starSerial++,
                    PixelScale,
                    _damage);
                if (field.Spawn(bullet, _enemy) != null)
                    spawned++;
            }

            clone.StarsSent = true;
            _unresolvedCharges = Math.Max(0, _unresolvedCharges - 1);
            ArmNextFlashGap();
            if (spawned <= 0)
            {
                Log($"冲撞 {clone.Index} 结束后星没有生成");
                return;
            }

            _starsSpawned += spawned;
            _lastStarAt = _runTime;
            if (!_loggedHead)
            {
                _loggedHead = true;
                Log($"头后星来源 {how} 位置=({behind.X:0.0},{behind.Y:0.0})");
            }

            if (spawned != StarsPerCharge)
            {
                Log($"冲撞 {clone.Index} 结束后星不够：{spawned}/{StarsPerCharge}");
                return;
            }

            Log($"冲撞 {clone.Index} 结束后掷出 {spawned} 颗星");
        }

        private void ArmNextFlashGap()
        {
            var at = _logicFrames + AfterStarsReadFrames;
            if (at > _nextFlashNotBefore)
                _nextFlashNotBefore = at;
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

            // 鹿朝左冲，头在包围盒左侧。后脑勺往身体里面退，不退到臀部。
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

        private bool FightFinished()
        {
            if (!_introDone || _chargesStarted < ChargeCount || _unresolvedCharges > 0)
                return false;

            foreach (var clone in _clones)
            {
                if (clone.Move != Move.Wait)
                    return false;
            }

            if (_lastStarAt < 0f)
                return _runTime >= TailAfterExitSec;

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

        private static float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        private static float Smooth(float u)
        {
            u = Mathf.Clamp(u, 0f, 1f);
            return u * u * (3f - 2f * u);
        }

        private bool Alive() =>
            !_enemy.Creature.IsDead
            && !_player.IsDead
            && GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && _real.IsValid;

        private enum Move
        {
            Wait,
            Flash,
            Out,
            Back,
        }

        private sealed class Clone
        {
            internal Clone(int index, DanmakuCeremonialBeastRig rig, Vector2 seat)
            {
                Index = index;
                Rig = rig;
                Seat = seat;
            }

            internal int Index { get; }

            internal DanmakuCeremonialBeastRig Rig { get; }

            internal Vector2 Seat { get; }

            internal float X { get; set; }

            internal float ChargeTime { get; set; }

            internal float FlashStart { get; set; }

            internal Move Move { get; set; }

            internal bool Struck { get; set; }

            internal bool StarsSent { get; set; }
        }
    }
}
