using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=61</c> 仪式兽横冲直撞。
/// <para>
/// <c>d=0</c> 教学：开局一个刚好包住红心的小框（和建筑师黄魂 CG 的框一样大），贴在玩家这边、竖直居中。
/// 鹿播原版冲撞动画从原位、原高度冲过来；正对着心的那截前缘离心还剩「一次冲刺 + 放慢期间要走的路」时，时间放慢、全屏压暗，
/// 心闪白、转成尖头朝右、变橙魂，框上方出现长按 Z 提示。变完交出操作的那一刻，前缘离心正好是一次满蓄冲刺的距离。
/// 橙魂冲刺撞上鹿：鹿播原版受伤动画被弹回原位，框立刻拉成橙魂扁框。一直不冲刺，鹿会慢慢顶上来，按意图伤害打中。
/// </para>
/// <para><c>d=1</c>：开局就是橙魂扁框，鹿冲一次，撞上与弹回同上。冲之前闪白，每下闪到最白播一次 <c>snd_bell</c>。</para>
/// <para>
/// <c>d=2</c> 连撞：开场框、黑幕、灰杆和橙色都走 <c>d=1</c> 这套，不重做。
/// 节拍和四次冲撞在 <c>DanmakuCeremonialBeastPlowPattern.Chain.cs</c>。每次冲完先回到开场站位。
/// </para>
/// <para>
/// <c>d=3</c> 分身：开场先播野兽咆哮（Cast），全身快速变白并缩到 0.5 倍，再分裂假身滑到右下、白叠层褪尽；其后没有慢动作和 Z 提示。分身常驻白雾 0.22。
/// 顺序和五次冲撞在 <c>DanmakuCeremonialBeastPlowPattern.Phantom.cs</c>。
/// </para>
/// <para>
/// <c>d≥4</c> 分身欺诈：站位与预告框架同 <c>d=3</c>，闪白顺序真真假假真、长短长短短；前四拍真冲（真、真、分身、分身），第五拍真身假动作 + 12 颗身后死亡星。实现见 <c>DanmakuCeremonialBeastPlowPattern.Phantom.cs</c> 的 <c>RunDifficulty4Async</c>。
/// </para>
/// <para>
/// 鹿的横向位置只由本 pattern 的一个变量决定，原版动画里的整体位移由 <see cref="DanmakuCeremonialBeastRig"/> 清掉。
/// 放慢用本 pattern 自己的时钟：鹿的位移、场上所有 Spine / 粒子、框内滚屏都按它走；心的 30 帧逻辑、蓄力、按键提示照常。
/// 碰撞用鹿真实画出来的网格，逐帧扫掠。
/// </para>
/// </summary>
internal static partial class DanmakuCeremonialBeastPlowPattern
{
    internal const int PatternId = 61;

    /// <summary>关键状态写 <c>[BBT plow]</c> 日志，调手感用。</summary>
    private const bool DebugLog = true;

    /// <summary>红心贴图 40px。</summary>
    private const float RedHeartPx = 40f;

    /// <summary>开局小框：和建筑师黄魂 CG 的框同一算法，心宽 + 两条边框（40 + 12×2 = 64）。</summary>
    internal static readonly Vector2 OpeningOuterSize = Vector2.One * (RedHeartPx + DanmakuArena.FrameBorderWidth * 2f);

    /// <summary>
    /// 开局小框外沿的一半。id=62 长按 Z 只用它做高度锚，不另画框，也不另存一份边长。
    /// </summary>
    internal static readonly float OpeningFrameHalf = OpeningOuterSize.X * 0.5f;

    /// <summary>小框左缘离玩家立绘右缘。</summary>
    private const float PlayerGapPx = 36f;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>原作冲撞速度 20 DR px / 逻辑帧，按心的 2 倍像素换成屏幕 px / 秒（1200）。</summary>
    private const float ChargeSpeedPx = 20f * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;

    private const float ChargeAccelSec = 0.18f;

    /// <summary>原版 <c>plow</c> 扬身是 18 逻辑帧（0.6 秒）。现在只用来换算缩短后的播放速度，不再干等这一段。</summary>
    private const int OriginalWindupFrames = 18;

    /// <summary>
    /// 从触发 <c>Plow</c> 到开始位移。<c>d=0</c> / <c>d=1</c> / <c>d=2</c> / <c>d=3</c> 都用这一段。
    /// 18 帧收成 11 帧（少约 39%）。这 11 帧里 Spine 按 <see cref="ChargeWindupAnimScale"/> 把同样的扬身播完，
    /// 位移开始时放回 1 倍。闪白和接触间隔不在这里。
    /// </summary>
    private const int ChargeWindupFrames = 11;

    private const float ChargeWindupSec = ChargeWindupFrames / DrFps;

    /// <summary>11 帧真实时间播完原来 18 帧的扬身。</summary>
    private const float ChargeWindupAnimScale = (float)OriginalWindupFrames / ChargeWindupFrames;

    /// <summary><c>d=1</c> 没有变身教学，冲之前鹿先闪两下白提醒（原作敌人攻击前的闪白），然后才扬身。</summary>
    private const float WarnSec = 0.6f;

    private const int WarnFlashes = 2;

    /// <summary>放慢后的时钟倍率。鹿每秒只挪约 42px，不冲刺大约 3.6 秒后顶到心。</summary>
    private const float SlowScale = 0.035f;

    private const float SlowEaseSec = 0.08f;

    // 红心变橙魂的节奏照建筑师黄魂 CG（Events/ArchitectYellowCg）：闪白 10 帧、停 0.45 秒、转 10 帧、停 14 帧、闪耀（siner 0→42，每秒 52）。
    // 全部真实时间。闪耀走完那一刻变橙魂、交出操作。

    private const float FlashWhiteSec = 10f / 30f;

    private const float FlashHoldSec = 0.45f;

    private const float TurnSec = 10f / 30f;

    private const float TurnHoldSec = 14f / 30f;

    private const float ShineSiner = 42f;

    private const float ShineSinerPerSec = 52f;

    private const float ShineRingSpread = 0.38f;

    private const float TurnStartSec = FlashWhiteSec + FlashHoldSec;

    private const float ShineStartSec = TurnStartSec + TurnSec + TurnHoldSec;

    /// <summary>放慢开始到交出操作的真实时间（约 2.39 秒）。</summary>
    private const float TransformSec = ShineStartSec + ShineSiner / ShineSinerPerSec;

    /// <summary>原作 <c>do_hitstop</c>：强冲刺 8 帧，否则 6 帧。</summary>
    private const int HitstopFrames = 6;

    private const int StrongHitstopFrames = 8;

    /// <summary>原作强冲刺的门槛：<c>abs(fakecamxspeedadditional) &gt; 13</c>。</summary>
    private const float StrongDashDr = 13f;

    /// <summary>拼刀成功给的 TP。d=0、d=1、d=2 一样，跟冲刺蓄了多少无关。</summary>
    private const float ParryTpPercent = 6f;

    private const float HitstopJitterPx = 4f * PixelScale;

    /// <summary>心被撞时鹿在接触点开始刹车，这么久内匀减速停下（多走约 70px）。</summary>
    private const float BrakeSec = 0.12f;

    private const float DimAlpha = 0.62f;

    private const float DimInSec = 0.12f;

    private const float DimOutSec = 0.3f;

    /// <summary>撞上之后退回原位的缓动，15 逻辑帧。这一段是击退本身，不缩短。</summary>
    private const float KnockbackSec = 0.5f;

    /// <summary>原作脚本按 30 帧/秒数帧；框的补间、开边都按真实时间换算。</summary>
    private const float DrFps = 30f;

    private const float ExpandWidthFrames = 12f;

    private const float ExpandSettleFrames = 4f;

    private const float ExpandHeightOvershoot = 1.1f;

    private const float ExpandSec = (ExpandWidthFrames + ExpandSettleFrames) / DrFps;


    private const float GapFrames = 4f;

    /// <summary>
    /// <c>d=0</c> / <c>d=1</c> 撞上之后，击退缓动之外还坐着的空档。
    /// 原来 1.1 秒（33 逻辑帧），收成 20 帧（少约 39%）。
    /// </summary>
    private const int AfterHitFrames = 20;

    private const float AfterHitSec = AfterHitFrames / DrFps;

    /// <summary>
    /// 冲完回到开场站位的缓动。原来 0.9 秒（27 逻辑帧），收成 16 帧（少约 41%）。
    /// <c>d=0</c> / <c>d=1</c> 没撞上、<c>d=2</c>、<c>d=3</c> 共用。仍缓动回位，不瞬移。
    /// 不改 <c>plow_end</c> 的播放速度。
    /// </summary>
    private const int ReturnHomeFrames = 16;

    private const float ReturnSec = ReturnHomeFrames / DrFps;

    /// <summary>
    /// <c>d=0</c> / <c>d=1</c> 没撞上，回位缓动之后还坐着的空档。
    /// 原来 0.6 秒（18 逻辑帧），收成 11 帧。
    /// </summary>
    private const int AfterMissFrames = 11;

    private const float AfterMissSec = AfterMissFrames / DrFps;

    /// <summary>出了意外也不会卡住回合。</summary>
    private const float MaxRunSec = 14f;

    /// <summary>橙魂心画 40×40，半宽 20。</summary>
    private const float HeartHalfPx = DanmakuOrangeSoulAssets.HeartSourceSize * PixelScale * 0.5f;

    /// <summary>暗幕的绝对层级。原版 UI 都在 0 附近，压得住。</summary>
    private const int DimZ = 3000;

    /// <summary>暗幕期间战斗框（连同心）抬到暗幕上面。</summary>
    private const int ArenaOverDimZ = DimZ + 1;

    private const int BeastZ = DimZ + 10;

    /// <summary>打击特效在暗幕、框和鹿之上。</summary>
    private const int FxZ = DimZ + 12;

    private const int PromptZ = DimZ + 20;

    private const float PromptGapPx = 30f;

    private const float TipRight = -Mathf.Pi * 0.5f;

    private const string PlowSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

    private const string PlowEndSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow_end";

    /// <summary>
    /// 满蓄一次冲刺比平时多推的距离，屏幕 px（约 152.5）。按 <see cref="DanmakuOrangeSoulGameplay"/> 推镜头冲刺的公式算出来。
    /// </summary>
    internal static readonly float DashDistancePx =
        ComputeDashDistanceDr(DanmakuOrangeSoulGameplay.ChargeFull) * PixelScale;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, tutorial: !DanmakuOrangeSoulGameplay.IsActive);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, tutorial: false);

    /// <summary>开框前请求 <c>d=0</c> 的小框，摆到玩家右边、屏幕竖直正中。框还没建也能算。</summary>
    internal static void RequestOpeningBox(Creature beast)
    {
        _ = beast;
        if (TryComputeOpeningOffset(out var offset))
            DanmakuArenaHost.RequestOuterSize(OpeningOuterSize, layoutOffset: offset, allowTight: true);
        else
            DanmakuArenaHost.RequestOuterSize(OpeningOuterSize, allowTight: true);
    }

    internal static void Log(FormattableString message)
    {
        if (DebugLog)
            MainFile.Logger.Info("[BBT plow] " + FormattableString.Invariant(message));
    }

    private static async Task RunAsync(MonsterModel enemy, int damagePerBullet, bool tutorial)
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
            Log($"skip: player={player != null} rig={rig != null}");
            await DanmakuFrameWait.WaitSecondsAsync(0.5f);
            return;
        }

        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            var run = new PlowRun(arena, soul, enemy, player, rig, Math.Max(1, damagePerBullet), tutorial);
            await run.RunAsync();
        }
        finally
        {
            rig.Restore();
        }
    }

    private static bool TryComputeOpeningOffset(out Vector2 offset)
    {
        offset = Vector2.Zero;
        var room = NCombatRoom.Instance;
        if (room == null)
            return false;

        var viewport = room.GetViewportRect().Size;
        var me = LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState())?.Creature;
        var playerNode = me == null ? null : room.GetCreatureNode(me);
        var playerRight = playerNode != null && GodotObject.IsInstanceValid(playerNode)
            ? playerNode.Visuals.Bounds.GetGlobalRect().End.X
            : viewport.X * 0.3f;

        var centerGlobal = new Vector2(playerRight + PlayerGapPx + OpeningFrameHalf, viewport.Y * 0.5f);
        var centerRoom = room.GetGlobalTransform().AffineInverse() * centerGlobal;
        offset = DanmakuArena.ComputeLayoutOffsetForCenter(viewport, OpeningOuterSize, centerRoom);
        return true;
    }

    private static Creature? FindPlayerCreature(DanmakuSoul soul)
    {
        if (soul.BoundPlayerNetId is not ulong netId)
            return null;

        var state = CombatManager.Instance?.DebugOnlyGetState();
        return state?.Players.FirstOrDefault(p => p.NetId == netId)?.Creature;
    }

    /// <summary>
    /// 镜像 <see cref="DanmakuOrangeSoulGameplay"/> 推镜头冲刺：松手那帧 <c>additional = -(2+蓄力)</c>，
    /// 之后每逻辑帧 <c>dashTimer+1</c>、<c>additional = lerp(additional, 0, dashTimer/(4+蓄力))</c>，到 <c>≥ -1</c> 收住。
    /// 累加的就是这次冲刺比平时多推的 DR 像素。满蓄 16 约 76.3，点按约 29.7。
    /// </summary>
    private static float ComputeDashDistanceDr(float chargeTimer)
    {
        var additional = -(2f + chargeTimer);
        var target = 4f + chargeTimer;
        var timer = 0f;
        var sum = 0f;
        for (var i = 0; i < 256; i++)
        {
            timer += 1f;
            additional = Mathf.Lerp(additional, 0f, timer / target);
            if (additional >= -1f)
                break;

            sum -= additional;
        }

        return sum;
    }

    /// <summary>放慢时钟：<see cref="SlowEaseSec"/> 内按 smoothstep 从 1 降到 <see cref="SlowScale"/>。</summary>
    private static float SlowClock(float t)
    {
        var u = Mathf.Clamp(t / SlowEaseSec, 0f, 1f);
        return 1f - (1f - SlowScale) * u * u * (3f - 2f * u);
    }

    /// <summary><see cref="SlowClock"/> 从 0 积到 t，就是这段时间里鹿按原速要走的「秒数」。</summary>
    private static float SlowIntegral(float t)
    {
        t = Mathf.Max(0f, t);
        if (t <= SlowEaseSec)
        {
            var u = t / SlowEaseSec;
            return t - (1f - SlowScale) * SlowEaseSec * (u * u * u - 0.5f * u * u * u * u);
        }

        return SlowEaseSec * (1f + SlowScale) * 0.5f + SlowScale * (t - SlowEaseSec);
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp(t, 0f, 1f), 3f);

    private static float EaseInOutCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
    }

    /// <summary>
    /// 扬身期间把 Spine 调到 <see cref="ChargeWindupAnimScale"/>，结束时放回 1。
    /// 只在开关那一下调，不每帧取动画状态。放慢期间别再调。
    /// </summary>
    private static void SetChargePace(DanmakuCeremonialBeastRig rig, ref bool armed, bool fast)
    {
        if (fast)
        {
            armed = true;
            rig.SetSpineTimeScale(ChargeWindupAnimScale);
            return;
        }

        if (!armed)
            return;

        armed = false;
        rig.SetSpineTimeScale(1f);
    }

    /// <summary>
    /// 闪白那一拍播 <c>audios/sounds/snd_bell</c>，和这招里其它原作音效同一条 <see cref="DanmakuOrangeSoulSounds.PlayCue"/>。
    /// 每下一次，音量 1、音高 1。
    /// </summary>
    private static void PlayFlashBell() => DanmakuOrangeSoulSounds.PlayCue("snd_bell", 1f, 1f);

    private enum Stage
    {
        Windup,
        Charge,
        Slow,
        Released,
        Hitstop,
        Recoil,
        Brake,
        Return,
        Done,
    }

    /// <summary>一次横冲直撞的全部状态。所有改动都在 <see cref="Cleanup"/> 里还原。</summary>
    private sealed class PlowRun
    {
        private readonly DanmakuArena _arena;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly Creature _player;

        private readonly DanmakuCeremonialBeastRig _rig;

        private readonly int _damage;

        private readonly bool _tutorial;

        private readonly DanmakuCeremonialBeastHitFx _hitFx = new();

        private readonly RandomNumberGenerator _rng = new();

        private Stage _stage = Stage.Windup;

        /// <summary>鹿相对原位的横向位移（往左为负）。鹿的横向只看这一个数。</summary>
        private float _x;

        private float _prevX;

        private float _speed;

        /// <summary>本 pattern 的时钟倍率。管鹿和场景，不管心。</summary>
        private float _clock = 1f;

        private float _stageTime;

        private float _chargeTime;

        private float _runTime;

        private bool _control;

        private bool _controlDue;

        private bool _chargeStarted;

        /// <summary><c>d=1</c> 警告闪白已经响过几下。</summary>
        private int _warnBellsPlayed;

        /// <summary>扬身加速还没放回 1。</summary>
        private bool _chargePaceFast;

        /// <summary>放慢开始时前缘到闸线还差的距离；变身期间按时钟积分把这段路走完。</summary>
        private float _slowRemain;

        private float _fromX;

        private float _brakeSpeed;

        private int _hitstopFrames;

        private bool _strong;

        private Vector2 _jitter;

        private float _jitterClock;

        private bool _turnSoundPlayed;

        private bool _shineSoundPlayed;

        private bool _ownsScriptedMotion;

        private float _expandTime = -1f;

        private Vector2 _expandFromSize;

        private Vector2 _expandFromTopLeft;

        private Vector2 _expandToSize;

        private Vector2 _expandToTopLeft;

        /// <summary>小框里为了让心居中给可活动范围加的平移，补间时随宽度收掉。</summary>
        private Vector2 _expandShift;

        private float _gapTime = -1f;

        private bool _gapOpening;

        private float _gapFrom;

        private float _dimOutSec = DimOutSec;

        private SoulTransform? _transform;

        private DanmakuZHoldPrompt? _prompt;

        private DanmakuScreenDim? _dim;

        private float _dimWeight;

        private bool _dimFading;

        private bool _arenaLifted;

        private int _arenaZ;

        private bool _arenaZRelative;

        private DanmakuWorldSlowMotion? _slow;

        private Task? _hitTask;

        internal PlowRun(
            DanmakuArena arena,
            DanmakuSoul soul,
            MonsterModel enemy,
            Creature player,
            DanmakuCeremonialBeastRig rig,
            int damage,
            bool tutorial)
        {
            _arena = arena;
            _soul = soul;
            _enemy = enemy;
            _player = player;
            _rig = rig;
            _damage = damage;
            _tutorial = tutorial;
            _control = !tutorial;
            _rng.Randomize();
        }

        internal async Task RunAsync()
        {
            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            try
            {
                if (_tutorial)
                    PrepareOpeningBox();
                else
                    EnsureOrangeFrame();

                var box = _arena.Node.GetGlobalRect();
                Log($"start d={(_tutorial ? 0 : 1)} dash={DashDistancePx:0.0} transform={TransformSec:0.00}s box=({box.Position.X:0},{box.Position.Y:0} {box.Size.X:0}x{box.Size.Y:0}) heart=({HeartRect().GetCenter().X:0.0},{HeartRect().GetCenter().Y:0.0}) beast=({_rig.Bounds.Position.X:0},{_rig.Bounds.Position.Y:0} {_rig.Bounds.Size.X:0}x{_rig.Bounds.Size.Y:0})");
                _rig.Lift(BeastZ);
                if (_tutorial)
                    StartCharge();
                await LoopAsync();
                if (_hitTask != null)
                    await _hitTask;
            }
            finally
            {
                Cleanup();
                if (IsFieldActive(field))
                    field.EndSimulation();
            }
        }

        /// <summary>
        /// 小框：开框时没拿到请求（例如别的怪身上 <c>dm 61 0</c>）也在这里补上。
        /// 红心放到框正中、不让动，等变橙魂。
        /// </summary>
        private void PrepareOpeningBox()
        {
            if (!_arena.OuterSize.IsEqualApprox(OpeningOuterSize))
            {
                _arena.SetOuterSize(OpeningOuterSize, allowTight: true);
                if (TryComputeOpeningOffset(out var offset))
                    _arena.ApplyLayoutOffset(offset);
            }

            _soul.ScriptedMotion = true;
            _ownsScriptedMotion = true;
            _soul.Node.Position = _soul.PlayableBounds.GetCenter() - DanmakuSoul.HitboxSize * 0.5f;
        }

        /// <summary><c>d=1</c> 从别处进来时魂色可能不是橙魂，补成橙魂扁框。</summary>
        private void EnsureOrangeFrame()
        {
            if (DanmakuOrangeSoulGameplay.IsActive)
                return;

            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
            _soul.StampActiveSoulColor();
            DanmakuArenaHost.ExpandToOrangeFrame();
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
        }

        private async Task LoopAsync()
        {
            while (_stage != Stage.Done)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _runTime += dt;
                if (!IsAlive() || _runTime > MaxRunSec)
                {
                    Log($"stop stage={_stage} alive={IsAlive()} t={_runTime:0.00}");
                    return;
                }

                var heart = HeartRect();
                _prevX = _x;
                _stageTime += dt;
                switch (_stage)
                {
                    case Stage.Windup:
                        TickWindup();
                        break;
                    case Stage.Charge:
                        _chargeTime += dt;
                        _speed = ChargeSpeedPx * Mathf.Clamp(_chargeTime / ChargeAccelSec, 0.15f, 1f);
                        _x -= (_speed + DashPushPxPerSec()) * dt;
                        break;
                    case Stage.Slow:
                        TickSlow(dt);
                        break;
                    case Stage.Released:
                        _x -= (ChargeSpeedPx + DashPushPxPerSec()) * dt;
                        break;
                    case Stage.Hitstop:
                        TickHitstop(dt);
                        break;
                    case Stage.Recoil:
                        _x = Mathf.Lerp(_fromX, 0f, EaseOutCubic(_stageTime / KnockbackSec));
                        if (_stageTime >= KnockbackSec + AfterHitSec)
                            SetStage(Stage.Done);
                        break;
                    case Stage.Brake:
                        TickBrake(dt);
                        break;
                    case Stage.Return:
                        _x = Mathf.Lerp(_fromX, 0f, EaseInOutCubic(_stageTime / ReturnSec));
                        if (_stageTime >= ReturnSec + AfterMissSec)
                            SetStage(Stage.Done);
                        break;
                }

                _rig.Place(_x, _stage == Stage.Hitstop ? _jitter : Vector2.Zero);
                _rig.UpdateShape();
                if (_controlDue)
                    GiveControl();

                switch (_stage)
                {
                    case Stage.Charge when !_control:
                        CheckSlowTrigger(heart);
                        break;
                    case Stage.Charge or Stage.Slow or Stage.Released when _control:
                        TestContact(HeartRect());
                        break;
                }

                ApplyClock();
                TickGap(dt);
                TickExpand(dt);
                TickDim(dt);
                TickPrompt(dt);
                _hitFx.Tick(dt);
            }
        }

        private void StartCharge()
        {
            _chargeStarted = true;
            _rig.PlayCharge();
            SfxCmd.Play(PlowSfx);
            SetChargePace(_rig, ref _chargePaceFast, true);
        }

        /// <summary>
        /// <c>d=1</c>：先闪白警告 <see cref="WarnSec"/>，每下闪到最白播一次 <c>snd_bell</c>，再扬身 <see cref="ChargeWindupSec"/>，然后冲。
        /// <c>d=0</c> 没有这轮闪白，进循环前已经 <see cref="StartCharge"/>。
        /// </summary>
        private void TickWindup()
        {
            if (!_chargeStarted)
            {
                var u = Mathf.Clamp(_stageTime / WarnSec, 0f, 1f);
                _rig.SetFlash(Mathf.Abs(Mathf.Sin(u * WarnFlashes * Mathf.Pi)));
                PlayDueWarnBells();
                if (_stageTime < WarnSec)
                    return;

                _rig.SetFlash(0f);
                _stageTime = 0f;
                StartCharge();
                Log($"warned t={_runTime:0.00}");
                return;
            }

            if (_stageTime < ChargeWindupSec)
                return;

            SetChargePace(_rig, ref _chargePaceFast, false);
            SetStage(Stage.Charge);
        }

        /// <summary>两下正弦各在正中最白，到点各响一次。</summary>
        private void PlayDueWarnBells()
        {
            var slice = WarnSec / WarnFlashes;
            while (_warnBellsPlayed < WarnFlashes
                   && _stageTime + 0.0001f >= (_warnBellsPlayed + 0.5f) * slice)
            {
                _warnBellsPlayed++;
                PlayFlashBell();
            }
        }

        /// <summary>
        /// 放慢触发：正对着心的前缘离心 ≤ 一次冲刺 + 变身期间按放慢时钟要走的路。
        /// 这样变身走完、交出操作的那一刻正好停在闸线上。
        /// </summary>
        private void CheckSlowTrigger(Rect2 heart)
        {
            var gap = LeadGap(heart);
            var travel = _speed * SlowIntegral(TransformSec);
            if (gap > DashDistancePx + travel)
                return;

            _slowRemain = Mathf.Max(0f, gap - DashDistancePx);
            SetStage(Stage.Slow);
            BeginSlowPresentation();
            Log($"slow gap={gap:0.0} predictedTravel={travel:0.0} remain={_slowRemain:0.0} speed={_speed:0}");
        }

        private void TickSlow(float dt)
        {
            if (!_control)
            {
                _clock = SlowClock(_stageTime);
                var t = Mathf.Min(_stageTime, TransformSec);
                ApproachGate(GateTargetGap(t));
                TickTransform(_stageTime);
                if (_stageTime >= TransformSec)
                    _controlDue = true;
                return;
            }

            _clock = SlowScale;
            _x -= (ChargeSpeedPx * _clock + DashPushPxPerSec()) * dt;
            if (!DanmakuOrangeSoulGameplay.IsDashing)
                return;

            Log($"dash gap={LeadGap(HeartRect()):0.0} push={DanmakuOrangeSoulGameplay.DashPushDr:0.0}dr t={_runTime:0.00}");
            RestoreClock();
            _prompt?.Retire();
            OpenRightEdge(true);
            SetStage(Stage.Released);
        }

        /// <summary>变身第 t 秒时前缘该离心多远：从触发时的距离沿放慢时钟的积分收到正好一次冲刺。</summary>
        private float GateTargetGap(float t) => DashDistancePx + _slowRemain * (1f - SlowIntegral(t) / SlowIntegral(TransformSec));

        /// <summary>
        /// 闭环逼近闸线：按这一帧的真实姿势量前缘，把鹿放到目标距离上。
        /// 冲撞动画本身会让头和角往前探（上次实测漂了 54px），只按位移曲线走会越过闸线、交出操作时再被拉回去，看着像鹿弹回去。
        /// 这里只许往前（往左）走、不许后退，所以姿势往前探时鹿就停着等。
        /// </summary>
        private void ApproachGate(float targetGap)
        {
            _rig.Place(_x);
            _rig.UpdateShape();
            var gap = LeadGap(HeartRect());
            _x = Mathf.Min(_x, _x - (gap - targetGap));
        }

        /// <summary>变身的画面和音效，节奏同建筑师黄魂 CG。</summary>
        private void TickTransform(float t)
        {
            _transform?.Apply(t);
            if (!_turnSoundPlayed && t >= TurnStartSec)
            {
                _turnSoundPlayed = true;
                DanmakuTutorialSounds.PlayNoise();
            }

            if (!_shineSoundPlayed && t >= ShineStartSec)
            {
                _shineSoundPlayed = true;
                DanmakuCombatSounds.PlayGreatShine(0.8f);
                DanmakuCombatSounds.PlayGreatShine(1f);
                DanmakuTutorialSounds.PlayClosetImpact();
            }
        }

        /// <summary>变身走完：变橙魂，再把前缘精确放到闸线上（补掉帧长造成的零头），交出操作。</summary>
        private void GiveControl()
        {
            _controlDue = false;
            BecomeOrange();
            var heart = HeartRect();
            var before = LeadGap(heart);
            // 只许往前补（离得比一次冲刺远时补上零头），绝不往回拉。
            if (before > DashDistancePx)
                _x -= before - DashDistancePx;
            _rig.Place(_x);
            _rig.UpdateShape();
            var after = LeadGap(heart);
            Log($"control gap={after:0.00} (dash={DashDistancePx:0.00}, before snap {before:0.00}) band={_rig.TryLeadInBand(heart.Position.Y, heart.End.Y, out _)} t={_runTime:0.00}");
        }

        /// <summary>
        /// 扫掠判定：这一帧鹿往左走了 s，相当于心相对鹿往右扫了 s，把心的矩形往右拉长 s 再和鹿的网格求交，快也穿不过去。
        /// 撞上时把鹿退回到刚好碰到的位置，鹿不会再往心里多走。
        /// </summary>
        private void TestContact(Rect2 heart)
        {
            var step = _prevX - _x;
            var swept = step > 0f ? new Rect2(heart.Position, heart.Size + new Vector2(step, 0f)) : heart;
            if (_rig.Overlaps(swept, out var tested))
            {
                var dashing = DanmakuOrangeSoulGameplay.IsDashing;
                var push = DanmakuOrangeSoulGameplay.DashPushDr;
                var back = FirstContactBackoff(heart, step);
                _x += back;
                _rig.Place(_x);
                _rig.UpdateShape();
                var lead = _rig.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead) ? bandLead : _rig.Bounds.Position.X;
                var center = heart.GetCenter();
                // 原作 last_hit_x = mean(敌人 x + 20, 心 x + 10)：敌人前缘往里 20 DR 像素和心中心的中点。
                var point = new Vector2((lead + 20f * PixelScale + center.X) * 0.5f, center.Y);
                Log($"hit dashing={dashing} push={push:0.0}dr step={step:0.0} back={back:0.0} tested={tested} lead={lead:0.0} heart=({heart.Position.X:0.0},{heart.Position.Y:0.0} {heart.Size.X:0}x{heart.Size.Y:0}) point=({point.X:0.0},{point.Y:0.0}) t={_runTime:0.00}");
                if (dashing)
                    OnRepelled(point, push);
                else
                    OnStruck();
                return;
            }

            if (_rig.Bounds.End.X < heart.Position.X)
            {
                Log($"miss passed without contact tested={tested} heart=({heart.Position.X:0.0},{heart.Position.Y:0.0}) beast=({_rig.Bounds.Position.X:0},{_rig.Bounds.Position.Y:0}..{_rig.Bounds.End.X:0},{_rig.Bounds.End.Y:0})");
                EndSlowPresentation();
                OpenRightEdge(false);
                BeginBrake(ChargeSpeedPx);
            }
        }

        /// <summary>
        /// 这一帧鹿从 <c>x + step</c> 走到 <c>x</c>，找第一次碰到心时离当前位置还差多少（≥0）。
        /// 鹿只平移，等价于把心往左挪同样的距离再测；先 16 段粗找，再二分 8 次。
        /// </summary>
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

        /// <summary>
        /// 冲刺撞开：照原作 <c>do_hit_event</c> 出特效、<c>snd_swing</c>，鹿播原版受伤，顿帧 6/8 帧（心和鹿都停住，鹿抖），
        /// 顿帧完 <c>snd_punchheavythunder</c>（音高 1.2），强冲刺再加 <c>snd_parry_fast_nodelay</c>，然后弹回。
        /// </summary>
        private void OnRepelled(Vector2 point, float pushDr)
        {
            _fromX = _x;
            _strong = pushDr > StrongDashDr;
            DanmakuTensionPoints.AddPercent(ParryTpPercent, _soul.BoundPlayerNetId);
            EndSlowPresentation();
            // 教学里暗幕留到框拉开时一起淡出。
            if (_tutorial)
                _dimFading = false;
            _rig.PlayHurt();
            _rig.SetSpineTimeScale(0f);
            DanmakuOrangeSoulSounds.PlayCue("snd_swing", 1f, 1f);
            if (NCombatRoom.Instance is { } room)
                _hitFx.Play(room, point, _strong, FxZ);

            NGame.Instance?.ScreenShake(_strong ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
            _hitstopFrames = _strong ? StrongHitstopFrames : HitstopFrames;
            _jitterClock = 0f;
            DanmakuOrangeSoulGameplay.Hitstop = true;
            SetStage(Stage.Hitstop);
            Log($"repelled strong={_strong} hitstop={_hitstopFrames}f tp=+{ParryTpPercent:0}%");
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

            if (_stageTime < _hitstopFrames / DanmakuOrangeSoulGameplay.LogicFps)
                return;

            _jitter = Vector2.Zero;
            DanmakuOrangeSoulGameplay.Hitstop = false;
            _rig.SetSpineTimeScale(1f);
            DanmakuOrangeSoulSounds.PlayCue("snd_punchheavythunder", 1f, 1.2f);
            if (_strong)
                DanmakuOrangeSoulSounds.PlayCue("snd_parry_fast_nodelay", 1f, 1f);
            SfxCmd.Play(PlowEndSfx);
            if (_tutorial)
                ExpandToOrangeBox();
            SetStage(Stage.Recoil);
        }

        /// <summary>没冲刺被撞：扣血，鹿就在接触点开始刹车（原版收步动画），停下后退回原位。</summary>
        private void OnStruck()
        {
            Log($"struck damage={_damage} t={_runTime:0.00}");
            EndSlowPresentation();
            OpenRightEdge(false);
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            DanmakuOrangeSoulSounds.PlayCue("snd_punchmed", 1f, 0.75f);
            _hitTask = DanmakuBulletResolveAction.ResolveContactAsync(_player, _enemy, _damage, "beast.plow.contact", 0);
            BeginBrake(ChargeSpeedPx);
        }

        private void BeginBrake(float speed)
        {
            _brakeSpeed = speed;
            _rig.PlayEndCharge();
            SetStage(Stage.Brake);
        }

        private void TickBrake(float dt)
        {
            var u = Mathf.Clamp(_stageTime / BrakeSec, 0f, 1f);
            _x -= _brakeSpeed * (1f - u) * dt;
            if (u < 1f)
                return;

            _fromX = _x;
            SetStage(Stage.Return);
        }

        /// <summary>放慢开始：心开始变身、全屏压暗（框和心抬到暗幕上面）、场景里会动的东西记下来准备放慢。</summary>
        private void BeginSlowPresentation()
        {
            // 放慢会把此刻的 Spine 速度记成基准。扬身加速必须已经放回 1。
            SetChargePace(_rig, ref _chargePaceFast, false);
            DanmakuOrangeSoulSounds.PlayCue("snd_parry_fast_nodelay", 1f, 1f);
            _transform = SoulTransform.Create(_soul);
            if (_transform != null)
            {
                _soul.SetBuiltinSpriteVisible(false);
                _transform.Apply(0f);
            }

            var room = NCombatRoom.Instance;
            if (room == null)
                return;

            _dim = DanmakuScreenDim.Create(room, DimZ);
            _dimWeight = 0f;
            _dimFading = false;
            LiftArena();
            _slow = DanmakuWorldSlowMotion.Capture(room, _arena.Node, _dim.Node);
            Log($"slowmo captured={_slow.Count}");
        }

        /// <summary>闪耀走完那一刻：切橙魂、交出操作、出 Z 提示。心的位置不变。</summary>
        private void BecomeOrange()
        {
            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
            _soul.StampActiveSoulColor();
            if (_ownsScriptedMotion)
            {
                _soul.ScriptedMotion = false;
                _ownsScriptedMotion = false;
            }

            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            CenterOrangeInOpeningBox();
            // 小框里不铺灰杆，框拉成扁框后再从右边滚进来。
            if (_tutorial)
                DanmakuOrangeSoulScroll.Alpha = 0f;
            _transform?.Free();
            _transform = null;
            _prompt = DanmakuZHoldPrompt.Create(_arena.GetSoulTransitionParent(), PromptZ);
            PlacePrompt();
            _control = true;
        }

        /// <summary>
        /// 橙魂按原作把心锁在框宽的固定比例处，放进 40px 宽的小框会探出右边框。
        /// 小框阶段把心的可活动范围整体平移，让锁定位置正好落在框中心；框拉大时 <c>SetOuterSize</c> 会重设范围。
        /// </summary>
        private void CenterOrangeInOpeningBox()
        {
            var bounds = _soul.PlayableBounds;
            var heartCenter = _soul.Node.Position + DanmakuSoul.HitboxSize * 0.5f;
            var shift = bounds.GetCenter() - heartCenter;
            if (shift.LengthSquared() < 0.01f)
                return;

            _soul.ConfigurePlayableBounds(new Rect2(bounds.Position + shift, bounds.Size));
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
        }

        /// <summary>撞开、被撞或擦过之后：时钟回 1，提示淡出，暗幕淡出，没走完的变身直接收尾。</summary>
        private void EndSlowPresentation()
        {
            RestoreClock();
            _prompt?.Retire();
            _dimFading = true;
            if (!_control && _tutorial)
                BecomeOrange();
        }

        private void ApplyClock()
        {
            _slow?.Apply(_clock);
            DanmakuOrangeSoulGameplay.WorldTimeScale = _clock;
        }

        private void RestoreClock()
        {
            _clock = 1f;
            _slow?.Restore();
            _slow = null;
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
        }

        private void TickDim(float dt)
        {
            if (_dim == null)
                return;

            _dimWeight = _dimFading
                ? _dimWeight - dt / _dimOutSec
                : Mathf.Min(1f, _dimWeight + dt / DimInSec);
            if (_dimFading && _dimWeight <= 0f)
            {
                FreeDim();
                return;
            }

            _dim.Tick(DimAlpha * Mathf.SmoothStep(0f, 1f, _dimWeight));
        }

        private void LiftArena()
        {
            if (_arenaLifted || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            _arenaZ = _arena.Node.ZIndex;
            _arenaZRelative = _arena.Node.ZAsRelative;
            _arena.Node.ZAsRelative = false;
            _arena.Node.ZIndex = ArenaOverDimZ;
            _arenaLifted = true;
        }

        private void FreeDim()
        {
            _dim?.Free();
            _dim = null;
            if (!_arenaLifted)
                return;

            _arenaLifted = false;
            if (!GodotObject.IsInstanceValid(_arena.Node))
                return;

            _arena.Node.ZIndex = _arenaZ;
            _arena.Node.ZAsRelative = _arenaZRelative;
        }

        /// <summary>
        /// 撞开后框拉成橙魂扁框，照原作的节奏补间（30 帧/秒）：宽度和位置 12 帧缓出，高度同时冲到 1.1 倍、再 4 帧回落；
        /// 边框从方框 12px 渐变到橙魂 6px，左边淡掉（右边早已打开），暗幕同步淡出；拉完灰杆从右边随滚屏铺进来。
        /// 心跟着框走：每帧按当前框重放到橙魂出生点，小框里为居中做的平移随宽度一起收掉。补间期间不跑心的移动。
        /// </summary>
        private void ExpandToOrangeBox()
        {
            _expandFromSize = _arena.OuterSize;
            _expandFromTopLeft = _arena.Node.Position;
            _expandToSize = _arena.ComputeOrangeSoulOuterSize();
            _expandToTopLeft = _arena.ComputeOrangeFrameTopLeft(_expandToSize);
            _expandShift = _soul.PlayableBounds.Position;
            if (_arena.RightEdgeOpen < 1f)
                OpenRightEdge(true);
            _soul.ScriptedMotion = true;
            _ownsScriptedMotion = true;
            _expandTime = 0f;
            DanmakuOrangeSoulScroll.Alpha = 0f;
            _dimFading = true;
            _dimOutSec = ExpandSec;
            Log($"expand from={_expandFromSize.X:0}x{_expandFromSize.Y:0} to={_expandToSize.X:0}x{_expandToSize.Y:0}");
        }

        private void TickExpand(float dt)
        {
            if (_expandTime < 0f || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            _expandTime += dt;
            var f = _expandTime * DrFps;
            if (f >= ExpandWidthFrames + ExpandSettleFrames)
            {
                FinishExpand();
                return;
            }

            var uw = EaseOutCubic(f / ExpandWidthFrames);
            var peakH = _expandToSize.Y * ExpandHeightOvershoot;
            var height = f < ExpandWidthFrames
                ? Mathf.Lerp(_expandFromSize.Y, peakH, uw)
                : Mathf.Lerp(peakH, _expandToSize.Y, Mathf.SmoothStep(0f, 1f, (f - ExpandWidthFrames) / ExpandSettleFrames));
            var size = new Vector2(Mathf.Lerp(_expandFromSize.X, _expandToSize.X, uw), height);
            var fromCenter = _expandFromTopLeft + _expandFromSize * 0.5f;
            var toCenter = _expandToTopLeft + _expandToSize * 0.5f;
            var center = fromCenter.Lerp(toCenter, uw);
            var thickness = Mathf.Lerp(DanmakuArena.FrameBorderWidth, DanmakuArena.OrangeFrameBorderWidth, uw);
            _arena.SetTweenFrame(size, center - size * 0.5f, thickness, 1f - uw);
            PlaceSoulInFrame(_expandShift * (1f - uw));
        }

        /// <summary>补间收尾：切成真正的橙魂扁框（层级修正一并做），心放回出生点，交还心的移动。</summary>
        private void FinishExpand()
        {
            if (_expandTime < 0f)
                return;

            _expandTime = -1f;
            DanmakuArenaHost.ExpandToOrangeFrame();
            PlaceSoulInFrame(Vector2.Zero);
            DanmakuOrangeSoulScroll.Restart();
            DanmakuOrangeSoulScroll.Alpha = 1f;
            if (_ownsScriptedMotion && GodotObject.IsInstanceValid(_soul.Node))
            {
                _soul.ScriptedMotion = false;
                _ownsScriptedMotion = false;
            }

            Log($"expanded outer={_arena.OuterSize.X:0}x{_arena.OuterSize.Y:0}");
        }

        private void PlaceSoulInFrame(Vector2 shift)
        {
            if (!GodotObject.IsInstanceValid(_soul.Node))
                return;

            if (shift != Vector2.Zero)
            {
                var bounds = _soul.PlayableBounds;
                _soul.ConfigurePlayableBounds(new Rect2(bounds.Position + shift, bounds.Size));
            }

            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
        }

        /// <summary>开局小框的右边：橙魂冲出去时 4 帧从中间往上下两端缩开；没撞开（被撞 / 擦过）再 4 帧合上。</summary>
        private void OpenRightEdge(bool open)
        {
            if (!_tutorial || _gapOpening == open && _gapTime >= 0f)
                return;

            if (!open && _arena.RightEdgeOpen <= 0f)
                return;

            _gapOpening = open;
            _gapFrom = _arena.RightEdgeOpen;
            _gapTime = 0f;
            Log($"edge {(open ? "open" : "close")}");
        }

        private void TickGap(float dt)
        {
            if (_gapTime < 0f || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            _gapTime += dt;
            var u = Mathf.Clamp(_gapTime * DrFps / GapFrames, 0f, 1f);
            _arena.SetRightEdgeOpen(Mathf.Lerp(_gapFrom, _gapOpening ? 1f : 0f, EaseOutCubic(u)));
            if (u >= 1f)
                _gapTime = -1f;
        }
        private void TickPrompt(float dt)
        {
            if (_prompt == null)
                return;

            PlacePrompt();
            _prompt.Tick(dt, DanmakuOrangeSoulGameplay.IsChargeHeld, DanmakuOrangeSoulGameplay.Charge01);
            if (!_prompt.IsGone)
                return;

            _prompt.Free();
            _prompt = null;
        }

        private void PlacePrompt()
        {
            if (_prompt == null || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            var box = _arena.Node.GetGlobalRect();
            _prompt.SetAnchorGlobal(new Vector2(
                box.GetCenter().X,
                box.Position.Y - PromptGapPx - DanmakuZHoldPrompt.KeyHalfHeight));
        }

        private float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        /// <summary>心前缘到鹿「正对着心那一截」前缘的水平距离。心的高度上没有鹿时退回整只鹿的最左边。</summary>
        private float LeadGap(Rect2 heart)
        {
            var lead = _rig.TryLeadInBand(heart.Position.Y, heart.End.Y, out var bandLead)
                ? bandLead
                : _rig.Bounds.Position.X;
            return lead - heart.End.X;
        }

        /// <summary>心画出来的 40×40，中心是判定中心。</summary>
        private Rect2 HeartRect()
        {
            var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
            return new Rect2(center - Vector2.One * HeartHalfPx, Vector2.One * HeartHalfPx * 2f);
        }

        private void SetStage(Stage stage)
        {
            _stage = stage;
            _stageTime = 0f;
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
            RestoreClock();
            FinishExpand();
            DanmakuOrangeSoulScroll.Alpha = 1f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.ClearFrameOverrides();
            FreeDim();
            DanmakuOrangeSoulGameplay.Hitstop = false;
            if (_stage == Stage.Hitstop)
                _rig.SetSpineTimeScale(1f);
            SetChargePace(_rig, ref _chargePaceFast, false);
            _rig.Restore();
            _prompt?.Free();
            _prompt = null;
            _transform?.Free();
            _transform = null;
            _hitFx.Clear();
            if (GodotObject.IsInstanceValid(_soul.Node))
            {
                if (_ownsScriptedMotion)
                    _soul.ScriptedMotion = false;

                // 橙魂还在时由它收尾（阶段结束 Reset 会把内置心图放回来），这里只管没变成橙魂就中断的情况。
                if (!DanmakuOrangeSoulGameplay.IsActive)
                    _soul.SetBuiltinSpriteVisible(true);
            }

            _ownsScriptedMotion = false;
        }

        private bool IsFieldActive(DanmakuBulletField field)
        {
            if (DanmakuArenaHost.Arena?.BulletField != field)
                return false;

            var node = field.Node;
            return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
        }
    }

    /// <summary>
    /// 红心变橙魂的画面，挂在心节点下跟着心走，节奏同建筑师黄魂 CG：
    /// 红心闪白淡回（10 帧）→ 停 → 转成尖头朝右（10 帧）→ 停 → 换成橙心，两圈橙心光环一快一慢往外扩、淡掉（<c>great_shine</c>）。
    /// </summary>
    private sealed class SoulTransform
    {
        private readonly TextureRect _heart;

        private readonly ShaderMaterial _material;

        private readonly TextureRect? _ringFast;

        private readonly TextureRect? _ringSlow;

        private readonly Texture2D? _orange;

        private bool _shining;

        private SoulTransform(TextureRect heart, ShaderMaterial material, TextureRect? ringFast, TextureRect? ringSlow, Texture2D? orange)
        {
            _heart = heart;
            _material = material;
            _ringFast = ringFast;
            _ringSlow = ringSlow;
            _orange = orange;
        }

        internal static SoulTransform? Create(DanmakuSoul soul)
        {
            if (!soul.TryGetSpriteTexture(out var texture) || texture == null)
                return null;

            var material = new ShaderMaterial { Shader = WhiteMixShader };
            material.SetShaderParameter("white", 1f);
            var heart = MakeRect(soul, texture, 10, material);
            Fit(heart, texture.GetSize());
            var orange = DanmakuOrangeSoulAssets.HeartWhite(0);
            TextureRect? ringFast = null;
            TextureRect? ringSlow = null;
            if (orange != null)
            {
                ringSlow = MakeRect(soul, orange, 11, null);
                ringFast = MakeRect(soul, orange, 12, null);
                Fit(ringSlow, Vector2.One * HeartHalfPx * 2f);
                Fit(ringFast, Vector2.One * HeartHalfPx * 2f);
                ringSlow.Visible = false;
                ringFast.Visible = false;
            }

            return new SoulTransform(heart, material, ringFast, ringSlow, orange);
        }

        /// <summary><paramref name="t"/> 是变身开始后的真实秒数。</summary>
        internal void Apply(float t)
        {
            if (!GodotObject.IsInstanceValid(_heart))
                return;

            if (t < ShineStartSec)
            {
                _material.SetShaderParameter("white", Mathf.Clamp(1f - t / FlashWhiteSec, 0f, 1f));
                var turn = Mathf.Clamp((t - TurnStartSec) / TurnSec, 0f, 1f);
                _heart.Rotation = Mathf.Lerp(0f, TipRight, EaseOutCubic(turn));
                return;
            }

            if (!_shining)
            {
                _shining = true;
                if (_orange != null)
                {
                    _heart.Texture = _orange;
                    _heart.Material = null;
                    _heart.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
                    _heart.Rotation = 0f;
                    _heart.SelfModulate = DanmakuOrangeSoulAssets.GmOrange;
                    Fit(_heart, Vector2.One * HeartHalfPx * 2f);
                }
            }

            var siner = Mathf.Min((t - ShineStartSec) * ShineSinerPerSec, ShineSiner);
            Ring(_ringFast, 1f + (siner / 4f - 1f) * ShineRingSpread, 1.6f - siner / 16f, siner < ShineSiner);
            Ring(_ringSlow, 1f + (siner / 8f - 1f) * ShineRingSpread, 1.6f - siner / 24f, siner < ShineSiner);
        }

        internal void Free()
        {
            foreach (var node in new Node?[] { _heart, _ringFast, _ringSlow })
            {
                if (node != null && GodotObject.IsInstanceValid(node))
                    node.QueueFree();
            }
        }

        private static void Ring(TextureRect? ring, float scale, float alpha, bool visible)
        {
            if (ring == null || !GodotObject.IsInstanceValid(ring))
                return;

            ring.Visible = visible && alpha > 0f;
            ring.Scale = Vector2.One * scale;
            ring.Modulate = DanmakuOrangeSoulAssets.GmOrange with { A = Mathf.Clamp(alpha, 0f, 1f) };
        }

        private static TextureRect MakeRect(DanmakuSoul soul, Texture2D texture, int z, Material? material)
        {
            var rect = new TextureRect
            {
                Name = "PlowSoulTransform",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Material = material,
                ZIndex = z,
            };
            soul.Node.AddChildSafely(rect);
            return rect;
        }

        private static void Fit(TextureRect rect, Vector2 size)
        {
            rect.Size = size;
            rect.PivotOffset = size * 0.5f;
            rect.Position = DanmakuSoul.HitboxSize * 0.5f - size * 0.5f;
        }

        private static Shader WhiteMixShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                uniform float white = 0.0;
                void fragment() {
                    vec4 tex = texture(TEXTURE, UV);
                    COLOR = vec4(mix(tex.rgb, vec3(1.0), clamp(white, 0.0, 1.0)), tex.a) * COLOR;
                }
                """,
        };
    }
}
