using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuCeremonialBeastPlowPattern
{
    /// <summary>
    /// 假身驻场半透明：靠 CanvasItem.Modulate alpha，不再叠 rest fog / 白雾着色器。
    /// 预告闪白仍画一只白色剪影，闪峰值可到 1；8 帧淡回休息值。
    /// </summary>
    private const float PhantomRestAlpha = 0.48f;

    private const float PhantomScale = 0.5f;
    private static readonly Vector2 PhantomOffsetFrac = new(0.70f, 0.42f);

    // 咆哮分身的开场由 62,1 独立使用。
    private const int IntroWhiteFrames = 8;
    private const int IntroShrinkFrames = 22;
    private const int IntroSplitFrames = 28;

    private const int PlowShrinkFrames = 9;
    private const int PlowSplitFrames = 10;
    private const int PlowFlashFrames = 8;
    private const int PlowWindupFrames = 10;
    private const int PlowRepelFrames = 6;
    private const int PlowReturnFrames = 6;
    private const int PlowFailBounceFrames = 5;

    private const string CrySfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";
    private const float PhantomMaxRunSec = 48f;

    // true 表示分身出手。每次只预告这一拍的冲锋者。
    private static readonly bool[] PlowSoloSequence = [false, false, false];
    private static readonly bool[] PlowCloneSequence = [false, true, false, true];
    private static readonly bool[] PlowStarSequence = [false, true, false, false, true];

    /// <summary>原作弹回 <c>hspeed = 18 + random(1.5)</c>，单位是 DR 像素 / 逻辑帧，朝入场一侧（往右）。</summary>
    private const float ChainBounceHSpeedDr = 18f;

    private const float ChainBounceHSpeedRandomDr = 1.5f;

    /// <summary>原作这下把 <c>friction</c> 设成 0.65，否则 18 的横速停不下来。</summary>
    private const float ChainBounceFrictionDr = 0.65f;

    /// <summary>
    /// 拼刀成功后的小段击退，DR 像素，往入场一侧（往右）。
    /// 不越过开场原位，右边也不再多出框。击退停住之后再缓回开场站位，下一次起手从原位开始。
    /// </summary>
    private const float ChainRepelDr = 80f;

    private const int ChainRepelFrames = 8;

    /// <summary>已经在开场站位上（屏幕像素）。不用再缓一次。</summary>
    private const float ChainHomeEpsilonPx = 0.75f;

    /// <summary>
    /// 拼刀失败时灵魂往左击退，橙魂节点像素（和 40px 的心贴图同一套，不乘 <see cref="PixelScale"/>，也不是 DR 像素）。
    /// 出去 6 帧、回来 12 帧，缓动照原作心被撞开的那一下。
    /// </summary>
    private const float ChainSoulKnockbackPx = 28f;

    private const int ChainSoulKickOutFrames = 6;

    private const int ChainSoulKickBackFrames = 12;

    /// <summary>floweryjarona 冲撞时每逻辑帧 <c>y = lerp(y, 目标, 0.4)</c>。</summary>
    private const float ChainTrackLerp = 0.4f;

    /// <summary>没拼上扣的血。进阶 <c>DeadlyEnemies</c> 用后面那个数。d=0 / d=1 仍走横冲直撞原来的伤害。</summary>
    private const int ChainFailDamageBase = 18;

    private const int ChainFailDamageAscension = 20;

    private static float ChainFrameSec(int frames) => frames / DrFps;

    private static int ChainFailDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, ChainFailDamageAscension, ChainFailDamageBase);

    /// <summary>
    /// 框出现之前先抬高鹿的图层。分身在开框后的咆哮演出里出现。
    /// </summary>
    internal static void PreliftBeast(MonsterModel enemy, int difficulty)
    {
        _ = difficulty;
        DanmakuCeremonialBeastRig.Prelift(enemy, BeastZ);
    }

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunPhantomAsync(enemy, PlowSoloSequence, Math.Max(1, damagePerBullet));

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet) =>
        RunPhantomAsync(enemy, PlowCloneSequence, ChainFailDamage);

    internal static Task RunDifficulty3Async(MonsterModel enemy, int damagePerBullet) =>
        RunPhantomAsync(enemy, PlowStarSequence, ChainFailDamage, starDamage: Math.Max(1, damagePerBullet));

    private static Task RunPhantomAsync(
        MonsterModel enemy, bool[] sequence, int failDamage, int starDamage = 0, bool cryClones = false) =>
        RunWithRigAsync(enemy, "phantom skip", (session, player) =>
            new PhantomRun(session, enemy, player, sequence, failDamage, starDamage, cryClones).RunAsync());

    private sealed partial class PhantomRun
    {
        private enum Phase
        {
            Intro,
            Telegraph,
            Windup,
            Charge,
            Hitstop,
            Repel,
            Recover,
            Return,
            Tail,
            Done,
        }

        private readonly DanmakuArena _arena;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly Creature _player;

        private readonly DanmakuCeremonialBeastRig _real;

        private readonly DanmakuCeremonialBeastPlowSession _session;

        private DanmakuCeremonialBeastRig? _phantom;

        private readonly int _failDamage;
        private readonly int _starDamage;
        private readonly bool[] _sequence;
        private readonly RandomNumberGenerator _rng = new();

        private DanmakuCeremonialBeastRig _motion;

        private Phase _phase = Phase.Telegraph;

        private float _time;

        private float _runTime;

        private float _phaseTime;

        private float _x;

        private float _y;

        private float _prevX;

        private int _chargeIndex;

        private float _bounceDr;

        private float _bounceDebt;

        private float _repelFrom;

        private float _repelTo;

        private float _returnFromX;

        private float _returnFromY;

        private int _hitstopFrames;

        private bool _strong;

        private bool _failBrakePlayed;

        private bool _spineFrozen;

        private bool _chargePaceFast;

        private bool _cryStarted;
        private bool _introSplitSpawned;
        private Vector2 _introSplitSep;
        private float _introSplitAt;

        private Vector2 _jitter;

        private float _jitterClock;

        private float _kickTime = -1f;

        internal PhantomRun(
            DanmakuCeremonialBeastPlowSession session, MonsterModel enemy, Creature player,
            bool[] sequence, int failDamage, int starDamage, bool cryClones)
        {
            _session = session;
            _arena = session.Arena;
            _soul = session.Soul;
            _enemy = enemy;
            _player = player;
            _real = session.Rig;
            _motion = _real;
            _failDamage = failDamage;
            _starDamage = starDamage;
            _cryClones = cryClones;
            _sequence = sequence;
            _rng.Randomize();
            _phase = cryClones || Array.IndexOf(sequence, true) >= 0 ? Phase.Intro : Phase.Telegraph;
        }

        private void SetMotionChargePace(bool fast)
        {
            if (fast)
            {
                _chargePaceFast = true;
                _session.SetSpineTimeScale(_motion, (float)OriginalWindupFrames / PlowWindupFrames);
                return;
            }

            if (!_chargePaceFast)
                return;

            _chargePaceFast = false;
            _session.SetSpineTimeScale(_motion, 1f);
        }

        internal async Task RunAsync()
        {
            _session.BeginSimulation();
            EnsureOrangeFrame(_soul);
            _real.Lift(_cryClones ? DanmakuCeremonialBeastCryPattern.BeastDrawZ : BeastZ);
            // 开场全身：咆哮变白缩半后再分裂假身，不提前半身。
            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetTelegraphFlash(0f);
            _real.SetGhostAlpha(1f);
            // 缩小时保持灵魂默认高度：先对齐 Y，避免缩完再 AlignPair 瞬移上去。
            AlignRealToSoulHeight();
            PlaceAll();
            Log($"plow start charges={_sequence.Length} cry={_cryClones} starDamage={_starDamage}");
            await LoopAsync();
        }

        private async Task LoopAsync()
        {
            while (_phase != Phase.Done)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _runTime += dt;
                if (!IsAlive() || _runTime > PhantomMaxRunSec)
                {
                    Log($"phantom stop phase={_phase} alive={IsAlive()} t={_runTime:0.00}");
                    return;
                }

                if (_phase != Phase.Hitstop)
                {
                    _time += dt;
                    TickSoulKick(dt);
                }

                var heart = HeartRect();
                switch (_phase)
                {
                    case Phase.Intro:
                        TickIntro();
                        break;
                    case Phase.Telegraph:
                        TickTelegraph();
                        break;
                    case Phase.Windup:
                        TickWindup(dt);
                        break;
                    case Phase.Charge:
                        TickCharge(dt, heart);
                        break;
                    case Phase.Hitstop:
                        TickHitstop(dt);
                        break;
                    case Phase.Repel:
                        TickRepel(dt);
                        break;
                    case Phase.Recover:
                        TickRecover(dt);
                        break;
                    case Phase.Return:
                        TickReturn(dt);
                        break;
                    case Phase.Tail:
                        TickPlowTail();
                        break;
                }

                if (_phase != Phase.Intro)
                    PlaceAll();
                _session.HitFx.Tick(dt);
            }
        }

        private void TickIntro()
        {
            if (_cryClones)
            {
                TickCryIntro();
                return;
            }

            if (!_cryStarted)
            {
                _cryStarted = true;
                _real.PlayCry();
                SfxCmd.Play(CrySfx);
            }

            if (!_introSplitSpawned)
            {
                var shrink = Smooth01(_time / ChainFrameSec(PlowShrinkFrames));
                _real.SetVisualScale(Mathf.Lerp(1f, PhantomScale, shrink));
                AlignRealToSoulHeight();
                if (shrink < 1f)
                    return;

                var spawned = _real.EnsureHalfPhantom(Vector2.Zero, PhantomScale, 0f);
                if (spawned == null || !spawned.IsValid)
                    return;

                _introSplitSpawned = true;
                _introSplitAt = _time;
                _phantom = spawned;
                spawned.Lift(BeastZ);
                spawned.SetGhostAlpha(0f);
                _introSplitSep = _real.Bounds.Size * PhantomOffsetFrac;
                Log($"plow clone summoned t={_runTime:0.00}");
            }

            var clone = _phantom!;
            var split = Smooth01((_time - _introSplitAt) / ChainFrameSec(PlowSplitFrames));
            var offset = _introSplitSep * split;
            clone.Place(offset.X, offset.Y);
            clone.SetGhostAlpha(PhantomRestAlpha * split);
            clone.UpdateShape();
            if (split < 1f)
                return;

            clone.ShiftHome(_introSplitSep);
            clone.Place(0f, 0f);
            clone.UpdateShape();
            _phase = Phase.Telegraph;
        }

        private void TickTelegraph()
        {
            if (_cryClones)
            {
                TickCryTelegraph();
                return;
            }

            _motion = _sequence[_chargeIndex] && _phantom is { IsValid: true } ? _phantom : _real;
            _failBrakePlayed = false;
            _motion.PlayCharge();
            SfxCmd.Play(PlowSfx);
            PlayFlashBell();
            SetMotionChargePace(true);
            SetPlowFlash(1f);
            _phase = Phase.Windup;
            _phaseTime = 0f;
            Log($"plow flash {_chargeIndex + 1}/{_sequence.Length} body={BodyName(_motion)} t={_runTime:0.00}");
        }

        private void TickWindup(float dt)
        {
            _phaseTime += dt;
            SetPlowFlash(1f - Mathf.Clamp(_phaseTime / ChainFrameSec(PlowFlashFrames), 0f, 1f));
            if (_phaseTime < ChainFrameSec(PlowWindupFrames))
                return;

            SetMotionChargePace(false);
            _phase = Phase.Charge;
            _phaseTime = 0f;
            _prevX = _x;
            Log($"plow charge {_chargeIndex + 1}/{_sequence.Length} body={BodyName(_motion)} t={_runTime:0.00}");
        }

        private void SetPlowFlash(float weight)
        {
            _motion.SetTelegraphFlash(weight);
            if (ReferenceEquals(_motion, _phantom))
                _motion.SetGhostAlpha(Mathf.Lerp(PhantomRestAlpha, 1f, weight));
            else
                _motion.SetFogAlpha(weight * 0.8f);
        }

        private void TickCharge(float dt, Rect2 heart)
        {
            if (_cryClones)
            {
                TickCryCharge(dt, heart);
                return;
            }

            _prevX = _x;
            _x -= (ChargeSpeedPx + DashPushPxPerSec()) * dt;
            TrackY(dt, heart);
            PlaceAll();
            if (TryHit(heart))
                return;

            if (!CrossedSoul(heart))
                return;

            var overflow = heart.End.X - LeadX(heart);
            if (overflow > 0f)
                _x += overflow;

            PlaceAll();
            SpawnPlowStars();
            ResolveContact(heart);
        }

        private bool CrossedSoul(Rect2 heart)
        {
            if (_motion.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead))
                return bandLead <= heart.End.X;

            return _motion.Bounds.End.X < heart.Position.X;
        }

        private void TickHitstop(float dt)
        {
            _jitterClock += dt;
            if (_jitterClock >= 1f / DanmakuOrangeSoulGameplay.LogicFps)
            {
                _jitterClock = 0f;
                _jitter = new Vector2(
                    _rng.RandfRange(-HitstopJitterPx, HitstopJitterPx),
                    _rng.RandfRange(-HitstopJitterPx, HitstopJitterPx));
            }

            _phaseTime += dt;
            if (_phaseTime < _hitstopFrames / DanmakuOrangeSoulGameplay.LogicFps)
                return;

            _jitter = Vector2.Zero;
            _session.SetHitstop(false);
            ThawSpine();
            DanmakuOrangeSoulSounds.PlayCue("snd_punchheavythunder", 1f, 1.2f);
            if (_strong)
                DanmakuOrangeSoulSounds.PlayCue("snd_parry_fast_nodelay", 1f, 1f);

            SfxCmd.Play(PlowEndSfx);
            EnterRepel();
        }

        private void TickRepel(float dt)
        {
            _phaseTime += dt;
            var duration = ChainFrameSec(_cryClones ? ChainRepelFrames : PlowRepelFrames);
            _x = Mathf.Lerp(_repelFrom, _repelTo, EaseOutCubic(_phaseTime / duration));
            if (_phaseTime >= duration)
                BeginReturnHome();
        }

        private void TickRecover(float dt)
        {
            _phaseTime += dt;
            IntegrateBounce(dt);
            if (_phaseTime >= ChainFrameSec(PlowFailBounceFrames) || _bounceDr <= 0f)
                BeginReturnHome();
        }

        private void TickReturn(float dt)
        {
            if (_cryClones)
                TickCryReturnStars();

            if (_cryHold)
            {
                if (CryHoldDone())
                {
                    _phase = Phase.Done;
                    Log($"cry done t={_time:0.00} charges={_cryCharges}");
                }
                return;
            }

            _phaseTime += dt;
            var homeSec = ChainFrameSec(_cryClones ? CryReturnFrames : PlowReturnFrames);
            var u = EaseInOutCubic(_phaseTime / homeSec);
            _x = Mathf.Lerp(_returnFromX, 0f, u);
            _y = Mathf.Lerp(_returnFromY, 0f, u);
            if (_phaseTime >= homeSec)
                FinishReturn();
        }

        private void TickPlowTail()
        {
            if (_session.HasStars)
                return;

            _phase = Phase.Done;
            Log($"plow done t={_runTime:0.00} charges={_chargeIndex}");
        }

        private void SpawnPlowStars()
        {
            if (_starDamage <= 0 || !ReferenceEquals(_motion, _phantom)
                || !TryBehindLocal(_motion, out var origin))
                return;

            var lobeHeight = Mathf.Min(_arena.BulletCoordinateBounds.Size.Y * 0.30f, 110f);
            var spawned = 0;
            for (var i = 0; i < DanmakuCeremonialBeastHeartPath.BurstCount; i++)
            {
                var serial = _chargeIndex * DanmakuCeremonialBeastHeartPath.BurstCount + i;
                var bullet = DanmakuCeremonialBeastDeathStarBullet.CreateHeartBurst(
                    origin, lobeHeight, i, serial, PixelScale, _starDamage);
                if (_session.SpawnStar(bullet, "beast.plow.heart-star", (uint)serial))
                    spawned++;
            }
            Log($"plow heart stars beat={_chargeIndex + 1} count={spawned} x={origin.X:0.0} y={origin.Y:0.0} t={_runTime:0.00}");
        }

        private bool TryBehindLocal(DanmakuCeremonialBeastRig rig, out Vector2 behindLocal)
        {
            behindLocal = default;
            var bounds = rig.Bounds;
            if (bounds.Size.X < 1f || bounds.Size.Y < 1f)
                return false;

            var rearGlobal = new Vector2(bounds.End.X, bounds.GetCenter().Y);
            var interior = _arena.Interior;
            if (GodotObject.IsInstanceValid(interior))
                behindLocal = interior.GetGlobalTransform().AffineInverse() * rearGlobal;
            else
                behindLocal = rearGlobal;

            behindLocal += new Vector2(
                DanmakuCeremonialBeastDeathStarBullet.EmergeBehindDeerDr * PixelScale,
                0f);
            return true;
        }

        private void EnterRepel()
        {
            _repelFrom = _x;
            _repelTo = RepelDestination(_x);
            _phase = Phase.Repel;
            _phaseTime = 0f;
            Log($"phantom repel {_repelFrom:0.0}->{_repelTo:0.0}");
        }

        private void BeginReturnHome()
        {
            _bounceDr = 0f;
            _bounceDebt = 0f;
            if (Mathf.Abs(_x) <= ChainHomeEpsilonPx && Mathf.Abs(_y) <= ChainHomeEpsilonPx)
            {
                FinishReturn();
                return;
            }

            _returnFromX = _x;
            _returnFromY = _y;
            _phase = Phase.Return;
            _phaseTime = 0f;
        }

        private void FinishReturn()
        {
            _x = 0f;
            _y = 0f;
            if (_cryClones)
            {
                FinishCryCharge();
                return;
            }

            _motion.PlayStand();
            _phase = _chargeIndex >= _sequence.Length ? Phase.Tail : Phase.Telegraph;
        }

        private bool TryHit(Rect2 heart)
        {
            var step = _prevX - _x;
            var swept = step > 0f ? new Rect2(heart.Position, heart.Size + new Vector2(step, 0f)) : heart;
            if (_motion.Overlaps(swept))
            {
                var back = FirstContactBackoff(heart, step);
                _x += back;
                PlaceAll();
                SpawnPlowStars();
                ResolveContact(heart);
                return true;
            }

            var idle = FirstIdleOverlap(heart);
            if (idle == null)
                return false;

            SpawnPlowStars();
            var aborted = _motion;
            _x = 0f;
            _y = 0f;
            _motion = idle;
            aborted.PlayStand();
            PlaceAll();
            Log($"phantom clash idle body={BodyName(idle)} aborted={BodyName(aborted)}");
            ResolveContact(heart);
            return true;
        }

        private void ResolveContact(Rect2 heart)
        {
            var dashing = DanmakuOrangeSoulGameplay.IsDashing;
            var push = DanmakuOrangeSoulGameplay.DashPushDr;
            DanmakuOrangeSoulGameplay.InterruptCharge();
            _chargeIndex++;
            var lead = LeadX(heart);
            var center = heart.GetCenter();
            var point = new Vector2((lead + 20f * PixelScale + center.X) * 0.5f, center.Y);
            Log($"phantom hit {_chargeIndex}/{_sequence.Length} body={BodyName(_motion)} dashing={dashing} push={push:0.0}dr t={_time:0.00}");
            if (dashing)
                BeginParry(point, push);
            else
                BeginFail();
        }

        private void BeginParry(Vector2 point, float pushDr)
        {
            _strong = pushDr > StrongDashDr;
            _failBrakePlayed = false;
            DanmakuTensionPoints.AddPercent(ParryTpPercent, _soul.BoundPlayerNetId);
            _motion.PlayHurt();
            FreezeSpine();
            DanmakuOrangeSoulSounds.PlayCue("snd_swing", 1f, 1f);
            if (NCombatRoom.Instance is { } room)
                _session.HitFx.Play(room, point, _strong, FxZ);

            NGame.Instance?.ScreenShake(_strong ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
            _hitstopFrames = _strong ? StrongHitstopFrames : HitstopFrames;
            _jitterClock = 0f;
            _jitter = Vector2.Zero;
            _session.SetHitstop(true);
            _phase = Phase.Hitstop;
            _phaseTime = 0f;
            Log($"phantom parry strong={_strong} tp=+{ParryTpPercent:0}%");
        }

        private void BeginFail()
        {
            _bounceDr = ChainBounceHSpeedDr + _rng.Randf() * ChainBounceHSpeedRandomDr;
            _bounceDebt = 0f;
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            DanmakuOrangeSoulSounds.PlayCue("snd_punchmed", 1f, 0.75f);
            PlayFailBrake();
            _session.QueueContact(_player, _failDamage, "beast.phantom.contact", (uint)_chargeIndex);
            BeginSoulKick();
            _phase = Phase.Recover;
            _phaseTime = 0f;
            Log($"phantom fail hspeed={_bounceDr:0.00} damage={_failDamage}");
        }

        private void PlayFailBrake()
        {
            if (_failBrakePlayed)
                return;

            _failBrakePlayed = true;
            _motion.PlayEndCharge();
        }

        private void IntegrateBounce(float dt)
        {
            if (_bounceDr <= 0f)
                return;

            _bounceDebt += dt * DrFps;
            var guard = 0;
            while (_bounceDebt >= 1f && _bounceDr > 0f && guard++ < 8)
            {
                _bounceDebt -= 1f;
                _x += _bounceDr * PixelScale;
                _bounceDr = Mathf.Max(0f, _bounceDr - ChainBounceFrictionDr);
                if (_x > 0f)
                {
                    _x = 0f;
                    _bounceDr = 0f;
                    _bounceDebt = 0f;
                }
            }
        }

        private float RepelDestination(float fromX)
        {
            var desired = Mathf.Min(0f, fromX + ChainRepelDr * PixelScale);
            var boxRight = _arena.Node.GetGlobalRect().End.X;
            _motion.Place(desired, _y);
            _motion.UpdateShape();
            var overflow = _motion.Bounds.End.X - boxRight;
            if (overflow > 0f)
                desired = Mathf.Max(fromX, desired - overflow);

            return desired;
        }

        private void TrackY(float dt, Rect2 heart)
        {
            _motion.Place(_x, _y);
            _motion.UpdateShape();
            if (_motion.Bounds.Size.Y < 1f)
                return;

            var error = heart.GetCenter().Y - _motion.Bounds.GetCenter().Y;
            if (Mathf.Abs(error) < 0.01f)
                return;

            var frames = dt * DrFps;
            var gain = 1f - Mathf.Pow(1f - ChainTrackLerp, frames);
            _y += error * gain;
        }

        private void BeginSoulKick()
        {
            _kickTime = 0f;
            _session.SetHitShiftX(0f);
        }

        private void TickSoulKick(float dt)
        {
            if (_kickTime < 0f)
                return;

            _kickTime += dt;
            var outSec = ChainFrameSec(ChainSoulKickOutFrames);
            var backSec = ChainFrameSec(ChainSoulKickBackFrames);
            float x;
            if (_kickTime < outSec)
            {
                x = -ChainSoulKnockbackPx * EaseOutCubic(_kickTime / outSec);
            }
            else if (_kickTime < outSec + backSec)
            {
                var u = (_kickTime - outSec) / backSec;
                u = Mathf.Clamp(u, 0f, 1f);
                x = Mathf.Lerp(-ChainSoulKnockbackPx, 0f, u * u * u);
            }
            else
            {
                _kickTime = -1f;
                x = 0f;
            }

            _session.SetHitShiftX(x);
        }

        private void AlignRealToSoulHeight()
        {
            if (!_real.IsValid)
                return;

            _real.Place(0f, 0f);
            _real.UpdateShape();
            if (_real.Bounds.Size.Y < 8f)
                return;

            var dy = HeartRect().GetCenter().Y - _real.Bounds.GetCenter().Y;
            if (Mathf.Abs(dy) < 0.5f)
                return;

            _real.ShiftHome(new Vector2(0f, dy));
            _real.UpdateShape();
        }

        /// <summary>First idle body that overlaps the soul (clash interrupt).</summary>
        private DanmakuCeremonialBeastRig? FirstIdleOverlap(Rect2 heart)
        {
            foreach (var rig in AllBodies())
            {
                if (rig == null || !rig.IsValid || ReferenceEquals(rig, _motion))
                    continue;
                if (rig.Overlaps(heart))
                    return rig;
            }

            return null;
        }

        private System.Collections.Generic.IEnumerable<DanmakuCeremonialBeastRig?> AllBodies()
        {
            yield return _real;
            if (_cryClones)
            {
                foreach (var phantom in _cry)
                    yield return phantom;
                yield break;
            }

            yield return _phantom;
        }

        private void PlaceAll()
        {
            if (!_motion.IsValid)
                return;

            if (_cryClones && _phase != Phase.Intro)
                MaintainCryLooks();

            var jitter = _phase == Phase.Hitstop ? _jitter : Vector2.Zero;
            _motion.Place(_x, _y, jitter);
            _motion.UpdateShape();
            foreach (var rig in AllBodies())
            {
                if (rig == null || !rig.IsValid || ReferenceEquals(rig, _motion))
                    continue;
                rig.Place(0f, 0f);
                rig.UpdateShape();
            }
        }

        private float FirstContactBackoff(Rect2 heart, float step)
        {
            if (step <= 0f)
                return 0f;

            const int samples = 16;
            var free = step;
            var hit = -1f;
            for (var k = 0; k <= samples; k++)
            {
                var d = step * (1f - k / (float)samples);
                if (OverlapsAtBackoff(heart, d))
                {
                    hit = d;
                    break;
                }

                free = d;
            }

            if (hit < 0f)
                return 0f;

            for (var i = 0; i < 8 && free - hit > 0.25f; i++)
            {
                var mid = (free + hit) * 0.5f;
                if (OverlapsAtBackoff(heart, mid))
                    hit = mid;
                else
                    free = mid;
            }

            return hit;
        }

        private bool OverlapsAtBackoff(Rect2 heart, float backoff) =>
            _motion.Overlaps(new Rect2(heart.Position - new Vector2(backoff, 0f), heart.Size));

        private float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        private float LeadX(Rect2 heart) =>
            _motion.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead)
                ? bandLead
                : _motion.Bounds.Position.X;

        private Rect2 HeartRect()
        {
            var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
            return new Rect2(center - Vector2.One * HeartHalfPx, Vector2.One * HeartHalfPx * 2f);
        }

        private void FreezeSpine()
        {
            _session.SetSpineTimeScale(_motion, 0f);
            _spineFrozen = true;
        }

        private void ThawSpine()
        {
            if (!_spineFrozen)
                return;

            _session.SetSpineTimeScale(_motion, 1f);
            _spineFrozen = false;
        }

        private bool IsAlive() =>
            !_enemy.Creature.IsDead
            && !_player.IsDead
            && GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && _real.IsValid
            && (_phantom == null || _phantom.IsValid)
            && (!_cryClones || CryRosterAlive());

        private string BodyName(DanmakuCeremonialBeastRig rig)
        {
            if (_phantom != null && ReferenceEquals(rig, _phantom))
                return "phantomA";
            return "real";
        }
    }
}
