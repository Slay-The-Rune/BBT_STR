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
    /// 假身驻场半透明：靠 CanvasItem.Modulate alpha，不再叠 rest fog / 白雾着色器。
    /// 预告闪白仍画一只白色剪影，闪峰值可到 1；8 帧淡回休息值。
    /// </summary>
    private const float PhantomRestAlpha = 0.48f;

    private const float PhantomTelegraphFog = 1f;

    private const float PhantomScale = 0.5f;

    /// <summary>
    /// 假身相对真身包围盒右下偏移：水平 0.70、垂直 0.42。
    /// 大约压住真身右下角一截；装进战斗框时再做碰撞缩小。
    /// 不要在开场前就把假身抬出来。
    /// </summary>
    private static readonly Vector2 PhantomOffsetFrac = new(0.70f, 0.42f);

    /// <summary>
    /// d≥4 second phantom: mirror of PhantomOffsetFrac across the real deer horizontal axis
    /// (same ΔX, opposite ΔY). Existing phantom lower-right → this one upper-right.
    /// </summary>
    private static readonly Vector2 PhantomOffsetFracUpper = new(0.70f, -0.42f);

    /// <summary>与 <c>d=2</c> 一样，第一闪之前先等一个短拍。不要改 <c>d=2</c> 那张表。</summary>
    private const int PhantomLeadFrames = 10;

    private const int PhantomFadeFrames = 8;

    /// <summary>第五闪（或最后一闪）结束后再等的长拍；从淡出结束帧起，不是从接触点起。</summary>
    private const int PhantomAfterFlashFrames = 15;

    /// <summary>开场咆哮变白帧数（约 0.27s）。</summary>
    private const int IntroWhiteFrames = 8;

    /// <summary>开场缩半帧数（约 0.73s）；与变白重叠后半段。</summary>
    private const int IntroShrinkFrames = 22;

    /// <summary>假身从真身右下飘出的分裂帧数（约 0.53s）。</summary>
    private const int IntroSplitFrames = 28;

    private const string CrySfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";

    private const int PhantomChargeCount = 5;

    private const float PhantomMaxRunSec = 48f;

    /// <summary>真、假、真、真、假。true 是分身，不是假动作。</summary>
    private static readonly bool[] PhantomSequence = [false, true, false, false, true];

    /// <summary>
    /// 闪白间隔兼接触间隔：约等于前四次接触相对第一次接触的间隔 10,10,15,10。
    /// 接触节奏由这张表驱动；失败后整表后移，不另写节拍表。
    /// 闪点：10,20,30,45,55；闪完约 63；第一段位移约 78。
    /// </summary>
    private static readonly int[] PhantomBetweenFrames = [10, 10, 15, 10];

    /// <summary><c>d≥4</c> 真真假假真。true = 分身；第五拍真身假动作。</summary>
    private static readonly bool[] FeintSequence = [false, false, true, true, false];

    /// <summary><c>d≥4</c> 长短长短：前四段闪白/接触间隔 15,10,15,10。</summary>
    private static readonly int[] FeintBetweenFrames = [15, 10, 15, 10];

    /// <summary>第五闪淡出 14 帧（普通预告 8 帧），峰值仍满幅白雾。</summary>
    private const int FeintFlashFadeFrames = 14;

    /// <summary>假动作短冲帧数；急停后刷身后星。</summary>
    private const int FeintDashFrames = 8;

    /// <summary>急停后约 12 帧缓回 kidding_x。</summary>
    private const int FeintReturnFrames = 12;

    /// <summary>假动作开始后约 30 帧窗口，过后结束回合。</summary>
    /// <summary>假动作放出身后星之后，至少再撑 4 秒弹幕窗，再结束回合（避免 EndSimulation 清星）。</summary>
    private const float FeintStarsHoldSec = 4f;

    /// <summary>
    /// d≥4 / feintFinale only: shrink plow wind-up + post-charge recovery (~−30%).
    /// Does NOT touch FeintSequence / FeintBetweenFrames clash short-long rhythm.
    /// </summary>
    private const float FeintPlowTimingScale = 0.7f;
    /// <summary>
    /// 框出现之前只抬鹿。<c>d=3</c> 开场要先播咆哮再缩半分身，这里不提前缩、也不提前放假身。
    /// </summary>
    internal static void PreliftBeast(MonsterModel enemy, int difficulty)
    {
        _ = difficulty;
        DanmakuCeremonialBeastRig.Prelift(enemy, BeastZ);
    }

    internal static Task RunDifficulty3Async(MonsterModel enemy, int damagePerBullet)
    {
        _ = damagePerBullet;
        return RunPhantomAsync(enemy, feintFinale: false, starDamage: 0);
    }

    /// <summary><c>d≥4</c> 分身欺诈：预告真真假假真，前四真冲，第五真身假动作 + 12 星。</summary>
    internal static Task RunDifficulty4Async(MonsterModel enemy, int damagePerBullet) =>
        RunPhantomAsync(enemy, feintFinale: true, starDamage: damagePerBullet);

    private static async Task RunPhantomAsync(
        MonsterModel enemy,
        bool feintFinale,
        int starDamage,
        bool cryClones = false)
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
            // 假身在 Intro 咆哮缩半后再分裂出来，这里先传 null。
            var run = new PhantomRun(
                arena,
                soul,
                enemy,
                player,
                rig,
                null,
                ChainFailDamage,
                feintFinale,
                starDamage,
                cryClones);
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
    private sealed partial class PhantomRun
    {
        private enum Phase
        {
            Intro,
            Telegraph,
            Windup,
            Charge,
            Feint,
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

        private DanmakuCeremonialBeastRig? _phantom;

        /// <summary>d≥4 second phantom (upper-right of real; horizontal mirror of _phantom).</summary>
        private DanmakuCeremonialBeastRig? _phantomB;

        /// <summary>Per phantom-beat actor (flash+charge); null on real beats.</summary>
        private DanmakuCeremonialBeastRig?[]? _phantomActors;

        private Vector2 _introSplitSepB;

        private readonly int _failDamage;

        private readonly bool _feintFinale;

        private readonly int _starDamage;

        private readonly bool[] _sequence;

        private readonly int[] _betweenFrames;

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

        private bool _cryStarted;

        private float _kiddingX;

        private float _feintStopX;

        private float _feintStartedAt = -1f;

        private bool _feintStarsSpawned;

        private float _feintStarsAt = -1f;

        private bool _feintReturning;

        private bool _introSplitSpawned;

        private Vector2 _introSplitSep;

        private bool _seatReady;

        /// <summary>Intro 已按魂高坐定后禁止再 AlignPair Y，避免闪白前瞬间上跳。</summary>
        private bool _pairYLocked;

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
            int failDamage,
            bool feintFinale,
            int starDamage,
            bool cryClones = false)
        {
            _arena = arena;
            _soul = soul;
            _enemy = enemy;
            _player = player;
            _real = real;
            _phantom = phantom != null && phantom.IsValid ? phantom : null;
            _failDamage = failDamage;
            _feintFinale = feintFinale;
            _starDamage = starDamage;
            _cryClones = cryClones;
            if (_cryClones
                && (CryPhantomCount != 6
                    || CryChargeCount != 6
                    || CryStarsPerExit != 2))
            {
                throw new InvalidOperationException(
                    "Ceremonial beast id=62 difficulty 1 needs six half-scale phantoms, six charges, and two stars on each clean exit.");
            }

            _sequence = feintFinale ? FeintSequence : PhantomSequence;
            _betweenFrames = feintFinale ? FeintBetweenFrames : PhantomBetweenFrames;
            _motion = real;
            _rng.Randomize();
            _flashEnd = FlashEndSec();
            _firstMoveAt = FirstMoveSec();
            _phase = Phase.Intro;
        }

        private float FlashOnset(int index)
        {
            var frames = PhantomLeadFrames;
            for (var i = 0; i < index; i++)
                frames += _betweenFrames[i];
            return ChainFrameSec(frames);
        }

        private float FlashEndSec() =>
            FlashOnset(PhantomChargeCount - 1)
            + ChainFrameSec(_feintFinale ? FeintFlashFadeFrames : PhantomFadeFrames);

        private float FirstMoveSec() =>
            FlashEndSec() + ChainFrameSec(AfterFlashFrames);

        /// <summary>d≥4: ~0.7× shared plow wind-up frames; d=3 keeps ChargeWindupFrames.</summary>
        private int WindupFrames =>
            _feintFinale
                ? Math.Max(1, Mathf.RoundToInt(ChargeWindupFrames * FeintPlowTimingScale))
                : ChargeWindupFrames;

        private float WindupSec => ChainFrameSec(WindupFrames);

        /// <summary>d≥4: ~0.7× ReturnHomeFrames ease-home; d=3 keeps ReturnSec.</summary>
        private float HomeReturnSec =>
            _feintFinale
                ? ChainFrameSec(Math.Max(1, Mathf.RoundToInt(ReturnHomeFrames * FeintPlowTimingScale)))
                : ReturnSec;

        private int RepelFrames =>
            _feintFinale
                ? Math.Max(1, Mathf.RoundToInt(ChainRepelFrames * FeintPlowTimingScale))
                : ChainRepelFrames;

        private int FailRecoverFrames =>
            _feintFinale
                ? Math.Max(1, Mathf.RoundToInt(ChainFailRecoverFrames * FeintPlowTimingScale))
                : ChainFailRecoverFrames;

        private int AfterFlashFrames =>
            _feintFinale
                ? Math.Max(1, Mathf.RoundToInt(PhantomAfterFlashFrames * FeintPlowTimingScale))
                : PhantomAfterFlashFrames;

        /// <summary>Feint dash return-home only exists on d≥4; always scaled.</summary>
        private int FeintHomeReturnFrames =>
            Math.Max(1, Mathf.RoundToInt(FeintReturnFrames * FeintPlowTimingScale));

        private float WindupAnimScale =>
            (float)OriginalWindupFrames / WindupFrames;

        private void SetMotionChargePace(bool fast)
        {
            if (fast)
            {
                _chargePaceFast = true;
                _motion.SetSpineTimeScale(WindupAnimScale);
                return;
            }

            if (!_chargePaceFast)
                return;

            _chargePaceFast = false;
            _motion.SetSpineTimeScale(1f);
        }

        internal async Task RunAsync()
        {
            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            try
            {
                EnsureOrangeFrame();
                _real.Lift(_cryClones ? DanmakuCeremonialBeastCryPattern.BeastDrawZ : BeastZ);
                // 开场全身：咆哮变白缩半后再分裂假身，不提前半身。
                _real.SetVisualScale(1f);
                _real.SetFogAlpha(0f);
                _real.SetTelegraphFlash(0f);
                _real.SetGhostAlpha(1f);
                // 缩小时保持灵魂默认高度：先对齐 Y，避免缩完再 AlignPair 瞬移上去。
                AlignRealToSoulHeight();
                PlaceAll();
                Log($"phantom start intro feint={_feintFinale} failDamage={_failDamage} starDamage={_starDamage} restAlpha={PhantomRestAlpha:0.00} flashEnd={_flashEnd:0.00}s firstMove={_firstMoveAt:0.00}s");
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
                    case Phase.Intro:
                        TickIntro();
                        break;
                    case Phase.Telegraph:
                        TickTelegraph();
                        break;
                    case Phase.Windup:
                        TickWindup(dt, heart);
                        break;
                    case Phase.Charge:
                        TickCharge(dt, heart);
                        break;
                    case Phase.Feint:
                        TickFeint(dt);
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

                if (_phase != Phase.Intro)
                    PlaceAll();
                _hitFx.Tick(dt);
            }
        }

        /// <summary>
        /// 回合开始：播野兽咆哮（Cast），期间快速铺满纯白并逐渐缩到一半；
        /// 再从真身叠位分裂假身滑到右下，白叠层同时褪尽，然后进入原预告流程。
        /// </summary>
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
                Log($"phantom intro cry t={_time:0.00}");
            }

            var whiteSec = ChainFrameSec(IntroWhiteFrames);
            var shrinkSec = ChainFrameSec(IntroShrinkFrames);
            var splitSec = ChainFrameSec(IntroSplitFrames);
            var whiteU = whiteSec <= 0.0001f ? 1f : Mathf.Clamp(_time / whiteSec, 0f, 1f);
            // 前段白闪：smoothstep 再压平一点。
            whiteU = whiteU * whiteU * (3f - 2f * whiteU);
            whiteU = Mathf.Clamp(whiteU * 1.15f, 0f, 1f);

            var shrinkU = shrinkSec <= 0.0001f ? 1f : Mathf.Clamp(_time / shrinkSec, 0f, 1f);
            shrinkU = shrinkU * shrinkU * (3f - 2f * shrinkU);
            var scale = Mathf.Lerp(1f, PhantomScale, shrinkU);
            _real.SetVisualScale(scale);
            _real.SetFogAlpha(whiteU);
            _real.SetTelegraphFlash(whiteU);
            AlignRealToSoulHeight();

            if (!_introSplitSpawned && shrinkU >= 0.999f)
            {
                _real.SetVisualScale(PhantomScale);
                AlignRealToSoulHeight();
                _real.UpdateShape();
                // restFog=0：假身不用白雾叠层，半透明靠 SetGhostAlpha。
                var spawned = _real.EnsureHalfPhantom(Vector2.Zero, PhantomScale, 0f);
                if (spawned == null || !spawned.IsValid)
                {
                    // 网格还没就绪就再等一帧，别卡死在 Intro。
                    PlaceAll();
                    return;
                }

                // EnsureHalfPhantom 可能按 Zero 偏移生成；记下目标间距，从叠位滑出去。
                _introSplitSpawned = true;
                // 反射不到字段时用局部：PhantomRun._phantom 是 readonly，构造时传入。
                // 这里改用已有 _phantom 引用——若构造时为 null，需要替换。见下方 StartIntroCompanion。
                StartIntroCompanion(spawned);
                _introSplitSep = new Vector2(
                    _real.Bounds.Size.X * PhantomOffsetFrac.X,
                    _real.Bounds.Size.Y * PhantomOffsetFrac.Y);
                _phantom?.Place(0f, 0f);
                _phantom?.SetFogAlpha(0f);
                _phantom?.SetGhostAlpha(1f);
                _phantom?.SetTelegraphFlash(1f);
                TrySpawnUpperPhantom();
                _real.SetFogAlpha(1f);
                _real.SetTelegraphFlash(1f);
                AlignPairToSoulHeight();
                Log($"phantom intro split sep=({_introSplitSep.X:0.0},{_introSplitSep.Y:0.0}) sepB=({_introSplitSepB.X:0.0},{_introSplitSepB.Y:0.0})");
            }

            if (_introSplitSpawned && _phantom != null && _phantom.IsValid)
            {
                var splitT = Mathf.Max(0f, _time - shrinkSec);
                var splitU = splitSec <= 0.0001f ? 1f : Mathf.Clamp(splitT / splitSec, 0f, 1f);
                splitU = splitU * splitU * (3f - 2f * splitU);
                var sep = _introSplitSep * splitU;
                var sepB = _introSplitSepB * splitU;
                _real.Place(0f, 0f);
                _phantom.Place(sep.X, sep.Y);
                if (_phantomB != null && _phantomB.IsValid)
                    _phantomB.Place(sepB.X, sepB.Y);
                var fade = 1f - splitU;
                _real.SetFogAlpha(fade);
                _real.SetTelegraphFlash(fade);
                _phantom.SetFogAlpha(0f);
                _phantom.SetGhostAlpha(Mathf.Lerp(1f, PhantomRestAlpha, splitU));
                _phantom.SetTelegraphFlash(fade);
                if (_phantomB != null && _phantomB.IsValid)
                {
                    _phantomB.SetFogAlpha(0f);
                    _phantomB.SetGhostAlpha(Mathf.Lerp(1f, PhantomRestAlpha, splitU));
                    _phantomB.SetTelegraphFlash(fade);
                    _phantomB.UpdateShape();
                }
                _real.UpdateShape();
                _phantom.UpdateShape();

                if (splitU >= 0.999f)
                    FinishIntro();
                return;
            }

            PlaceAll();
        }

        private void StartIntroCompanion(DanmakuCeremonialBeastRig spawned)
        {
            _phantom = spawned;
            spawned.Lift(BeastZ);
            spawned.SetVisualScale(PhantomScale);
            spawned.SetFogAlpha(0f);
            spawned.SetGhostAlpha(1f);
        }

        /// <summary>
        /// d≥4: spawn second phantom upper-right of real (same |ΔX|, opposite ΔY vs lower-right phantom).
        /// </summary>
        private void TrySpawnUpperPhantom()
        {
            if (!_feintFinale || _phantomB != null)
                return;

            var spawned = _real.SpawnPhantom(Vector2.Zero);
            if (spawned == null || !spawned.IsValid)
            {
                Log($"phantom B spawn failed");
                return;
            }

            _phantomB = spawned;
            spawned.Lift(BeastZ);
            spawned.SetVisualScale(PhantomScale);
            spawned.SetFogAlpha(0f);
            spawned.SetGhostAlpha(1f);
            spawned.AttachPhantomLook();
            spawned.SetTelegraphFlash(1f);
            _introSplitSepB = new Vector2(
                _real.Bounds.Size.X * PhantomOffsetFracUpper.X,
                _real.Bounds.Size.Y * PhantomOffsetFracUpper.Y);
            spawned.Place(0f, 0f);
            Log($"phantom B spawn sepB=({_introSplitSepB.X:0.0},{_introSplitSepB.Y:0.0})");
        }

        private void FinishIntro()
        {
            if (_phantom != null && _phantom.IsValid)
            {
                // Bake tween end sep into phantom home so Place(0,0) sits at final offset.
                var sep = _introSplitSep;
                _phantom.ShiftHome(new Vector2(sep.X, sep.Y));
                _phantom.Place(0f, 0f);
            }

            if (_phantomB != null && _phantomB.IsValid)
            {
                var sepB = _introSplitSepB;
                _phantomB.ShiftHome(new Vector2(sepB.X, sepB.Y));
                _phantomB.Place(0f, 0f);
            }

            _real.SetVisualScale(PhantomScale);
            _real.SetFogAlpha(0f);
            _real.SetTelegraphFlash(0f);
            _real.SetGhostAlpha(1f);
            _phantom?.SetFogAlpha(0f);
            _phantom?.SetGhostAlpha(PhantomRestAlpha);
            _phantom?.SetTelegraphFlash(0f);
            _phantomB?.SetFogAlpha(0f);
            _phantomB?.SetGhostAlpha(PhantomRestAlpha);
            _phantomB?.SetTelegraphFlash(0f);
            _x = 0f;
            _y = 0f;
            // Final soul-height align once, lock Y, then seat X/sep only (TrySeat skips AlignPair).
            AlignPairToSoulHeight();
            _pairYLocked = true;
            TrySeat(force: true);
            PlaceAll();
            RollPhantomActors();
            _time = 0f;
            _phase = Phase.Telegraph;
            _phaseTime = 0f;
            Log($"phantom intro done companion={_phantom != null} companionB={_phantomB != null} t-reset");
        }

        private void TickTelegraph()
        {
            if (_cryClones)
            {
                TickCryTelegraph();
                return;
            }

            TrySeat(force: false);
            PlayDueFlashBells();
            ApplyFog(_time);
            if (_time < _flashEnd)
                return;

            ApplyFogRest();
            // 位移仍钉在第五闪淡完 + 15 帧。扬身只占这 15 帧里的最后 11 帧，Spine 加速，和 d=0/1/2 同一段前摇。
            var windupAt = _firstMoveAt - WindupSec;
            if (_time + 0.0001f < windupAt)
                return;

            // force:false -- with _pairYLocked, skip if already seated; no pre-flash Y snap.
            TrySeat(force: false);
            EnterWindup(_firstMoveAt);
        }

        private void TickWindup(float dt, Rect2 heart)
        {
            if (!IsFeintBeat())
                TrackY(dt, heart);
            if (_contactScheduled)
                ReplanMove(heart);

            // 扬身只加速到 ChargeWindupSec。路变短时起手会多等，多出来的时间奔跑循环仍是 1 倍。
            if (_time + 0.0001f >= _windupStartedAt + WindupSec)
                SetMotionChargePace(false);

            if (_time >= _moveAt)
                EnterCharge();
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
            var u = EaseOutCubic(_phaseTime / ChainFrameSec(RepelFrames));
            _x = Mathf.Lerp(_repelFrom, _repelTo, u);
            if (_phaseTime < ChainFrameSec(RepelFrames))
                return;

            _x = _repelTo;
            BeginReturnHome(thenWindup: !_cryClones && _chargeIndex < PhantomChargeCount && _contactScheduled);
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
            // id=62 d=1 zips home so the next flash can start. d=3/d≥4 keep ReturnSec.
            var homeSec = _cryClones ? ChainFrameSec(CryReturnFrames) : HomeReturnSec;
            var u = EaseInOutCubic(_phaseTime / homeSec);
            _x = Mathf.Lerp(_returnFromX, 0f, u);
            _y = Mathf.Lerp(_returnFromY, 0f, u);
            if (_phaseTime < homeSec)
                return;

            _x = 0f;
            _y = 0f;
            if (_cryClones)
            {
                FinishCryCharge();
                return;
            }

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
            SetMotionChargePace(true);
            _phase = Phase.Windup;
            _phaseTime = 0f;
            Log($"phantom windup body={BodyName(_motion)} idx={_chargeIndex} moveAt={moveAt:0.00} contact={(_contactScheduled ? _nextContactAt : -1f):0.00} t={_time:0.00}");
        }

        private void EnterCharge()
        {
            SetMotionChargePace(false);
            if (IsFeintBeat())
            {
                EnterFeint();
                return;
            }

            _phase = Phase.Charge;
            _phaseTime = 0f;
            _prevX = _x;
            Log($"phantom charge body={BodyName(_motion)} x={_x:0.0} y={_y:0.0} t={_time:0.00}");
        }

        private bool IsFeintBeat() =>
            _feintFinale && _chargeIndex == PhantomChargeCount - 1;

        private void EnterFeint()
        {
            _kiddingX = _x;
            _feintStopX = _x;
            _feintStartedAt = _time;
            _feintStarsSpawned = false;
            _feintStarsAt = -1f;
            _feintReturning = false;
            _phase = Phase.Feint;
            _phaseTime = 0f;
            _prevX = _x;
            Log($"phantom feint start kiddingX={_kiddingX:0.0} t={_time:0.00}");
        }

        private void TickFeint(float dt)
        {
            // 假动作不走进高度追踪：不拐向魂，玩家靠「有没有拐」读假动作。
            if (!_feintReturning)
            {
                _prevX = _x;
                _x -= ChargeSpeedPx * dt;
                PlaceAll();
                if (_time + 0.0001f < _feintStartedAt + ChainFrameSec(FeintDashFrames))
                    return;

                _feintStopX = _x;
                _feintReturning = true;
                _phaseTime = 0f;
                PlayFailBrake();
                SpawnFeintStars();
                _feintStarsAt = _time;
                Log($"phantom feint stop x={_feintStopX:0.0} starsHold={FeintStarsHoldSec:0.0}s t={_time:0.00}");
                return;
            }

            _phaseTime += dt;
            var returnSec = ChainFrameSec(FeintHomeReturnFrames);
            var u = returnSec <= 0.0001f ? 1f : Mathf.Clamp(_phaseTime / returnSec, 0f, 1f);
            u = 1f - (1f - u) * (1f - u);
            _x = Mathf.Lerp(_feintStopX, _kiddingX, u);
            PlaceAll();

            // 弹幕窗从放星起算至少 FeintStarsHoldSec；期间保持 Feint，避免过早 Done→EndSimulation 清掉星弹。
            var holdFrom = _feintStarsAt >= 0f ? _feintStarsAt : _feintStartedAt;
            if (_time + 0.0001f < holdFrom + FeintStarsHoldSec)
                return;

            _chargeIndex = PhantomChargeCount;
            _contactScheduled = false;
            BeginReturnHome(thenWindup: false);
        }

        private void SpawnFeintStars()
        {
            if (_feintStarsSpawned)
                return;
            _feintStarsSpawned = true;

            var field = _arena.BulletField;
            if (!IsFieldActive(field))
                return;

            // Real at feint stop, phantoms at home (PlaceAll). Charge/soul -X => behind = Bounds.End.X (+X).
            PlaceAll();
            if (!_real.IsValid)
                return;
            _real.UpdateShape();
            if (!TryBehindLocal(_real, out var realBehind))
                return;

            var anchors = new System.Collections.Generic.List<Vector2> { realBehind };
            if (_phantom != null && _phantom.IsValid)
            {
                _phantom.UpdateShape();
                if (TryBehindLocal(_phantom, out var phantomBehind))
                    anchors.Add(phantomBehind);
            }

            if (_phantomB != null && _phantomB.IsValid)
            {
                _phantomB.UpdateShape();
                if (TryBehindLocal(_phantomB, out var phantomBBehind))
                    anchors.Add(phantomBBehind);
            }

            var rng = DanmakuPatternRandom.Create("beast.plow-clones.star-layout");
            var starCount = DanmakuCeremonialBeastDeathStarBullet.StarCount;
            var counts = new int[anchors.Count];
            if (anchors.Count == 3)
            {
                // Each phantom rear [5,7]; remainder behind real (real gets 6..10 of 20).
                counts[1] = rng.Next(5, 8);
                counts[2] = rng.Next(5, 8);
                if (counts[1] + counts[2] > 14)
                    counts[2] = 14 - counts[1];
                counts[0] = starCount - counts[1] - counts[2];
            }
            else if (anchors.Count == 2)
            {
                counts[1] = rng.Next(7, 13);
                if (counts[1] > starCount)
                    counts[1] = starCount;
                counts[0] = starCount - counts[1];
            }
            else
            {
                counts[0] = starCount;
            }

            var assign = new int[starCount];
            var cursor = 0;
            for (var a = 0; a < anchors.Count; a++)
            {
                for (var k = 0; k < counts[a]; k++)
                    assign[cursor++] = a;
            }

            for (var i = starCount - 1; i > 0; i--)
            {
                var j = rng.Next(i + 1);
                (assign[i], assign[j]) = (assign[j], assign[i]);
            }

            var damage = Math.Max(1, _starDamage);
            var spawned = 0;
            var perAnchor = new int[anchors.Count];
            for (var i = 0; i < starCount; i++)
            {
                var ai = assign[i];
                var bullet = DanmakuCeremonialBeastDeathStarBullet.Create(
                    anchors[ai],
                    i,
                    PixelScale,
                    damage);
                if (field.SpawnAt(bullet, _enemy, "beast.plow-clones.star", (uint)i) != null)
                {
                    spawned++;
                    perAnchor[ai]++;
                }
            }

            Log($"phantom feint stars v5 count={spawned} anchors={anchors.Count} split=[{string.Join(",", perAnchor)}] realBehind=({realBehind.X:0.0},{realBehind.Y:0.0}) damage={damage} hold={FeintStarsHoldSec:0.0}s");
        }

        /// <summary>
        /// Interior-local point just behind a deer body (trailing Bounds.End.X + mid-Y + EmergeBehind pad).
        /// </summary>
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
                if (_cryClones)
                {
                    FinishCryCharge();
                    return;
                }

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

            // 假动作没有接触：_nextContactAt 就是开始位移的那一帧。
            var travel = IsFeintBeat() ? 0f : TravelTime(heart);
            var earliestMove = _time + WindupSec;
            if (_failGate >= 0f)
                earliestMove = Mathf.Max(earliestMove, _failGate + WindupSec);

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
            var travel = IsFeintBeat() ? 0f : TravelTime(heart);
            var idealMove = _nextContactAt - travel;
            var windupAt = idealMove - WindupSec;
            if (_failGate >= 0f)
                windupAt = Mathf.Max(windupAt, _failGate);
            else if (windupAt < _time)
                windupAt = _time;

            return windupAt;
        }

        private void ReplanMove(Rect2 heart)
        {
            var travel = IsFeintBeat() ? 0f : TravelTime(heart);
            var earliestMove = _windupStartedAt + WindupSec;
            if (_failGate >= 0f)
                earliestMove = Mathf.Max(earliestMove, _failGate + WindupSec);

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

            var idle = FirstIdleOverlap(heart);
            if (idle == null)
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
            var recover = ChainFrameSec(FailRecoverFrames);
            _failGate = _time + recover;
            ScheduleNext(recover);
            _bounceDr = ChainBounceHSpeedDr + _rng.Randf() * ChainBounceHSpeedRandomDr;
            _bounceDebt = 0f;
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            DanmakuOrangeSoulSounds.PlayCue("snd_punchmed", 1f, 0.75f);
            PlayFailBrake();
            _hits.Add(DanmakuBulletResolveAction.ResolveContactAsync(
                _player, _enemy, _failDamage, "beast.phantom.contact", (uint)_chargeIndex));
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
            if ((uint)gapIndex >= (uint)_betweenFrames.Length)
            {
                _contactScheduled = false;
                return;
            }

            var beat = ChainFrameSec(_betweenFrames[gapIndex]);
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
        /// 只闪即将冲的那一只。淡出窗口外回到休息值：真身雾 0、剪影关掉；分身雾回到 <see cref="PhantomRestAlpha"/>。
        /// 剪影和调色一起亮，不单靠雾着色器（Spine 经常不吃 <c>CanvasItem.Material</c>）。
        /// </summary>
        private void ApplyFog(float time)
        {
            var realA = 0f;
            var phantomGhostA = _phantom != null ? PhantomRestAlpha : 1f;
            var phantomGhostB = _phantomB != null ? PhantomRestAlpha : 1f;
            var realFlash = 0f;
            var phantomFlashA = 0f;
            var phantomFlashB = 0f;
            for (var i = 0; i < PhantomChargeCount; i++)
            {
                var fadeFrames = _feintFinale && i == PhantomChargeCount - 1
                    ? FeintFlashFadeFrames
                    : PhantomFadeFrames;
                var fade = ChainFrameSec(fadeFrames);
                if (fade <= 0.0001f)
                    continue;

                var u = (time - FlashOnset(i)) / fade;
                if (u < 0f || u >= 1f)
                    continue;

                var alpha = Mathf.Lerp(PhantomTelegraphFog, 0f, u);
                var weight = 1f - u;
                if (ChargesPhantom(i))
                {
                    var actor = PhantomForBeat(i);
                    if (actor != null && ReferenceEquals(actor, _phantomB))
                    {
                        phantomGhostB = Mathf.Lerp(PhantomRestAlpha, 1f, weight);
                        phantomFlashB = weight;
                    }
                    else
                    {
                        phantomGhostA = Mathf.Lerp(PhantomRestAlpha, 1f, weight);
                        phantomFlashA = weight;
                    }
                }
                else
                {
                    realA = alpha;
                    realFlash = weight;
                }
            }

            _real.SetFogAlpha(realA);
            _real.SetTelegraphFlash(realFlash);
            _phantom?.SetFogAlpha(0f);
            _phantom?.SetGhostAlpha(phantomGhostA);
            _phantom?.SetTelegraphFlash(phantomFlashA);
            _phantomB?.SetFogAlpha(0f);
            _phantomB?.SetGhostAlpha(phantomGhostB);
            _phantomB?.SetTelegraphFlash(phantomFlashB);
        }

        private void ApplyFogRest()
        {
            _real.SetFogAlpha(0f);
            _real.SetTelegraphFlash(0f);
            _real.SetGhostAlpha(1f);
            _phantom?.SetFogAlpha(0f);
            _phantom?.SetGhostAlpha(PhantomRestAlpha);
            _phantom?.SetTelegraphFlash(0f);
            _phantomB?.SetFogAlpha(0f);
            _phantomB?.SetGhostAlpha(PhantomRestAlpha);
            _phantomB?.SetTelegraphFlash(0f);
        }

        /// <summary>
        /// 真身 X 仍锁开场原站位，不往框心坐；竖直中心抬到和魂默认初始高度平齐；假身在真身右下方。
        /// 内底还在拉开时只重挂假身间距。待机动画本身不改站位。第一次起手时记一次结果。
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

            // After intro lock: never SeatPairInside — it rebases sep from offsetFrac and
            // teleports the phantom ~10px up-right off the tween-end seat.
            if (_pairYLocked)
            {
                _seatReady = true;
                _seatInterior = interior;
                if (force && !_seatLogged)
                {
                    _seatLogged = true;
                    _real.UpdateShape();
                    _phantom.UpdateShape();
                    var real = _real.Bounds;
                    var phantom = _phantom.Bounds;
                    Log($"seat locked (no SeatPair rebase) realCenter=({real.GetCenter().X:0.0},{real.GetCenter().Y:0.0}) phantomCenter=({phantom.GetCenter().X:0.0},{phantom.GetCenter().Y:0.0}) sep=({phantom.GetCenter().X - real.GetCenter().X:0.0},{phantom.GetCenter().Y - real.GetCenter().Y:0.0})");
                }

                return;
            }

            if (!_real.SeatPairInside(_phantom, interior, PhantomOffsetFrac))
                return;

            AlignPairToSoulHeight();
            _real.SeatPairInside(_phantom, interior, PhantomOffsetFrac);

            _seatReady = true;
            _seatInterior = interior;
            if (!force || _seatLogged)
                return;

            _seatLogged = true;
            _real.UpdateShape();
            _phantom.UpdateShape();
            var real2 = _real.Bounds;
            var phantom2 = _phantom.Bounds;
            Log($"seat interior=({interior.Position.X:0.0},{interior.Position.Y:0.0}) {interior.Size.X:0.0}x{interior.Size.Y:0.0} realCenter=({real2.GetCenter().X:0.0},{real2.GetCenter().Y:0.0}) realSize=({real2.Size.X:0.0}x{real2.Size.Y:0.0}) phantomCenter=({phantom2.GetCenter().X:0.0},{phantom2.GetCenter().Y:0.0}) sep=({phantom2.GetCenter().X - real2.GetCenter().X:0.0},{phantom2.GetCenter().Y - real2.GetCenter().Y:0.0}) soulY={HeartRect().GetCenter().Y:0.0}");
        }

        /// <summary>
        /// 真身包围盒竖直中心抬到和魂默认初始高度（当前逻辑心中心）大致平齐；假身跟同一位移，右下相对关系不变。
        /// </summary>
        /// <summary>
        /// 仅真身：把包围盒竖直中心抬到魂默认初始高度。intro 缩小过程中每帧调用，避免缩完再瞬移。
        /// </summary>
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

        private void AlignPairToSoulHeight()
        {
            if (_phantom == null || !_phantom.IsValid || !_real.IsValid)
                return;

            _real.Place(0f, 0f);
            _phantom.Place(0f, 0f);
            _phantomB?.Place(0f, 0f);
            _real.UpdateShape();
            _phantom.UpdateShape();
            _phantomB?.UpdateShape();
            if (_real.Bounds.Size.Y < 8f)
                return;

            var dy = HeartRect().GetCenter().Y - _real.Bounds.GetCenter().Y;
            if (Mathf.Abs(dy) < 0.5f)
                return;

            var lift = new Vector2(0f, dy);
            _real.ShiftHome(lift);
            _phantom.ShiftHome(lift);
            _phantomB?.ShiftHome(lift);
            _real.UpdateShape();
            _phantom.UpdateShape();
            _phantomB?.UpdateShape();
        }

        private static bool InteriorMoved(Rect2 a, Rect2 b) =>
            Mathf.Abs(a.Position.X - b.Position.X) > 0.5f
            || Mathf.Abs(a.Position.Y - b.Position.Y) > 0.5f
            || Mathf.Abs(a.Size.X - b.Size.X) > 0.5f
            || Mathf.Abs(a.Size.Y - b.Size.Y) > 0.5f;

        private void PlayDueFlashBells()
        {
            while (_flashBellsPlayed < PhantomChargeCount
                   && _time + 0.0001f >= FlashOnset(_flashBellsPlayed))
            {
                _flashBellsPlayed++;
                PlayFlashBell();
            }
        }

        private void RollPhantomActors()
        {
            _phantomActors = new DanmakuCeremonialBeastRig?[PhantomChargeCount];
            for (var i = 0; i < PhantomChargeCount; i++)
            {
                if ((uint)i >= (uint)_sequence.Length || !_sequence[i])
                    continue;

                _phantomActors[i] = PickRandomLivingPhantom();
            }

            Log($"phantom actors rolled B={_phantomB != null && _phantomB.IsValid}");
        }

        private DanmakuCeremonialBeastRig? PickRandomLivingPhantom()
        {
            DanmakuCeremonialBeastRig? a = _phantom != null && _phantom.IsValid ? _phantom : null;
            DanmakuCeremonialBeastRig? b = _phantomB != null && _phantomB.IsValid ? _phantomB : null;
            if (a == null)
                return b;
            if (b == null)
                return a;
            return _rng.RandiRange(0, 1) == 0 ? a : b;
        }

        private DanmakuCeremonialBeastRig? PhantomForBeat(int index)
        {
            if (_phantomActors != null
                && (uint)index < (uint)_phantomActors.Length
                && _phantomActors[index] != null
                && _phantomActors[index]!.IsValid)
                return _phantomActors[index];

            return _phantom != null && _phantom.IsValid ? _phantom : null;
        }

        private bool ChargesPhantom(int index) =>
            (uint)index < (uint)_sequence.Length
            && _sequence[index]
            && PhantomForBeat(index) != null;

        private DanmakuCeremonialBeastRig BodyForCharge(int index) =>
            ChargesPhantom(index) ? PhantomForBeat(index)! : _real;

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
            yield return _phantomB;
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
            _soul.StampActiveSoulColor();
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
            && (_phantom == null || _phantom.IsValid)
            && (_phantomB == null || _phantomB.IsValid)
            && (!_cryClones || CryRosterAlive());

        private void Cleanup()
        {
            ThawSpine();
            _chargePaceFast = false;
            _real.SetSpineTimeScale(1f);
            _phantom?.SetSpineTimeScale(1f);
            _phantomB?.SetSpineTimeScale(1f);
            DanmakuOrangeSoulGameplay.Hitstop = false;
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, 0f);
            _real.SetTelegraphFlash(0f);
            _phantom?.SetTelegraphFlash(0f);
            _phantomB?.SetTelegraphFlash(0f);
            // Drop death-star visuals before Restore so EndSimulation/QueueFree cannot race a disposed additive mat.
            var field = _arena.BulletField;
            if (IsFieldActive(field))
                field.RemoveByTypeId(DanmakuCeremonialBeastDeathStarBullet.TypeId);
            // Cry copies are SpawnPhantom nodes, not Rig._companion. Free them before the real body.
            ReleaseCryPhantoms();
            // B is not tracked as Rig._companion; free it before real Restore frees companion A.
            var b = _phantomB;
            _phantomB = null;
            b?.Restore();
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

        private string BodyName(DanmakuCeremonialBeastRig rig)
        {
            if (_phantomB != null && ReferenceEquals(rig, _phantomB))
                return "phantomB";
            if (_phantom != null && ReferenceEquals(rig, _phantom))
                return "phantomA";
            return "real";
        }
    }
}
