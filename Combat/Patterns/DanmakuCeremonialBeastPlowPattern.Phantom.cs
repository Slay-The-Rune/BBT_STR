using Godot;
using MegaCrit.Sts2.Core.Commands;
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
    /// 分身常驻白雾，只是晕眩特效旁边的第二层提示。真身休息时是 0。
    /// 预告另外画一只白色剪影，峰值盖过这层雾；雾本身拉到 1，8 帧淡回休息值。
    /// 0.22 远低于剪影的实心白，两下交替时才分得清。
    /// </summary>
    private const float PhantomRestFog = 0.22f;

    private const float PhantomTelegraphFog = 1f;

    private const float PhantomScale = 0.5f;

    /// <summary>
    /// 假身相对真身，按缩到一半之后的包围盒：往右 0.70、往下 0.42。
    /// 大约叠住真身右下角一截，仍是两只；装不进内底时再把这个间距缩小。
    /// 不要用缩之前的整只鹿去量。
    /// </summary>
    private static readonly Vector2 PhantomOffsetFrac = new(0.70f, 0.42f);

    /// <summary>和 <c>d=2</c> 一样，第一闪之前先等一个短拍。不要改 <c>d=2</c> 那张表。</summary>
    private const int PhantomLeadFrames = 10;

    private const int PhantomFadeFrames = 8;

    /// <summary>第五闪淡完之后再隔的长拍，从淡完那一帧算，不是从闪白起点算。</summary>
    private const int PhantomAfterFlashFrames = 15;

    private const int PhantomChargeCount = 5;

    private const float PhantomMaxRunSec = 48f;

    /// <summary>真、假、真、真、假。true 是分身，不是假动作。</summary>
    private static readonly bool[] PhantomSequence = [false, true, false, false, true];

    /// <summary>
    /// 相邻两次闪白、以及前四次接触到下一次接触的间隔：10,10,15,10。
    /// 名字里最后那个短拍是第五闪自己的一拍，不排进这张表。
    /// 起点：10,20,30,45,55。淡完是 63。第一次位移是 78。
    /// </summary>
    private static readonly int[] PhantomBetweenFrames = [10, 10, 15, 10];

    /// <summary>第 <paramref name="index"/> 下闪白的起点（秒）。第 0 下在一个短拍之后。</summary>
    private static float PhantomFlashOnset(int index)
    {
        var frames = PhantomLeadFrames;
        for (var i = 0; i < index; i++)
            frames += PhantomBetweenFrames[i];

        return ChainFrameSec(frames);
    }

    private static float PhantomFlashEndSec =>
        PhantomFlashOnset(PhantomChargeCount - 1) + ChainFrameSec(PhantomFadeFrames);

    private static float PhantomFirstMoveSec =>
        PhantomFlashEndSec + ChainFrameSec(PhantomAfterFlashFrames);

    /// <summary>框出现之前抬鹿。<c>d=3</c> 同时缩成一半并放出分身，免得开场先看见全身。</summary>
    internal static void PreliftBeast(MonsterModel enemy, int difficulty)
    {
        DanmakuCeremonialBeastRig.Prelift(enemy, BeastZ);
        if (difficulty >= 3)
            DanmakuCeremonialBeastRig.PrepareHalfPhantom(enemy, PhantomOffsetFrac, PhantomScale, PhantomRestFog);
    }

    internal static Task RunDifficulty3Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunPhantomAsync(enemy);
    }

    private static async Task RunPhantomAsync(MonsterModel enemy)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null || !soul.ParticipatesInDanmaku)
            return;

        var player = FindPlayerCreature(soul);
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        if (player == null || rig == null)
        {
            rig?.Restore();
            Log($"phantom skip: player={player != null} rig={rig != null}");
            await DanmakuFrameWait.WaitSecondsAsync(0.5f);
            return;
        }

        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var phantom = rig.EnsureHalfPhantom(PhantomOffsetFrac, PhantomScale, PhantomRestFog);
            var run = new PhantomRun(arena, soul, enemy, player, rig, phantom, ChainFailDamage);
            await run.RunAsync();
        }
        finally
        {
            rig.Restore();
        }
    }

    /// <summary>
    /// <c>d=3</c> 五连撞。开场框、黑滤镜、灰条都是进弹幕阶段时铺好的，这里不重做，也不放慢、不提示 Z。
    /// 只闪即将冲的那一只，铃在闪白刚亮时响。第五闪淡完再等 15 帧才开始第一次位移；
    /// 这 15 帧的最后 <see cref="ChargeWindupFrames"/> 帧是缩短后的扬身（Spine 加速），后面几下也一样。
    /// 接触间隔沿用 <c>d=2</c> 的算法，节拍是 10,10,15,10。撞到任何一只都算。
    /// </summary>
    private sealed class PhantomRun
    {
        private enum Phase
        {
            Telegraph,
            Windup,
            Charge,
            Hitstop,
            Repel,
            Recover,
            Return,
            Done,
        }

        private readonly DanmakuArena _arena;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly Creature _player;

        private readonly DanmakuCeremonialBeastRig _real;

        private readonly DanmakuCeremonialBeastRig? _phantom;

        private readonly int _failDamage;

        private readonly DanmakuCeremonialBeastHitFx _hitFx = new();

        private readonly RandomNumberGenerator _rng = new();

        private readonly List<Task> _hits = [];

        private readonly float _flashEnd;

        private readonly float _firstMoveAt;

        private DanmakuCeremonialBeastRig _motion;

        private Phase _phase = Phase.Telegraph;

        private float _time;

        private float _runTime;

        private float _phaseTime;

        private float _x;

        private float _y;

        private float _prevX;

        private int _chargeIndex;

        private bool _contactScheduled;

        private float _nextContactAt;

        private float _moveAt;

        private float _windupStartedAt;

        private float _failGate = -1f;

        private float _bounceDr;

        private float _bounceDebt;

        private float _repelFrom;

        private float _repelTo;

        private float _returnFromX;

        private float _returnFromY;

        private int _hitstopFrames;

        private bool _strong;

        private bool _returnThenWindup;

        private bool _failBrakePlayed;

        private int _flashBellsPlayed;

        private bool _spineFrozen;

        private bool _chargePaceFast;

        private bool _seatLogged;

        private bool _seatReady;

        private Rect2 _seatInterior;

        private Vector2 _jitter;

        private float _jitterClock;

        private float _kickTime = -1f;

        internal PhantomRun(
            DanmakuArena arena,
            DanmakuSoul soul,
            MonsterModel enemy,
            Creature player,
            DanmakuCeremonialBeastRig real,
            DanmakuCeremonialBeastRig? phantom,
            int failDamage)
        {
            _arena = arena;
            _soul = soul;
            _enemy = enemy;
            _player = player;
            _real = real;
            _phantom = phantom != null && phantom.IsValid ? phantom : null;
            _failDamage = failDamage;
            _motion = real;
            _rng.Randomize();
            _flashEnd = PhantomFlashEndSec;
            _firstMoveAt = PhantomFirstMoveSec;
        }

        internal async Task RunAsync()
        {
            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            try
            {
                EnsureOrangeFrame();
                _real.Lift(BeastZ);
                _phantom?.Lift(BeastZ);
                _real.SetVisualScale(PhantomScale);
                _phantom?.SetVisualScale(PhantomScale);
                _phantom?.SetFogAlpha(PhantomRestFog);
                _real.SetFogAlpha(0f);
                _phantom?.AttachPhantomLook();
                TrySeat(force: false);
                PlaceAll();
                Log($"phantom start failDamage={_failDamage} restFog={PhantomRestFog:0.00} flashEnd={_flashEnd:0.00}s firstMove={_firstMoveAt:0.00}s companion={_phantom != null} onsets={PhantomFlashOnset(0):0.00},{PhantomFlashOnset(1):0.00},{PhantomFlashOnset(2):0.00},{PhantomFlashOnset(3):0.00},{PhantomFlashOnset(4):0.00}");
                await LoopAsync();
                if (_hits.Count > 0)
                    await Task.WhenAll(_hits);
            }
            finally
            {
                Cleanup();
                if (IsFieldActive(field))
                    field.EndSimulation();
            }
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
                    case Phase.Telegraph:
                        TickTelegraph();
                        break;
                    case Phase.Windup:
                        TickWindup(dt, heart);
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
                        TickRecover(dt, heart);
                        break;
                    case Phase.Return:
                        TickReturn(dt);
                        break;
                }

                PlaceAll();
                _hitFx.Tick(dt);
            }
        }

        private void TickTelegraph()
        {
            TrySeat(force: false);
            PlayDueFlashBells();
            ApplyFog(_time);
            if (_time < _flashEnd)
                return;

            ApplyFogRest();
            // 位移仍钉在第五闪淡完 + 15 帧。扬身只占这 15 帧里的最后 11 帧，Spine 加速，和 d=0/1/2 同一段前摇。
            var windupAt = _firstMoveAt - ChargeWindupSec;
            if (_time + 0.0001f < windupAt)
                return;

            TrySeat(force: true);
            EnterWindup(_firstMoveAt);
        }

        private void TickWindup(float dt, Rect2 heart)
        {
            TrackY(dt, heart);
            if (_contactScheduled)
                ReplanMove(heart);

            // 扬身只加速到 ChargeWindupSec。路变短时起手会多等，多出来的时间奔跑循环仍是 1 倍。
            if (_time + 0.0001f >= _windupStartedAt + ChargeWindupSec)
                SetChargePace(_motion, ref _chargePaceFast, false);

            if (_time >= _moveAt)
                EnterCharge();
        }

        private void TickCharge(float dt, Rect2 heart)
        {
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
            DanmakuOrangeSoulGameplay.Hitstop = false;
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
            var u = EaseOutCubic(_phaseTime / ChainFrameSec(ChainRepelFrames));
            _x = Mathf.Lerp(_repelFrom, _repelTo, u);
            if (_phaseTime < ChainFrameSec(ChainRepelFrames))
                return;

            _x = _repelTo;
            BeginReturnHome(thenWindup: _chargeIndex < PhantomChargeCount && _contactScheduled);
        }

        private void TickRecover(float dt, Rect2 heart)
        {
            IntegrateBounce(dt);
            if (_bounceDr > 0f)
                return;

            var ending = _chargeIndex >= PhantomChargeCount || !_contactScheduled;
            if (!AtHome())
            {
                BeginReturnHome(thenWindup: !ending);
                return;
            }

            if (ending)
            {
                if (_time < Math.Max(0f, _failGate))
                    return;

                BeginReturnHome(thenWindup: false);
                return;
            }

            TryStartWindup(heart);
        }

        private void TickReturn(float dt)
        {
            _phaseTime += dt;
            var u = EaseInOutCubic(_phaseTime / ReturnSec);
            _x = Mathf.Lerp(_returnFromX, 0f, u);
            _y = Mathf.Lerp(_returnFromY, 0f, u);
            if (_phaseTime < ReturnSec)
                return;

            _x = 0f;
            _y = 0f;
            if (!_returnThenWindup)
            {
                _phase = Phase.Done;
                Log($"phantom done t={_time:0.00}");
                return;
            }

            _returnThenWindup = false;
            EnterRecover();
            TryStartWindup(HeartRect());
        }

        private void EnterWindup(float moveAt)
        {
            _motion = BodyForCharge(_chargeIndex);
            _x = 0f;
            _y = 0f;
            _bounceDr = 0f;
            _bounceDebt = 0f;
            _failBrakePlayed = false;
            _windupStartedAt = _time;
            _moveAt = moveAt;
            ApplyFogRest();
            _motion.PlayCharge();
            SfxCmd.Play(PlowSfx);
            SetChargePace(_motion, ref _chargePaceFast, true);
            _phase = Phase.Windup;
            _phaseTime = 0f;
            Log($"phantom windup body={BodyName(_motion)} idx={_chargeIndex} moveAt={moveAt:0.00} contact={(_contactScheduled ? _nextContactAt : -1f):0.00} t={_time:0.00}");
        }

        private void EnterCharge()
        {
            SetChargePace(_motion, ref _chargePaceFast, false);
            _phase = Phase.Charge;
            _phaseTime = 0f;
            _prevX = _x;
            Log($"phantom charge body={BodyName(_motion)} x={_x:0.0} y={_y:0.0} t={_time:0.00}");
        }

        private void EnterRepel()
        {
            _repelFrom = _x;
            _repelTo = RepelDestination(_x);
            _phase = Phase.Repel;
            _phaseTime = 0f;
            Log($"phantom repel {_repelFrom:0.0}->{_repelTo:0.0}");
        }

        private void EnterRecover()
        {
            _phase = Phase.Recover;
            _phaseTime = 0f;
        }

        private void EnterReturn(bool endChargeAnim)
        {
            _bounceDr = 0f;
            _bounceDebt = 0f;
            if (endChargeAnim)
                PlayFailBrake();

            _returnFromX = _x;
            _returnFromY = _y;
            _phase = Phase.Return;
            _phaseTime = 0f;
        }

        private void BeginReturnHome(bool thenWindup)
        {
            _bounceDr = 0f;
            _bounceDebt = 0f;
            if (AtHome())
            {
                _x = 0f;
                _y = 0f;
                _returnThenWindup = false;
                if (thenWindup)
                {
                    EnterRecover();
                    Log($"phantom home hold t={_time:0.00}");
                    return;
                }

                if (_failGate >= 0f)
                    PlayFailBrake();

                _phase = Phase.Done;
                Log($"phantom done t={_time:0.00} (home)");
                return;
            }

            _returnThenWindup = thenWindup;
            Log($"phantom home {_x:0.0},{_y:0.0} -> 0,0 windup={thenWindup} t={_time:0.00}");
            EnterReturn(endChargeAnim: !thenWindup && _failGate >= 0f);
        }

        private bool TryStartWindup(Rect2 heart)
        {
            if (_chargeIndex >= PhantomChargeCount || !_contactScheduled || !AtHome())
                return false;

            _motion = BodyForCharge(_chargeIndex);
            _x = 0f;
            _y = 0f;
            PlaceAll();
            if (_time + 0.0001f < WindupReadyAt(heart))
                return false;

            var travel = TravelTime(heart);
            var earliestMove = _time + ChargeWindupSec;
            if (_failGate >= 0f)
                earliestMove = Mathf.Max(earliestMove, _failGate + ChargeWindupSec);

            var moveAt = _nextContactAt - travel;
            if (moveAt < earliestMove)
            {
                moveAt = earliestMove;
                var arrive = moveAt + travel;
                if (arrive > _nextContactAt + 0.0001f)
                {
                    Log($"phantom beat slip {arrive - _nextContactAt:0.00}s fail={_failGate >= 0f} travel={travel:0.00} t={_time:0.00}");
                    _nextContactAt = arrive;
                }
            }

            EnterWindup(moveAt);
            return true;
        }

        private bool AtHome() =>
            Mathf.Abs(_x) <= ChainHomeEpsilonPx && Mathf.Abs(_y) <= ChainHomeEpsilonPx;

        private float WindupReadyAt(Rect2 heart)
        {
            var travel = TravelTime(heart);
            var idealMove = _nextContactAt - travel;
            var windupAt = idealMove - ChargeWindupSec;
            if (_failGate >= 0f)
                windupAt = Mathf.Max(windupAt, _failGate);
            else if (windupAt < _time)
                windupAt = _time;

            return windupAt;
        }

        private void ReplanMove(Rect2 heart)
        {
            var travel = TravelTime(heart);
            var earliestMove = _windupStartedAt + ChargeWindupSec;
            if (_failGate >= 0f)
                earliestMove = Mathf.Max(earliestMove, _failGate + ChargeWindupSec);

            var ideal = _nextContactAt - travel;
            if (ideal < earliestMove)
            {
                _moveAt = earliestMove;
                var arrive = earliestMove + travel;
                if (arrive > _nextContactAt + 0.0001f)
                    _nextContactAt = arrive;
                return;
            }

            _moveAt = ideal;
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
                ResolveContact(heart);
                return true;
            }

            var idle = Other();
            if (idle == null || !idle.Overlaps(heart))
                return false;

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
            Log($"phantom hit {_chargeIndex}/{PhantomChargeCount} body={BodyName(_motion)} dashing={dashing} push={push:0.0}dr t={_time:0.00}");
            if (dashing)
                BeginParry(point, push);
            else
                BeginFail();
        }

        private void BeginParry(Vector2 point, float pushDr)
        {
            _failGate = -1f;
            ScheduleNext();
            _strong = pushDr > StrongDashDr;
            _failBrakePlayed = false;
            DanmakuTensionPoints.AddPercent(ParryTpPercent, _soul.BoundPlayerNetId);
            _motion.PlayHurt();
            FreezeSpine();
            DanmakuOrangeSoulSounds.PlayCue("snd_swing", 1f, 1f);
            if (NCombatRoom.Instance is { } room)
                _hitFx.Play(room, point, _strong, FxZ);

            NGame.Instance?.ScreenShake(_strong ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
            _hitstopFrames = _strong ? StrongHitstopFrames : HitstopFrames;
            _jitterClock = 0f;
            _jitter = Vector2.Zero;
            DanmakuOrangeSoulGameplay.Hitstop = true;
            _phase = Phase.Hitstop;
            _phaseTime = 0f;
            Log($"phantom parry strong={_strong} tp=+{ParryTpPercent:0}%");
        }

        private void BeginFail()
        {
            var recover = ChainFrameSec(ChainFailRecoverFrames);
            _failGate = _time + recover;
            ScheduleNext(recover);
            _bounceDr = ChainBounceHSpeedDr + _rng.Randf() * ChainBounceHSpeedRandomDr;
            _bounceDebt = 0f;
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            DanmakuOrangeSoulSounds.PlayCue("snd_punchmed", 1f, 0.75f);
            PlayFailBrake();
            _hits.Add(DanmakuBulletHit.TryApplyHitAsync(_player, _enemy, _failDamage));
            BeginSoulKick();
            _phase = Phase.Recover;
            _phaseTime = 0f;
            Log($"phantom fail hspeed={_bounceDr:0.00} gate={_failGate:0.00} damage={_failDamage}");
        }

        private void PlayFailBrake()
        {
            if (_failBrakePlayed)
                return;

            _failBrakePlayed = true;
            _motion.PlayEndCharge();
        }

        private void ScheduleNext(float extra = 0f)
        {
            if (_chargeIndex >= PhantomChargeCount)
            {
                _contactScheduled = false;
                return;
            }

            var gapIndex = _chargeIndex - 1;
            if ((uint)gapIndex >= (uint)PhantomBetweenFrames.Length)
            {
                _contactScheduled = false;
                return;
            }

            var beat = ChainFrameSec(PhantomBetweenFrames[gapIndex]);
            _nextContactAt = _time + beat + extra;
            _contactScheduled = true;
            Log($"phantom next contact +{beat + extra:0.00}s at {_nextContactAt:0.00}");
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

        private float TravelTime(Rect2 heart)
        {
            var gap = LeadGap(heart);
            if (gap <= 0f)
                return 0f;

            return gap / ChargeSpeedPx;
        }

        private void BeginSoulKick()
        {
            _kickTime = 0f;
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, 0f);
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

            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, x);
        }

        /// <summary>
        /// 只闪即将冲的那一只。淡出窗口外回到休息值：真身雾 0、剪影关掉；分身雾回到 <see cref="PhantomRestFog"/>。
        /// 剪影和调色一起亮，不单靠雾着色器（Spine 经常不吃 <c>CanvasItem.Material</c>）。
        /// </summary>
        private void ApplyFog(float time)
        {
            var realA = 0f;
            var phantomA = _phantom != null ? PhantomRestFog : 0f;
            var realFlash = 0f;
            var phantomFlash = 0f;
            var fade = ChainFrameSec(PhantomFadeFrames);
            if (fade > 0.0001f)
            {
                for (var i = 0; i < PhantomChargeCount; i++)
                {
                    var u = (time - PhantomFlashOnset(i)) / fade;
                    if (u < 0f || u >= 1f)
                        continue;

                    var alpha = Mathf.Lerp(PhantomTelegraphFog, 0f, u);
                    var weight = 1f - u;
                    if (ChargesPhantom(i))
                    {
                        phantomA = alpha;
                        phantomFlash = weight;
                    }
                    else
                    {
                        realA = alpha;
                        realFlash = weight;
                    }
                }
            }

            _real.SetFogAlpha(realA);
            _phantom?.SetFogAlpha(phantomA);
            _real.SetTelegraphFlash(realFlash);
            _phantom?.SetTelegraphFlash(phantomFlash);
        }

        private void ApplyFogRest()
        {
            _real.SetFogAlpha(0f);
            _phantom?.SetFogAlpha(PhantomRestFog);
            _real.SetTelegraphFlash(0f);
            _phantom?.SetTelegraphFlash(0f);
        }

        /// <summary>
        /// 真身水平中心对齐橙框内底，两只一起在框里垂直居中；假身在真身右下方。
        /// 内底还在拉开或下移时跟着重坐。待机动画本身不改站位。第一次起手时记一次结果。
        /// </summary>
        private void TrySeat(bool force)
        {
            if (_phantom == null || !_phantom.IsValid)
                return;

            var interior = _arena.Interior.GetGlobalRect();
            if (interior.Size.X < 64f || interior.Size.Y < 64f)
                return;

            if (!force && _seatReady && !InteriorMoved(_seatInterior, interior))
                return;

            if (!_real.SeatPairInside(_phantom, interior, PhantomOffsetFrac))
                return;

            _seatReady = true;
            _seatInterior = interior;
            if (!force || _seatLogged)
                return;

            _seatLogged = true;
            _real.UpdateShape();
            _phantom.UpdateShape();
            var real = _real.Bounds;
            var phantom = _phantom.Bounds;
            Log($"seat interior=({interior.Position.X:0.0},{interior.Position.Y:0.0}) {interior.Size.X:0.0}x{interior.Size.Y:0.0} realCenter=({real.GetCenter().X:0.0},{real.GetCenter().Y:0.0}) realSize=({real.Size.X:0.0}x{real.Size.Y:0.0}) phantomCenter=({phantom.GetCenter().X:0.0},{phantom.GetCenter().Y:0.0}) sep=({phantom.GetCenter().X - real.GetCenter().X:0.0},{phantom.GetCenter().Y - real.GetCenter().Y:0.0})");
        }

        private static bool InteriorMoved(Rect2 a, Rect2 b) =>
            Mathf.Abs(a.Position.X - b.Position.X) > 0.5f
            || Mathf.Abs(a.Position.Y - b.Position.Y) > 0.5f
            || Mathf.Abs(a.Size.X - b.Size.X) > 0.5f
            || Mathf.Abs(a.Size.Y - b.Size.Y) > 0.5f;

        private void PlayDueFlashBells()
        {
            while (_flashBellsPlayed < PhantomChargeCount
                   && _time + 0.0001f >= PhantomFlashOnset(_flashBellsPlayed))
            {
                _flashBellsPlayed++;
                PlayFlashBell();
            }
        }

        private bool ChargesPhantom(int index) =>
            (uint)index < (uint)PhantomSequence.Length
            && PhantomSequence[index]
            && _phantom != null
            && _phantom.IsValid;

        private DanmakuCeremonialBeastRig BodyForCharge(int index) =>
            ChargesPhantom(index) ? _phantom! : _real;

        private DanmakuCeremonialBeastRig? Other()
        {
            if (_phantom == null || !_phantom.IsValid)
                return null;

            return ReferenceEquals(_motion, _phantom) ? _real : _phantom;
        }

        private void PlaceAll()
        {
            if (!_motion.IsValid)
                return;

            var jitter = _phase == Phase.Hitstop ? _jitter : Vector2.Zero;
            _motion.Place(_x, _y, jitter);
            _motion.UpdateShape();
            var other = Other();
            if (other == null || !other.IsValid)
                return;

            other.Place(0f, 0f);
            other.UpdateShape();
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

        private float LeadGap(Rect2 heart) => LeadX(heart) - heart.End.X;

        private float LeadX(Rect2 heart) =>
            _motion.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead)
                ? bandLead
                : _motion.Bounds.Position.X;

        private Rect2 HeartRect()
        {
            var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
            return new Rect2(center - Vector2.One * HeartHalfPx, Vector2.One * HeartHalfPx * 2f);
        }

        private void EnsureOrangeFrame()
        {
            if (DanmakuOrangeSoulGameplay.IsActive)
                return;

            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
            DanmakuArenaHost.ExpandToOrangeFrame();
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
        }

        private void FreezeSpine()
        {
            _motion.SetSpineTimeScale(0f);
            _spineFrozen = true;
        }

        private void ThawSpine()
        {
            if (!_spineFrozen)
                return;

            _motion.SetSpineTimeScale(1f);
            _spineFrozen = false;
        }

        private bool IsAlive() =>
            !_enemy.Creature.IsDead
            && !_player.IsDead
            && GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && _real.IsValid
            && (_phantom == null || _phantom.IsValid);

        private void Cleanup()
        {
            ThawSpine();
            _chargePaceFast = false;
            _real.SetSpineTimeScale(1f);
            _phantom?.SetSpineTimeScale(1f);
            DanmakuOrangeSoulGameplay.Hitstop = false;
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, 0f);
            _real.SetTelegraphFlash(0f);
            _phantom?.SetTelegraphFlash(0f);
            _real.Restore();
            _hitFx.Clear();
        }

        private static bool IsFieldActive(DanmakuBulletField field)
        {
            if (DanmakuArenaHost.Arena?.BulletField != field)
                return false;

            var node = field.Node;
            return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
        }

        private string BodyName(DanmakuCeremonialBeastRig rig) =>
            _phantom != null && ReferenceEquals(rig, _phantom) ? "phantom" : "real";
    }
}
