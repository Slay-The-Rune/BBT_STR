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
/// <para><c>d=1</c>：开局就是橙魂扁框，鹿冲一次，撞上与弹回同上。</para>
/// <para>
/// 鹿的横向位置只由本 pattern 的一个变量决定，原版动画里的整体位移由 <see cref="DanmakuCeremonialBeastRig"/> 清掉。
/// 放慢用本 pattern 自己的时钟：鹿的位移、场上所有 Spine / 粒子、框内滚屏都按它走；心的 30 帧逻辑、蓄力、按键提示照常。
/// 碰撞用鹿真实画出来的网格，逐帧扫掠。
/// </para>
/// </summary>
internal static class DanmakuCeremonialBeastPlowPattern
{
    internal const int PatternId = 61;

    /// <summary>关键状态写 <c>[BBT plow]</c> 日志，调手感用。</summary>
    private const bool DebugLog = true;

    /// <summary>红心贴图 40px。</summary>
    private const float RedHeartPx = 40f;

    /// <summary>开局小框：和建筑师黄魂 CG 的框同一算法，心宽 + 两条边框（40 + 12×2 = 64）。</summary>
    internal static readonly Vector2 OpeningOuterSize = Vector2.One * (RedHeartPx + DanmakuArena.FrameBorderWidth * 2f);

    /// <summary>小框左缘离玩家立绘右缘。</summary>
    private const float PlayerGapPx = 36f;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>原作冲撞速度 20 DR px / 逻辑帧，按心的 2 倍像素换成屏幕 px / 秒（1200）。</summary>
    private const float ChargeSpeedPx = 20f * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;

    private const float ChargeAccelSec = 0.18f;

    /// <summary>原版 <c>plow</c> 前 0.6 秒是扬身蓄势，之后才往前冲。</summary>
    private const float WindupSec = 0.6f;

    /// <summary>放慢后的时钟倍率。鹿每秒只挪约 42px，不冲刺大约 3.6 秒后顶到心。</summary>
    private const float SlowScale = 0.035f;

    private const float SlowEaseSec = 0.08f;

    /// <summary>放慢后心闪白并转向用的真实时间，结束那一刻变橙魂、交出操作。</summary>
    private const float WhiteTurnSec = 0.18f;

    private const float OrangeFlashSec = 0.3f;

    private const float DimAlpha = 0.62f;

    private const float DimInSec = 0.12f;

    private const float DimOutSec = 0.3f;

    private const float KnockbackSec = 0.5f;

    private const float SoulSlideSec = 0.22f;

    private const float AfterHitSec = 0.9f;

    private const float MissOvershootPx = 220f;

    private const float ReturnSec = 0.9f;

    private const float AfterMissSec = 0.6f;

    /// <summary>出了意外也不会卡住回合。</summary>
    private const float MaxRunSec = 14f;

    /// <summary>橙魂心画 40×40，半宽 20。</summary>
    private const float HeartHalfPx = DanmakuOrangeSoulAssets.HeartSourceSize * PixelScale * 0.5f;

    /// <summary>暗幕的绝对层级。原版 UI 都在 0 附近，压得住。</summary>
    private const int DimZ = 3000;

    /// <summary>暗幕期间战斗框（连同心）抬到暗幕上面。</summary>
    private const int ArenaOverDimZ = DimZ + 1;

    private const int BeastZ = DimZ + 10;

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
        var rig = DanmakuCeremonialBeastRig.TryCreate(enemy);
        if (player == null || rig == null)
        {
            Log($"skip: player={player != null} rig={rig != null}");
            await DanmakuFrameWait.WaitSecondsAsync(0.5f);
            return;
        }

        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        var run = new PlowRun(arena, soul, enemy, player, rig, Math.Max(1, damagePerBullet), tutorial);
        await run.RunAsync();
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

        var centerGlobal = new Vector2(playerRight + PlayerGapPx + OpeningOuterSize.X * 0.5f, viewport.Y * 0.5f);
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

    private enum Stage
    {
        Windup,
        Charge,
        Slow,
        Released,
        Recoil,
        PassThrough,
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

        /// <summary>放慢开始时鹿的位置和到闸线还差的距离；变身期间按时钟积分把这段路走完。</summary>
        private float _slowFromX;

        private float _slowRemain;

        private float _fromX;

        private bool _ownsScriptedMotion;

        private float _slideTime = -1f;

        private Vector2 _slideFrom;

        private Vector2 _slideTo;

        private float _orangeFlashTime = -1f;

        private SoulFlash? _flash;

        private DanmakuZHoldPrompt? _prompt;

        private ImpactBurst? _burst;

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
                Log($"start d={(_tutorial ? 0 : 1)} dash={DashDistancePx:0.0} box=({box.Position.X:0},{box.Position.Y:0} {box.Size.X:0}x{box.Size.Y:0}) heart=({HeartRect().GetCenter().X:0.0},{HeartRect().GetCenter().Y:0.0}) beast=({_rig.Bounds.Position.X:0},{_rig.Bounds.Position.Y:0} {_rig.Bounds.Size.X:0}x{_rig.Bounds.Size.Y:0})");
                _rig.Lift(BeastZ);
                _rig.PlayCharge();
                SfxCmd.Play(PlowSfx);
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
                        if (_stageTime >= WindupSec)
                            SetStage(Stage.Charge);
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
                    case Stage.Recoil:
                        _x = Mathf.Lerp(_fromX, 0f, EaseOutCubic(_stageTime / KnockbackSec));
                        if (_stageTime >= KnockbackSec + AfterHitSec)
                            SetStage(Stage.Done);
                        break;
                    case Stage.PassThrough:
                        _x -= ChargeSpeedPx * dt;
                        break;
                    case Stage.Return:
                        _x = Mathf.Lerp(_fromX, 0f, EaseInOutCubic(_stageTime / ReturnSec));
                        if (_stageTime >= ReturnSec + AfterMissSec)
                            SetStage(Stage.Done);
                        break;
                }

                _rig.Place(_x);
                _rig.UpdateShape();
                if (_controlDue)
                    GiveControl(heart);

                switch (_stage)
                {
                    case Stage.Charge when !_control:
                        CheckSlowTrigger(heart);
                        break;
                    case Stage.Charge or Stage.Slow or Stage.Released when _control:
                        TestContact(heart);
                        break;
                    case Stage.PassThrough:
                        CheckPassedFar(heart);
                        break;
                }

                ApplyClock();
                TickDim(dt);
                TickSlide(dt);
                TickFlash(dt);
                TickPrompt(dt);
                _burst?.Tick(dt);
            }
        }

        /// <summary>
        /// 放慢触发：正对着心的前缘离心 ≤ 一次冲刺 + 变身期间按放慢时钟要走的路。
        /// 这样变身走完、交出操作的那一刻正好停在闸线上。
        /// </summary>
        private void CheckSlowTrigger(Rect2 heart)
        {
            var gap = LeadGap(heart);
            var travel = _speed * SlowIntegral(WhiteTurnSec);
            if (gap > DashDistancePx + travel)
                return;

            _slowFromX = _x;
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
                var t = Mathf.Min(_stageTime, WhiteTurnSec);
                _x = _slowFromX - _slowRemain * (SlowIntegral(t) / SlowIntegral(WhiteTurnSec));
                _flash?.SetTurn(EaseOutCubic(_stageTime / WhiteTurnSec), TipRight);
                if (_stageTime >= WhiteTurnSec)
                    _controlDue = true;
                return;
            }

            _clock = SlowScale;
            _x -= (ChargeSpeedPx * _clock + DashPushPxPerSec()) * dt;
            if (!DanmakuOrangeSoulGameplay.IsDashing)
                return;

            Log($"dash gap={LeadGap(HeartRect()):0.0} t={_runTime:0.00}");
            RestoreClock();
            _prompt?.Retire();
            SetStage(Stage.Released);
        }

        /// <summary>变身走完：把前缘精确放到闸线上（补掉帧长造成的零头），再变橙魂、交出操作。</summary>
        private void GiveControl(Rect2 heart)
        {
            _controlDue = false;
            BecomeOrange();
            heart = HeartRect();
            var before = LeadGap(heart);
            _x += DashDistancePx - before;
            _rig.Place(_x);
            _rig.UpdateShape();
            var after = LeadGap(heart);
            Log($"control gap={after:0.00} (dash={DashDistancePx:0.00}, before snap {before:0.00}) t={_runTime:0.00}");
        }

        /// <summary>
        /// 扫掠判定：这一帧鹿往左走了 s，相当于心相对鹿往右扫了 s，把心的矩形往右拉长 s 再和鹿的网格求交，快也穿不过去。
        /// </summary>
        private void TestContact(Rect2 heart)
        {
            var step = _prevX - _x;
            var swept = step > 0f ? new Rect2(heart.Position, heart.Size + new Vector2(step, 0f)) : heart;
            if (_rig.Overlaps(swept))
            {
                if (DanmakuOrangeSoulGameplay.IsDashing)
                    OnRepelled(heart);
                else
                    OnStruck(heart);
                return;
            }

            if (_rig.Bounds.End.X < heart.Position.X)
            {
                Log($"passed without contact heartY={heart.GetCenter().Y:0.0} beastY=({_rig.Bounds.Position.Y:0}..{_rig.Bounds.End.Y:0})");
                EndSlowPresentation();
                SetStage(Stage.PassThrough);
            }
        }

        private void CheckPassedFar(Rect2 heart)
        {
            if (_rig.Bounds.End.X > heart.Position.X - MissOvershootPx && _rig.Bounds.End.X > 0f)
                return;

            _fromX = _x;
            _rig.PlayEndCharge();
            SetStage(Stage.Return);
        }

        private void OnRepelled(Rect2 heart)
        {
            Log($"repelled gap={LeadGap(heart):0.0} t={_runTime:0.00}");
            _fromX = _x;
            EndSlowPresentation();
            _rig.PlayHurt();
            DanmakuOrangeSoulSounds.PlayCue("snd_punchheavythunder", 1f, 1f);
            SfxCmd.Play(PlowEndSfx);
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            SpawnBurst(new Vector2(heart.End.X, heart.GetCenter().Y));
            if (_tutorial)
                ExpandToOrangeBox();
            SetStage(Stage.Recoil);
        }

        private void OnStruck(Rect2 heart)
        {
            Log($"struck damage={_damage} gap={LeadGap(heart):0.0} t={_runTime:0.00}");
            EndSlowPresentation();
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            _hitTask = DanmakuBulletHit.TryApplyHitAsync(_player, _enemy, _damage);
            SetStage(Stage.PassThrough);
        }

        /// <summary>放慢开始：心闪白、全屏压暗（框和心抬到暗幕上面）、场景里会动的东西记下来准备放慢。</summary>
        private void BeginSlowPresentation()
        {
            DanmakuOrangeSoulSounds.PlayCue("snd_parry_fast_nodelay", 1f, 1f);
            _flash = SoulFlash.Create(_soul);
            if (_flash != null)
                _soul.SetBuiltinSpriteVisible(false);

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

        /// <summary>闪白转完那一刻：切橙魂、交出操作、出 Z 提示。心的位置不变。</summary>
        private void BecomeOrange()
        {
            DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Orange);
            if (_ownsScriptedMotion)
            {
                _soul.ScriptedMotion = false;
                _ownsScriptedMotion = false;
            }

            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            CenterOrangeInOpeningBox();
            _flash?.SwitchToOrange();
            _orangeFlashTime = 0f;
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
                ? _dimWeight - dt / DimOutSec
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

        /// <summary>框立刻拉成橙魂扁框。心从原来的屏幕位置滑到扁框里的出生点，滑的时候不跑心的逻辑。</summary>
        private void ExpandToOrangeBox()
        {
            var fromGlobal = _soul.Node.GlobalPosition;
            DanmakuArenaHost.ExpandToOrangeFrame();
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            _slideTo = _soul.Node.Position;
            _soul.Node.GlobalPosition = fromGlobal;
            _slideFrom = _soul.Node.Position;
            _soul.ScriptedMotion = true;
            _ownsScriptedMotion = true;
            _slideTime = 0f;
            Log($"expand outer={_arena.OuterSize.X:0}x{_arena.OuterSize.Y:0}");
        }

        private void TickSlide(float dt)
        {
            if (_slideTime < 0f || !GodotObject.IsInstanceValid(_soul.Node))
                return;

            _slideTime += dt;
            var u = _slideTime / SoulSlideSec;
            _soul.Node.Position = _slideFrom.Lerp(_slideTo, EaseOutCubic(u));
            if (u < 1f)
                return;

            _slideTime = -1f;
            _soul.ScriptedMotion = false;
            _ownsScriptedMotion = false;
        }

        private void TickFlash(float dt)
        {
            if (_flash == null || _orangeFlashTime < 0f)
                return;

            _orangeFlashTime += dt;
            var u = _orangeFlashTime / OrangeFlashSec;
            _flash.SetOrangeFade(u);
            if (u < 1f)
                return;

            _flash.Free();
            _flash = null;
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

        private void SpawnBurst(Vector2 global)
        {
            _burst?.Free();
            _burst = ImpactBurst.Create(_arena.GetSoulTransitionParent(), global);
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
            FreeDim();
            _rig.Restore();
            _prompt?.Free();
            _prompt = null;
            _flash?.Free();
            _flash = null;
            _burst?.Free();
            _burst = null;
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
    /// <summary>心的白色剪影：先盖住红心闪白并转向，变橙魂时换成橙心剪影再淡掉。挂在心节点下，跟着心走。</summary>
    private sealed class SoulFlash
    {
        private readonly TextureRect _overlay;

        private SoulFlash(TextureRect overlay) => _overlay = overlay;

        internal static SoulFlash? Create(DanmakuSoul soul)
        {
            if (!soul.TryGetSpriteTexture(out var texture) || texture == null)
                return null;

            var overlay = new TextureRect
            {
                Name = "PlowWhiteFlash",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Material = new ShaderMaterial { Shader = WhiteShader },
                ZIndex = 10,
            };
            soul.Node.AddChildSafely(overlay);
            var flash = new SoulFlash(overlay);
            flash.Fit(texture.GetSize());
            return flash;
        }

        internal void SetTurn(float t, float targetRotation)
        {
            if (!GodotObject.IsInstanceValid(_overlay))
                return;

            _overlay.Rotation = Mathf.Lerp(0f, targetRotation, t);
            _overlay.Scale = Vector2.One * (1f + 0.18f * Mathf.Sin(Mathf.Clamp(t, 0f, 1f) * Mathf.Pi));
        }

        internal void SwitchToOrange()
        {
            if (!GodotObject.IsInstanceValid(_overlay))
                return;

            var heart = DanmakuOrangeSoulAssets.HeartWhite(0);
            if (heart != null)
                _overlay.Texture = heart;

            _overlay.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
            _overlay.Rotation = 0f;
            _overlay.Scale = Vector2.One;
            Fit(Vector2.One * HeartHalfPx * 2f);
        }

        internal void SetOrangeFade(float u)
        {
            if (!GodotObject.IsInstanceValid(_overlay))
                return;

            u = Mathf.Clamp(u, 0f, 1f);
            _overlay.Modulate = Colors.White with { A = 1f - u };
            _overlay.Scale = Vector2.One * (1f + 0.25f * EaseOutCubic(u));
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_overlay))
                _overlay.QueueFree();
        }

        private void Fit(Vector2 size)
        {
            _overlay.Size = size;
            _overlay.PivotOffset = size * 0.5f;
            _overlay.Position = DanmakuSoul.HitboxSize * 0.5f - size * 0.5f;
        }

        private static Shader WhiteShader { get; } = new()
        {
            Code =
                """
                shader_type canvas_item;
                void fragment() {
                    float mask = texture(TEXTURE, UV).a;
                    COLOR = vec4(1.0, 1.0, 1.0, mask * COLOR.a);
                }
                """,
        };
    }

    /// <summary>撞上那一下的冲击波，原作 <c>spr_explosive_shockwave</c> 6 帧，2 倍像素。</summary>
    private sealed class ImpactBurst
    {
        private const int FrameCount = 6;

        private const float FrameSec = 0.05f;

        private static readonly Texture2D?[] Frames = new Texture2D?[FrameCount];

        private readonly Sprite2D _sprite;

        private float _time;

        private ImpactBurst(Sprite2D sprite) => _sprite = sprite;

        internal static ImpactBurst? Create(Node parent, Vector2 global)
        {
            var first = Frame(0);
            if (first == null)
                return null;

            var sprite = new Sprite2D
            {
                Name = "PlowImpact",
                Texture = first,
                Centered = true,
                Scale = Vector2.One * PixelScale,
                ZAsRelative = false,
                ZIndex = FxZ,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            parent.AddChildSafely(sprite);
            sprite.GlobalPosition = global;
            return new ImpactBurst(sprite);
        }

        internal void Tick(float dt)
        {
            if (!GodotObject.IsInstanceValid(_sprite))
                return;

            _time += dt;
            var index = (int)(_time / FrameSec);
            if (index >= FrameCount)
            {
                _sprite.Visible = false;
                return;
            }

            _sprite.Texture = Frame(index) ?? _sprite.Texture;
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_sprite))
                _sprite.QueueFree();
        }

        private static Texture2D? Frame(int index)
        {
            if (Frames[index] is { } cached && GodotObject.IsInstanceValid(cached))
                return cached;

            var path = $"{DanmakuOrangeSoulAssets.Root}/spr_explosive_shockwave_{index}.png";
            if (!ResourceLoader.Exists(path))
                return null;

            Frames[index] = GD.Load<Texture2D>(path);
            return Frames[index];
        }
    }
}