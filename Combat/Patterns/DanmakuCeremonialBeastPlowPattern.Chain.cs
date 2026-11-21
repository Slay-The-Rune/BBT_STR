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
    /// <summary>短拍。10 逻辑帧 ≈ 0.333 秒（15×0.65 = 9.75，取 10）。</summary>
    private const int ChainShortFrames = 10;

    /// <summary>长拍。15 逻辑帧 = 0.5 秒（23×0.65 = 14.95，取 15）。</summary>
    private const int ChainLongFrames = 15;

    /// <summary>
    /// 预告和接触共用的节奏「短、短、长、短」。
    /// 四下闪白各等这一拍再闪（第一下也先等一个短拍）。
    /// 四次接触之间按同一张表往下排：第 1→2 短、第 2→3 短、第 3→4 长。
    /// </summary>
    private static readonly int[] ChainRhythmFrames = [ChainShortFrames, ChainShortFrames, ChainLongFrames, ChainShortFrames];

    private const int ChainFlashCount = 4;

    private const int ChainChargeCount = 4;

    /// <summary>一下闪白从亮到灭的帧数。间隔另算，峰和峰之间是上面的节拍。</summary>
    private const int ChainFlashPulseFrames = 8;

    /// <summary>最后一次闪白的起点之后，再隔一个长拍才开始第一次起手。</summary>
    private const int ChainAfterFlashFrames = ChainLongFrames;

    /// <summary>
    /// 拼刀失败后才允许下一次起手的闸门。原作 <c>timer = -14</c>（14 帧，约 0.47 秒）。
    /// 收成 9 帧（少约 36%），和回位缩短同一刀。<c>d=2</c> 和 <c>d=3</c> 共用。弹回的横速和摩擦不改。
    /// </summary>
    private const int ChainFailRecoverFrames = 9;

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

    private const float ChainMaxRunSec = 36f;

    private static float ChainFrameSec(int frames) => frames / DrFps;

    private static int ChainFailDamage =>
        AscensionHelper.GetValueIfAscension(AscensionLevel.DeadlyEnemies, ChainFailDamageAscension, ChainFailDamageBase);

    /// <summary>第 <paramref name="index"/> 下闪白的起点。第 0 下在一个短拍之后。</summary>
    private static float ChainFlashOnset(int index)
    {
        var t = 0f;
        for (var i = 0; i <= index; i++)
            t += ChainFrameSec(ChainRhythmFrames[i]);

        return t;
    }

    internal static Task RunDifficulty2Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunChainAsync(enemy);
    }

    private static async Task RunChainAsync(MonsterModel enemy)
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
            Log($"chain skip: player={player != null} rig={rig != null}");
            await DanmakuFrameWait.WaitSecondsAsync(0.5f);
            return;
        }

        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var run = new ChainRun(arena, soul, enemy, player, rig, ChainFailDamage);
            await run.RunAsync();
        }
        finally
        {
            rig.Restore();
        }
    }

    /// <summary>
    /// d=2 连撞。开场不改框：橙魂扁框、黑幕、灰杆、橙色都是进弹幕阶段时已经铺好的。
    /// 鹿先原地闪白（每下最白时 <c>snd_bell</c>），再按接触节拍冲四次。拼刀只看接触那一瞬间在不在冲刺。
    /// 没拼上立刻播收步（刹停，<c>EndPlow</c>），再弹回、缓回开场站位；这段不要停在 <c>plow</c> 奔跑循环里。
    /// 拼上仍是受伤顿帧。每一次冲完都先回到开场站位，再开始下一次起手。
    /// 起手等到 <see cref="ChargeWindupSec"/> 才位移。闪白间隔和接触间隔不在这里改。赶不上节拍就顺延。
    /// </summary>
    private sealed class ChainRun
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

        private readonly DanmakuCeremonialBeastRig _rig;

        private readonly int _failDamage;

        private readonly DanmakuCeremonialBeastHitFx _hitFx = new();

        private readonly RandomNumberGenerator _rng = new();

        private readonly List<Task> _hits = [];

        private Phase _phase = Phase.Telegraph;

        private float _time;

        private float _runTime;

        private float _phaseTime;

        private float _x;

        private float _y;

        private float _prevX;

        private int _chargeIndex;

        private int _gapIndex;

        private bool _contactScheduled;

        private float _nextContactAt;

        private float _moveAt;

        private float _windupStartedAt;

        /// <summary>失败时，这个时刻之前不能起手。成功是 -1。</summary>
        private float _failGate = -1f;

        private float _bounceDr;

        private float _bounceDebt;

        private float _repelFrom;

        private float _repelTo;

        private float _returnFromX;

        private float _returnFromY;

        private int _hitstopFrames;

        private bool _strong;

        /// <summary>缓回原位之后还要再起手。最后一下是 false，缓完就结束。</summary>
        private bool _returnThenWindup;

        /// <summary>这次失败已经播过收步。缓回时再触发会把 <c>plow_end</c> 重播一遍。</summary>
        private bool _failBrakePlayed;

        private int _flashBellsPlayed;

        /// <summary>扬身加速还没放回 1。</summary>
        private bool _chargePaceFast;

        private bool _spineFrozen;

        private Vector2 _jitter;

        private float _jitterClock;

        private float _kickTime = -1f;

        private readonly float _firstWindupAt;

        internal ChainRun(
            DanmakuArena arena,
            DanmakuSoul soul,
            MonsterModel enemy,
            Creature player,
            DanmakuCeremonialBeastRig rig,
            int failDamage)
        {
            _arena = arena;
            _soul = soul;
            _enemy = enemy;
            _player = player;
            _rig = rig;
            _failDamage = failDamage;
            _rng.Randomize();
            _firstWindupAt = ChainFlashOnset(ChainFlashCount - 1) + ChainFrameSec(ChainAfterFlashFrames);
        }

        internal async Task RunAsync()
        {
            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            try
            {
                EnsureOrangeFrame();
                _rig.Lift(BeastZ);
                _rig.Place(0f, 0f);
                _rig.UpdateShape();
                Log($"chain start failDamage={_failDamage} firstWindup={_firstWindupAt:0.00}s rhythm={string.Join(',', ChainRhythmFrames)}");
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
                if (!IsAlive() || _runTime > ChainMaxRunSec)
                {
                    Log($"chain stop phase={_phase} alive={IsAlive()} t={_runTime:0.00}");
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
                        TickTelegraph(dt, heart);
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

                _rig.Place(_x, _y, _phase == Phase.Hitstop ? _jitter : Vector2.Zero);
                _rig.UpdateShape();
                _hitFx.Tick(dt);
            }
        }

        private void TickTelegraph(float dt, Rect2 heart)
        {
            _ = dt;
            _ = heart;
            PlayDueFlashBells();
            if (_time >= _firstWindupAt)
            {
                _rig.SetFlash(0f);
                EnterWindup(moveAt: _time + ChargeWindupSec);
                return;
            }

            _rig.SetFlash(FlashWeight(_time));
        }

        private void TickWindup(float dt, Rect2 heart)
        {
            TrackY(dt, heart);
            if (_contactScheduled)
                ReplanMove(heart);

            // 扬身只加速到 ChargeWindupSec。路变短时起手会多等，多出来的时间奔跑循环仍是 1 倍。
            if (_time + 0.0001f >= _windupStartedAt + ChargeWindupSec)
                SetChargePace(_rig, ref _chargePaceFast, false);

            if (_time >= _moveAt)
                EnterCharge();
        }

        private void TickCharge(float dt, Rect2 heart)
        {
            _prevX = _x;
            // 本体速度固定，不用 d=0 教学冲那 0.18 秒的加速。冲刺多推的距离另加，所以蓄力会让这一下提前碰上。
            _x -= (ChargeSpeedPx + DashPushPxPerSec()) * dt;
            TrackY(dt, heart);
            _rig.Place(_x, _y);
            _rig.UpdateShape();
            if (TryHit(heart))
                return;

            if (!CrossedSoul(heart))
                return;

            // 网格没叠上，但正对心的前缘已经到心的正面（或者整只鹿穿过去了）：拉回接触面。
            var overflow = heart.End.X - LeadX(heart);
            if (overflow > 0f)
                _x += overflow;

            _rig.Place(_x, _y);
            _rig.UpdateShape();
            ResolveContact(heart);
        }

        /// <summary>前缘过了心的正面，或整只鹿已经到心的左边。心这一横带上没有鹿时，不拿整只鹿的最左边提前判。</summary>
        private bool CrossedSoul(Rect2 heart)
        {
            if (_rig.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead))
                return bandLead <= heart.End.X;

            return _rig.Bounds.End.X < heart.Position.X;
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
            BeginReturnHome(thenWindup: _chargeIndex < ChainChargeCount && _contactScheduled);
        }

        private void TickRecover(float dt, Rect2 heart)
        {
            IntegrateBounce(dt);
            if (_bounceDr > 0f)
                return;

            var ending = _chargeIndex >= ChainChargeCount || !_contactScheduled;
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
                Log($"chain done t={_time:0.00}");
                return;
            }

            _returnThenWindup = false;
            EnterRecover();
            TryStartWindup(HeartRect());
        }

        private void EnterWindup(float moveAt)
        {
            // 开场站位是位移 (0, 0)。击退和弹回都先回到这里，再扬身。
            _x = 0f;
            _y = 0f;
            _bounceDr = 0f;
            _bounceDebt = 0f;
            _failBrakePlayed = false;
            _windupStartedAt = _time;
            _moveAt = moveAt;
            _rig.SetFlash(0f);
            _rig.PlayCharge();
            SfxCmd.Play(PlowSfx);
            SetChargePace(_rig, ref _chargePaceFast, true);
            _phase = Phase.Windup;
            _phaseTime = 0f;
            Log($"chain windup moveAt={moveAt:0.00} contact={(_contactScheduled ? _nextContactAt : -1f):0.00} x={_x:0.0} y={_y:0.0} t={_time:0.00}");
        }

        private void EnterCharge()
        {
            SetChargePace(_rig, ref _chargePaceFast, false);
            _phase = Phase.Charge;
            _phaseTime = 0f;
            _prevX = _x;
            Log($"chain charge x={_x:0.0} y={_y:0.0} t={_time:0.00}");
        }

        private void EnterRepel()
        {
            _repelFrom = _x;
            _repelTo = RepelDestination(_x);
            _phase = Phase.Repel;
            _phaseTime = 0f;
            Log($"chain repel {_repelFrom:0.0}->{_repelTo:0.0}");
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

        /// <summary>
        /// 击退或弹回已经停住。还没回到开场站位就缓过去；已经在原位上就等下一次起手，或结束。
        /// 开场站位是 <see cref="DanmakuCeremonialBeastRig"/> 记的原世界坐标，这里的位移 (0, 0)。
        /// </summary>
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
                    Log($"chain home hold t={_time:0.00}");
                    return;
                }

                if (_failGate >= 0f)
                    PlayFailBrake();

                _phase = Phase.Done;
                Log($"chain done t={_time:0.00} (home)");
                return;
            }

            _returnThenWindup = thenWindup;
            Log($"chain home {_x:0.0},{_y:0.0} -> 0,0 windup={thenWindup} t={_time:0.00}");
            EnterReturn(endChargeAnim: !thenWindup && _failGate >= 0f);
        }

        /// <summary>
        /// 人已经在开场站位。起手跑满 <see cref="ChargeWindupSec"/>，失败还不能早于恢复闸门。
        /// 赶不上原先的接触节拍就把这一拍往后推。
        /// </summary>
        private bool TryStartWindup(Rect2 heart)
        {
            if (_chargeIndex >= ChainChargeCount || !_contactScheduled || !AtHome())
                return false;

            _x = 0f;
            _y = 0f;
            _rig.Place(0f, 0f);
            _rig.UpdateShape();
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
                    Log($"chain beat slip {arrive - _nextContactAt:0.00}s fail={_failGate >= 0f} travel={travel:0.00} t={_time:0.00}");
                    _nextContactAt = arrive;
                }
            }

            EnterWindup(moveAt);
            return true;
        }

        private bool AtHome() =>
            Mathf.Abs(_x) <= ChainHomeEpsilonPx && Mathf.Abs(_y) <= ChainHomeEpsilonPx;

        /// <summary>这一帧允许开始起手的最早时刻。失败要等满恢复帧。</summary>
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

        /// <summary>起手期间高度还在跟，路会变，起冲时刻跟着改。起手必须跑满，失败还不能早于恢复闸门，赶不上就把这一拍往后推。</summary>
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
                // 高度还在跟，每帧的零头不要把节拍越推越晚。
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
            if (!_rig.Overlaps(swept))
                return false;

            var back = FirstContactBackoff(heart, step);
            _x += back;
            _rig.Place(_x, _y);
            _rig.UpdateShape();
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
            Log($"chain hit {_chargeIndex}/{ChainChargeCount} dashing={dashing} push={push:0.0}dr t={_time:0.00}");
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
            _rig.PlayHurt();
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
            Log($"chain parry strong={_strong} tp=+{ParryTpPercent:0}%");
        }

        private void BeginFail()
        {
            var recover = ChainFrameSec(ChainFailRecoverFrames);
            _failGate = _time + recover;
            // 这一拍至少加长恢复时间；路太长再顺延。下一拍仍按短短长短，从真正的下一次接触算。
            ScheduleNext(recover);
            // 横纵速度先清掉（离开冲撞相就不再往前送、也不再跟高），再只给横向弹回。原作还会随机给一点 vspeed，这里不给。
            _bounceDr = ChainBounceHSpeedDr + _rng.Randf() * ChainBounceHSpeedRandomDr;
            _bounceDebt = 0f;
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            DanmakuOrangeSoulSounds.PlayCue("snd_punchmed", 1f, 0.75f);
            // 接触当帧就收步。弹回和缓回都接着这段；留在 plow 里，根位移被清掉，看起来就是退回去原地跑步。
            // 成功路径是 PlowHit，不走这里。InterruptCharge / 心的击退只动橙魂，不清这下触发。
            PlayFailBrake();
            _hits.Add(DanmakuBulletResolveAction.ResolveContactAsync(
                _player, _enemy, _failDamage, "beast.chain.contact", (uint)_chargeIndex));
            BeginSoulKick();
            _phase = Phase.Recover;
            _phaseTime = 0f;
            Log($"chain fail hspeed={_bounceDr:0.00} gate={_failGate:0.00} damage={_failDamage}");
        }

        /// <summary>
        /// 失败收步只触发一次。缓回再调也不会把 <c>plow_end</c> 掐掉重来。
        /// 绘制顺序重排造成的一帧掉到框下，由 rig 在这次收步期间把网格钉回框上，这里不用再改层级。
        /// </summary>
        private void PlayFailBrake()
        {
            if (_failBrakePlayed)
                return;

            _failBrakePlayed = true;
            _rig.PlayEndCharge();
        }

        private void ScheduleNext(float extra = 0f)
        {
            if (_chargeIndex >= ChainChargeCount)
            {
                _contactScheduled = false;
                return;
            }

            var beat = ChainFrameSec(ChainRhythmFrames[_gapIndex % ChainRhythmFrames.Length]);
            _gapIndex++;
            _nextContactAt = _time + beat + extra;
            _contactScheduled = true;
            Log($"chain next contact +{beat + extra:0.00}s at {_nextContactAt:0.00}");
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

        /// <summary>击退终点：往右 <see cref="ChainRepelDr"/>，不越过开场原位，右边也不再多出框。停住后再缓回原位。</summary>
        private float RepelDestination(float fromX)
        {
            var desired = Mathf.Min(0f, fromX + ChainRepelDr * PixelScale);
            var boxRight = _arena.Node.GetGlobalRect().End.X;
            _rig.Place(desired, _y);
            _rig.UpdateShape();
            var overflow = _rig.Bounds.End.X - boxRight;
            if (overflow > 0f)
                desired = Mathf.Max(fromX, desired - overflow);

            return desired;
        }

        private void TrackY(float dt, Rect2 heart)
        {
            _rig.Place(_x, _y);
            _rig.UpdateShape();
            // 网格还没出来时包围盒是空的，不能拿 (0,0) 去跟。
            if (_rig.Bounds.Size.Y < 1f)
                return;

            var error = heart.GetCenter().Y - _rig.Bounds.GetCenter().Y;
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

        private static float FlashWeight(float time)
        {
            var pulse = ChainFrameSec(ChainFlashPulseFrames);
            var weight = 0f;
            for (var i = 0; i < ChainFlashCount; i++)
            {
                var u = (time - ChainFlashOnset(i)) / pulse;
                if (u < 0f || u > 1f)
                    continue;

                weight = Mathf.Max(weight, Mathf.Sin(u * Mathf.Pi));
            }

            return weight;
        }

        /// <summary>每下闪白的正中（最白）各响一次。</summary>
        private static float ChainFlashPeak(int index) =>
            ChainFlashOnset(index) + ChainFrameSec(ChainFlashPulseFrames) * 0.5f;

        private void PlayDueFlashBells()
        {
            while (_flashBellsPlayed < ChainFlashCount
                   && _time + 0.0001f >= ChainFlashPeak(_flashBellsPlayed))
            {
                _flashBellsPlayed++;
                PlayFlashBell();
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
            _rig.Overlaps(new Rect2(heart.Position - new Vector2(backoff, 0f), heart.Size));

        private float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        private float LeadGap(Rect2 heart) => LeadX(heart) - heart.End.X;

        private float LeadX(Rect2 heart) =>
            _rig.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead)
                ? bandLead
                : _rig.Bounds.Position.X;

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
            _soul.StampActiveSoulColor();
            DanmakuArenaHost.ExpandToOrangeFrame();
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
        }

        private void FreezeSpine()
        {
            _rig.SetSpineTimeScale(0f);
            _spineFrozen = true;
        }

        private void ThawSpine()
        {
            if (!_spineFrozen)
                return;

            _rig.SetSpineTimeScale(1f);
            _spineFrozen = false;
        }

        private bool IsAlive() =>
            !_enemy.Creature.IsDead
            && !_player.IsDead
            && GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && _rig.IsValid;

        private void Cleanup()
        {
            ThawSpine();
            DanmakuOrangeSoulGameplay.Hitstop = false;
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, 0f);
            SetChargePace(_rig, ref _chargePaceFast, false);

            _rig.SetFlash(0f);
            _rig.Restore();
            _hitFx.Clear();
        }

        private static bool IsFieldActive(DanmakuBulletField field)
        {
            if (DanmakuArenaHost.Arena?.BulletField != field)
                return false;

            var node = field.Node;
            return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
        }
    }
}
