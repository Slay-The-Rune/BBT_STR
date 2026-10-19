using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=61</c> 仪式兽横冲直撞。
/// <para>
/// <c>d=0</c> 教学：开局一个刚好包住灵魂的小框，贴在玩家这边。仪式兽从原位冲过来，
/// 鹿头前缘离心只剩一次橙魂冲刺的距离时，时间几乎停住；心闪白、转成尖头朝右、变成橙魂，框上方出现长按 Z 提示。
/// 橙魂冲刺撞上鹿：鹿播原版受伤动画被弹回原位，框立刻拉成橙魂扁框。一直不冲刺，鹿会慢慢顶上来，按意图伤害打中。
/// </para>
/// <para><c>d=1</c>：开局就是橙魂扁框，鹿冲一次，撞上与弹回同上。</para>
/// <para>
/// 鹿的横向位置只由本 pattern 的一个变量决定：搬的是鹿的 Spine 节点，动画保持原版待机（<c>Plow</c> 自带位移，不用）。
/// 鹿头前缘只在开始时量一次，存成相对节点的偏移。放慢用本 pattern 自己的时钟，同时管鹿的位移和 Spine 播放速度；
/// 心的逻辑照常 30 帧走，所以放慢期间照样能蓄力。
/// </para>
/// </summary>
internal static class DanmakuCeremonialBeastPlowPattern
{
    internal const int PatternId = 61;

    /// <summary>关键状态写 <c>[BBT plow]</c> 日志，调手感用。</summary>
    private const bool DebugLog = true;

    /// <summary>开局小框外框 120×88，可玩区 96×64。橙魂 40px 的心放得下，上下还能挪 8px。</summary>
    internal static readonly Vector2 OpeningOuterSize = new(120f, 88f);

    /// <summary>小框左缘离玩家立绘右缘。</summary>
    private const float PlayerGapPx = 36f;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>原作冲撞速度 20 DR px / 逻辑帧，按心的 2 倍像素换成屏幕 px / 秒。</summary>
    private const float ChargeSpeedPx = 20f * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;

    private const float ChargeAccelSec = 0.18f;

    private const float WindupSec = 0.45f;

    private const float SettleSec = 0.12f;

    /// <summary>放慢后的时钟倍率。鹿每秒只挪约 40px，不冲刺大约 3.6 秒后顶到心。</summary>
    private const float SlowScale = 0.035f;

    private const float SlowEaseSec = 0.08f;

    /// <summary>放慢后心闪白并转向用的真实时间，结束那一刻变橙魂、交出操作。</summary>
    private const float WhiteTurnSec = 0.18f;

    private const float OrangeFlashSec = 0.3f;

    private const float KnockbackSec = 0.5f;

    private const float SoulSlideSec = 0.22f;

    private const float AfterHitSec = 0.9f;

    private const float MissOvershootPx = 220f;

    private const float ReturnSec = 0.6f;

    private const float AfterMissSec = 0.5f;

    /// <summary>出了意外也不会卡住回合。</summary>
    private const float MaxRunSec = 14f;

    /// <summary>原作鹿头判定 40×40 DR，换成屏幕 px 是 80×80：前缘往后 80，上下各 40。</summary>
    private const float HeadDepthPx = 80f;

    private const float HeadHalfHeightPx = 40f;

    /// <summary>鹿头高度取绘制包围从上往下的这个比例。只在开始时量一次。</summary>
    private const float HeadYFraction = 0.3f;

    /// <summary>橙魂心画 40×40，半宽 20。</summary>
    private const float HeartHalfPx = DanmakuOrangeSoulAssets.HeartSourceSize * PixelScale * 0.5f;

    /// <summary>原作纵向每逻辑帧 lerp 0.4，折成每秒的指数速率。</summary>
    private const float VerticalFollowPerSec = 15f;

    private const int BeastZ = 80;

    private const int FxZ = 85;

    private const int PromptZ = 90;

    private const float PromptGapPx = 30f;

    private const float TipRight = -Mathf.Pi * 0.5f;

    private const string PlowSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

    private const string PlowEndSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow_end";

    /// <summary>
    /// 满蓄一次冲刺比平时多推的距离，屏幕 px（约 152）。按 <see cref="DanmakuOrangeSoulGameplay"/> 推镜头冲刺的公式算出来。
    /// </summary>
    internal static readonly float DashDistancePx =
        ComputeDashDistanceDr(DanmakuOrangeSoulGameplay.ChargeFull) * PixelScale;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, tutorial: !DanmakuOrangeSoulGameplay.IsActive);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, tutorial: false);

    /// <summary>
    /// 开框前请求 <c>d=0</c> 的小框，并把它摆到玩家右边、和鹿头同高。框还没建也能算。
    /// </summary>
    internal static void RequestOpeningBox(Creature beast)
    {
        if (TryComputeOpeningOffset(beast, out var offset))
            DanmakuArenaHost.RequestOuterSize(OpeningOuterSize, layoutOffset: offset);
        else
            DanmakuArenaHost.RequestOuterSize(OpeningOuterSize);
    }

    private static async Task RunAsync(MonsterModel enemy, int damagePerBullet, bool tutorial)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null || !soul.ParticipatesInDanmaku)
            return;

        var player = FindPlayerCreature(soul);
        var rig = BeastRig.TryCreate(enemy);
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

    private static bool TryComputeOpeningOffset(Creature beast, out Vector2 offset)
    {
        offset = Vector2.Zero;
        var room = NCombatRoom.Instance;
        var beastNode = room?.GetCreatureNode(beast);
        if (room == null || beastNode == null || !GodotObject.IsInstanceValid(beastNode))
            return false;

        if (!BeastRig.TryMeasureLeadGlobal(beastNode, out var lead, out _))
            return false;

        var viewport = room.GetViewportRect().Size;
        var me = LocalContext.GetMe(CombatManager.Instance?.DebugOnlyGetState())?.Creature;
        var playerNode = me == null ? null : room.GetCreatureNode(me);
        var playerRight = playerNode != null && GodotObject.IsInstanceValid(playerNode)
            ? playerNode.Visuals.Bounds.GetGlobalRect().End.X
            : viewport.X * 0.3f;

        var centerGlobal = new Vector2(playerRight + PlayerGapPx + OpeningOuterSize.X * 0.5f, lead.Y);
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

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - Mathf.Clamp(t, 0f, 1f), 3f);

    private static float EaseInOutCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
    }

    private static void Log(FormattableString message)
    {
        if (DebugLog)
            MainFile.Logger.Info("[BBT plow] " + FormattableString.Invariant(message));
    }

    private enum Stage
    {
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

        private readonly BeastRig _rig;

        private readonly int _damage;

        private readonly bool _tutorial;

        private Stage _stage = Stage.Charge;

        /// <summary>鹿相对原位的横向位移（往左为负）。鹿的横向只看这一个数。</summary>
        private float _x;

        private float _dy;

        /// <summary>本 pattern 的时钟倍率。只管鹿，不管心。</summary>
        private float _clock = 1f;

        private float _stageTime;

        private float _chargeTime;

        private float _runTime;

        private bool _control;

        private float _fromX;

        private float _fromDy;

        private bool _ownsScriptedMotion;

        private float _slideTime = -1f;

        private Vector2 _slideFrom;

        private Vector2 _slideTo;

        private float _orangeFlashTime = -1f;

        private SoulFlash? _flash;

        private DanmakuZHoldPrompt? _prompt;

        private ImpactBurst? _burst;

        private Task? _hitTask;

        internal PlowRun(
            DanmakuArena arena,
            DanmakuSoul soul,
            MonsterModel enemy,
            Creature player,
            BeastRig rig,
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
                {
                    ApplyOpeningBox();
                    await SettleRedSoulAsync();
                }
                else
                {
                    EnsureOrangeFrame();
                }

                Log($"start d={(_tutorial ? 0 : 1)} dash={DashDistancePx:0.0} lead=({_rig.HomeLead.X:0.0},{_rig.HomeLead.Y:0.0}) soulFront={HeartRect().End.X:0.0}");
                _rig.Lift();
                SfxCmd.Play(PlowSfx);
                await DanmakuFrameWait.WaitSecondsAsync(WindupSec);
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

        /// <summary>开框时没拿到请求（例如别的怪身上 <c>dm 61 0</c>）也在这里补上同一个小框。</summary>
        private void ApplyOpeningBox()
        {
            if (!_arena.OuterSize.IsEqualApprox(OpeningOuterSize))
                _arena.SetOuterSize(OpeningOuterSize);

            if (TryComputeOpeningOffset(_enemy.Creature, out var offset))
                _arena.ApplyLayoutOffset(offset);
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

        /// <summary>红心挪到之后橙魂出生的位置，变身时不跳。红心阶段不让动。</summary>
        private async Task SettleRedSoulAsync()
        {
            _soul.ScriptedMotion = true;
            _ownsScriptedMotion = true;
            var from = _soul.Node.Position;
            var to = DanmakuOrangeSoulGameplay.GetAppearCenterLocal(_soul.PlayableBounds.Size)
                     + _soul.PlayableBounds.Position
                     - DanmakuSoul.HitboxSize * 0.5f;
            var t = 0f;
            while (t < SettleSec)
            {
                t += await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!GodotObject.IsInstanceValid(_soul.Node))
                    return;

                _soul.Node.Position = from.Lerp(to, EaseOutCubic(t / SettleSec));
            }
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
                var prevLead = LeadX();
                _stageTime += dt;
                switch (_stage)
                {
                    case Stage.Charge:
                        TickCharge(dt, heart);
                        break;
                    case Stage.Slow:
                        TickSlow(dt, heart);
                        break;
                    case Stage.Released:
                        _x -= (ChargeSpeedPx + DashPushPxPerSec()) * dt;
                        FollowY(dt, heart);
                        break;
                    case Stage.Recoil:
                        TickRecoil();
                        break;
                    case Stage.PassThrough:
                        TickPassThrough(dt, heart);
                        break;
                    case Stage.Return:
                        TickReturn();
                        break;
                }

                if (_control && _stage is Stage.Charge or Stage.Slow or Stage.Released)
                    TestContact(prevLead, heart);

                _rig.SetTimeScale(_clock);
                _rig.Place(_x, _dy);
                TickSlide(dt);
                TickFlash(dt);
                TickPrompt(dt);
                _burst?.Tick(dt);
            }
        }

        private void TickCharge(float dt, Rect2 heart)
        {
            _chargeTime += dt;
            var speed = ChargeSpeedPx * Mathf.Clamp(_chargeTime / ChargeAccelSec, 0.15f, 1f);
            _x -= (speed + DashPushPxPerSec()) * dt;
            FollowY(dt, heart);
            if (!_tutorial)
                return;

            var gate = Gate(heart);
            if (LeadX() > gate)
                return;

            _x = gate - _rig.HomeLead.X;
            SetStage(Stage.Slow);
            BeginWhiteTurn();
            Log($"slow gate={gate:0.0} lead={LeadX():0.0}");
        }

        private void TickSlow(float dt, Rect2 heart)
        {
            _clock = Mathf.Lerp(1f, SlowScale, Mathf.SmoothStep(0f, 1f, _stageTime / SlowEaseSec));
            _x -= ChargeSpeedPx * _clock * dt;
            FollowY(dt, heart);

            if (!_control)
            {
                // 交出操作之前鹿绝不越过闸线（心前缘 + 一次冲刺）。
                _x = Mathf.Max(_x, Gate(heart) - _rig.HomeLead.X);
                _flash?.SetTurn(EaseOutCubic(_stageTime / WhiteTurnSec), TipRight);
                if (_stageTime >= WhiteTurnSec)
                    BecomeOrange();
                return;
            }

            if (!DanmakuOrangeSoulGameplay.IsDashing)
                return;

            _clock = 1f;
            _prompt?.Retire();
            SetStage(Stage.Released);
            Log($"dash gap={LeadX() - heart.End.X:0.0}");
        }

        private void TickRecoil()
        {
            var u = _stageTime / KnockbackSec;
            _x = Mathf.Lerp(_fromX, 0f, EaseOutCubic(u));
            _dy = Mathf.Lerp(_fromDy, 0f, EaseOutCubic(u));
            if (_stageTime >= KnockbackSec + AfterHitSec)
                SetStage(Stage.Done);
        }

        private void TickPassThrough(float dt, Rect2 heart)
        {
            _x -= ChargeSpeedPx * dt;
            if (LeadX() > heart.Position.X - MissOvershootPx)
                return;

            _fromX = _x;
            _fromDy = _dy;
            SetStage(Stage.Return);
        }

        private void TickReturn()
        {
            var u = _stageTime / ReturnSec;
            _x = Mathf.Lerp(_fromX, 0f, EaseInOutCubic(u));
            _dy = Mathf.Lerp(_fromDy, 0f, EaseInOutCubic(u));
            if (_stageTime >= ReturnSec + AfterMissSec)
                SetStage(Stage.Done);
        }

        /// <summary>扫掠判定：这一帧鹿头从上一帧前缘扫到这一帧前缘，扫过的条带碰到心就算撞上，快也穿不过去。</summary>
        private void TestContact(float prevLead, Rect2 heart)
        {
            var curLead = LeadX();
            var sweptLeft = Mathf.Min(prevLead, curLead);
            var sweptRight = Mathf.Max(prevLead, curLead) + HeadDepthPx;
            var overlapX = sweptLeft <= heart.End.X && sweptRight >= heart.Position.X;
            var overlapY = Mathf.Abs(LeadY() - heart.GetCenter().Y) <= HeadHalfHeightPx + heart.Size.Y * 0.5f;
            if (overlapX && overlapY)
            {
                if (DanmakuOrangeSoulGameplay.IsDashing)
                    OnRepelled(heart);
                else
                    OnStruck(heart);
                return;
            }

            if (curLead + HeadDepthPx < heart.Position.X)
            {
                Log($"passed without contact headY={LeadY():0.0} heartY={heart.GetCenter().Y:0.0}");
                EndSlowPresentation();
                SetStage(Stage.PassThrough);
            }
        }

        private void OnRepelled(Rect2 heart)
        {
            Log($"repelled lead={LeadX():0.0} heartFront={heart.End.X:0.0}");
            _fromX = _x;
            _fromDy = _dy;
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
            Log($"struck damage={_damage} lead={LeadX():0.0} heartFront={heart.End.X:0.0}");
            EndSlowPresentation();
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short);
            _hitTask = DanmakuBulletHit.TryApplyHitAsync(_player, _enemy, _damage);
            SetStage(Stage.PassThrough);
        }

        private void BeginWhiteTurn()
        {
            DanmakuOrangeSoulSounds.PlayCue("snd_parry_fast_nodelay", 1f, 1f);
            _flash = SoulFlash.Create(_soul);
            if (_flash != null)
                _soul.SetBuiltinSpriteVisible(false);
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
            _flash?.SwitchToOrange();
            _orangeFlashTime = 0f;
            _prompt = DanmakuZHoldPrompt.Create(_arena.GetSoulTransitionParent(), PromptZ);
            PlacePrompt();
            _control = true;
            Log($"orange control t={_runTime:0.00}");
        }

        /// <summary>撞开、被撞或擦过之后：时钟回 1，提示淡出，没走完的变身直接收尾。</summary>
        private void EndSlowPresentation()
        {
            _clock = 1f;
            _prompt?.Retire();
            if (!_control && _tutorial)
                BecomeOrange();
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

        private void FollowY(float dt, Rect2 heart)
        {
            var target = heart.GetCenter().Y - _rig.HomeLead.Y;
            _dy += (target - _dy) * (1f - Mathf.Exp(-VerticalFollowPerSec * _clock * dt));
        }

        private float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        private static float Gate(Rect2 heart) => heart.End.X + DashDistancePx;

        private float LeadX() => _rig.HomeLead.X + _x;

        private float LeadY() => _rig.HomeLead.Y + _dy;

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

    /// <summary>
    /// 鹿的 Spine 节点：记下原位与层级，按一个横向位移搬动，抬到战斗框上面画。
    /// 鹿头前缘只量一次，存成相对节点原位的偏移。
    /// </summary>
    private sealed class BeastRig
    {
        private readonly NCreature _node;

        private readonly Node2D _body;

        private readonly Vector2 _homeGlobal;

        private readonly int _homeZ;

        private readonly bool _homeZRelative;

        private readonly Vector2 _leadOffset;

        private readonly string _hurtTrigger;

        private float _timeScale = 1f;

        private bool _lifted;

        private BeastRig(NCreature node, Node2D body, Vector2 leadOffset, string hurtTrigger)
        {
            _node = node;
            _body = body;
            _homeGlobal = body.GlobalPosition;
            _homeZ = body.ZIndex;
            _homeZRelative = body.ZAsRelative;
            _leadOffset = leadOffset;
            _hurtTrigger = hurtTrigger;
        }

        internal Vector2 HomeLead => _homeGlobal + _leadOffset;

        internal bool IsValid => GodotObject.IsInstanceValid(_node) && GodotObject.IsInstanceValid(_body);

        internal static BeastRig? TryCreate(MonsterModel enemy)
        {
            var node = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
            if (node == null || !GodotObject.IsInstanceValid(node))
                return null;

            var body = node.Body;
            if (body == null || !GodotObject.IsInstanceValid(body))
                return null;

            if (!TryMeasureLeadGlobal(node, out var lead, out var drawn))
                return null;

            var trigger = enemy is CeremonialBeast ? "PlowHit" : "Hit";
            Log($"measure drawn=({drawn.Position.X:0.0},{drawn.Position.Y:0.0} {drawn.Size.X:0.0}x{drawn.Size.Y:0.0}) body=({body.GlobalPosition.X:0.0},{body.GlobalPosition.Y:0.0})");
            return new BeastRig(node, body, lead - body.GlobalPosition, trigger);
        }

        /// <summary>
        /// 当前待机姿势的绘制包围：优先 Spine 骨架的 <c>get_bounds</c>（含所有附件），量不到用 <c>%Bounds</c>。
        /// 骨架包围的 Y 方向可能和节点相反，取和 <c>%Bounds</c> 竖向重叠更多的那一个。
        /// 前缘是包围左边，鹿头高度按 <see cref="HeadYFraction"/>。
        /// </summary>
        internal static bool TryMeasureLeadGlobal(NCreature node, out Vector2 lead, out Rect2 drawn)
        {
            lead = default;
            var bounds = GodotObject.IsInstanceValid(node.Visuals.Bounds) ? node.Visuals.Bounds.GetGlobalRect() : default;
            drawn = default;
            var body = node.Body;
            using (var skeleton = node.Visuals.SpineBody?.GetSkeleton())
            {
                if (skeleton != null && GodotObject.IsInstanceValid(body))
                {
                    var local = skeleton.GetBounds();
                    if (local.Size.X > 1f && local.Size.Y > 1f)
                    {
                        var xf = body.GetGlobalTransform();
                        var asIs = TransformRect(xf, local);
                        var flipped = TransformRect(xf, new Rect2(local.Position.X, -local.End.Y, local.Size));
                        drawn = VerticalOverlap(flipped, bounds) > VerticalOverlap(asIs, bounds) ? flipped : asIs;
                    }
                }
            }

            if (drawn.Size.X < 1f || drawn.Size.Y < 1f)
                drawn = bounds;

            if (drawn.Size.X < 1f || drawn.Size.Y < 1f)
                return false;

            lead = new Vector2(drawn.Position.X, drawn.Position.Y + drawn.Size.Y * HeadYFraction);
            return true;
        }

        internal void Lift()
        {
            if (!IsValid)
                return;

            _body.ZAsRelative = false;
            _body.ZIndex = BeastZ;
            _lifted = true;
        }

        internal void Place(float x, float dy)
        {
            if (IsValid)
                _body.GlobalPosition = _homeGlobal + new Vector2(x, dy);
        }

        internal void SetTimeScale(float scale)
        {
            if (Mathf.Abs(scale - _timeScale) < 0.0005f || !IsValid)
                return;

            _timeScale = scale;
            _node.Visuals.SpineBody?.TryGetAnimationState()?.SetTimeScale(scale);
        }

        /// <summary>原版受伤：仪式兽是 <c>PlowHit</c>（任意状态进 <c>hurt</c>，播完回 <c>idle_loop</c>）。</summary>
        internal void PlayHurt()
        {
            SetTimeScale(1f);
            if (IsValid)
                _node.SetAnimationTrigger(_hurtTrigger);
        }

        internal void Restore()
        {
            if (!IsValid)
                return;

            SetTimeScale(1f);
            _body.GlobalPosition = _homeGlobal;
            if (_lifted)
            {
                _body.ZIndex = _homeZ;
                _body.ZAsRelative = _homeZRelative;
                _lifted = false;
            }
        }

        private static Rect2 TransformRect(Transform2D xf, Rect2 rect)
        {
            var a = xf * rect.Position;
            var result = new Rect2(a, Vector2.Zero);
            result = result.Expand(xf * new Vector2(rect.End.X, rect.Position.Y));
            result = result.Expand(xf * rect.End);
            result = result.Expand(xf * new Vector2(rect.Position.X, rect.End.Y));
            return result;
        }

        private static float VerticalOverlap(Rect2 a, Rect2 b) =>
            Mathf.Max(0f, Mathf.Min(a.End.Y, b.End.Y) - Mathf.Max(a.Position.Y, b.Position.Y));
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