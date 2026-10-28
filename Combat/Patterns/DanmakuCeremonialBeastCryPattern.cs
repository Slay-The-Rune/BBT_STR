using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽 id=62 难度 0：橙魂宽框里的野兽咆哮。
/// 魂的 X 锁住（<c>chargetype = 1</c>），世界向左滚。鹿只抬绘制层，和 id=61 d=1/2/3 一样，世界 Y 留在原位，X 跟着世界。
/// 边框只有静止的四芒星，相对框不动，没有蓝锯齿。
/// 中带沿滚屏六段，间距是 0.4 × <see cref="DanmakuArena.ComputeOrangeSoulOuterSize"/> 的外宽：
/// ①② 同一 X 上下对称（开场那对就是回卷后的结束锚）、相向一对、三星公转、向上传送、向下传送。
/// 草图把六段画在一屏里；间距沿滚屏展开，不会同时挤在框里。
/// 中带星 FIRST=8，不可擦、不可消。边框星伤害 0，不是子弹。
/// 尖头离鹿的接触点大约 180 DR（1.8 × 100 DR 满蓄冲刺，不是镜头多推的那一截）：开场尺寸的特写（不套战斗框、不放大魂）、世界慢动作、魂上的长按 Z。
/// 特写整段把宽橙框本身关掉，不把它抬到暗幕上面；回头加速开始时再把框和魂放回去。
/// 鹿的身体和框内底相交时叠和 id=61 d=0 相同的蓝雾，离开就卸。钉在框上也不摘。
/// Z 仍是橙魂蓄力，用来诱你冲，不是确认回头的键。咆哮按时间到，清掉这一下蓄力。
/// 然后很快减速、至少 10 个逻辑帧把尖头转 180°，再翻转假镜头，让中带和鹿倒卷。
/// 战斗框保持平放。擦弹环跟着尖头，0 和 π 不交换判定轴。
/// 回卷后越过开场那对 ①② 结束。结算只上耳鸣，不再打第二下 8。
/// </summary>
internal static class DanmakuCeremonialBeastCryPattern
{
    internal const int PatternId = 62;

    /// <summary>中带星的接触伤害，和 <c>SingleAttackIntent(8)</c> 同一个字面量。咆哮、特写、边框星都不打这一下。</summary>
    internal const int StarContactDamage = 8;

    /// <summary>
    /// Same kind of absolute draw order id=61 uses (<c>DimZ + 10</c>).
    /// Above the dim (3000) and the battle box, below the Z prompt (3024).
    /// Applied in place on the creature sprite. It does not move world Y.
    /// </summary>
    internal const int BeastDrawZ = 3012;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>一轮的水平间距 = 0.4 × 橙框外宽。不用 1.3，也不用 336。</summary>
    private const float RoundSpacingScale = 0.4f;

    /// <summary>开场 ①② 的 X，按内宽的比例。落在框内偏右，回卷后仍用这一对的锚，不读已经被清掉的子弹。</summary>
    private const float PairAnchorFrac = 0.78f;

    /// <summary>
    /// Extra lead-in for stations ①–⑥, in outer-widths, added to every anchor including the deer contact.
    /// Shifts the whole set to the right of the soul so the first station is not on top of the heart at entry.
    /// Border stars do not read this.
    /// </summary>
    private const float SpawnLeadOuterFrac = 0.5f;

    /// <summary>下传送带再往前这么多外宽，是鹿左缘的接触点。</summary>
    private const float DeerPastFrac = 0.42f;

    /// <summary>特写淡入的逻辑帧。</summary>
    private const int SpotlightInLogicFrames = 8;

    /// <summary>淡入之后再停这么多逻辑帧才咆哮。满蓄要 16 帧，这里留得下一次真正的蓄力。</summary>
    private const int SpotlightHoldLogicFrames = 18;

    /// <summary>减速不少于 8 个橙魂逻辑帧。三次方缓出，停得很快，但还能看见。</summary>
    private const int DecelLogicFrames = 9;

    /// <summary>尖头转到新前方不少于 10 个逻辑帧。减速期间不转。</summary>
    private const int TurnLogicFrames = 18;

    /// <summary>符号已经翻过之后，把镜头从 0 收到新的基础速度。</summary>
    private const int RewindAccelLogicFrames = 8;

    /// <summary>
    /// 特写期间的世界倍率。只乘橙魂的 <see cref="DanmakuOrangeSoulGameplay.WorldTimeScale"/>
    /// 和场景慢动作，不碰 <c>Engine.TimeScale</c>，也不 FreezeTime。
    /// </summary>
    private const float SpotlightWorldScale = 0.22f;

    private const float BobOmega = 2.4f;

    private const float PairSpin = 2.2f;

    private const float OrbitOmega = 1.55f;

    /// <summary>边框星最大半径。中带星的中心要离开这条，免得和边框叠在一起。</summary>
    private const float BorderReachPx = 60f;

    /// <summary>
    /// <c>Visuals.Bounds</c> stays on the creature if the drawable is lifted out of it.
    /// Farther than this from the skeleton, it is a stale marker and must not pull the seat.
    /// </summary>
    private const float StaleBoundsPx = 180f;

    private const float MaxRunSec = 90f;

    private const float EndHoldSec = 0.2f;

    private const float DimAlpha = 0.74f;

    private const float DimOutSec = 0.35f;

    /// <summary>长按 Z 离特写框顶的空隙，和仪式兽开场小框一样。</summary>
    private const float PromptGapPx = 30f;

    private const int DimZ = 3000;

    /// <summary>
    /// 特写期间魂的空宿主。高于暗幕，低于鹿（3012）和 Z 提示（3024）。
    /// 魂自己的 Z 是相对 +2，残影再往上几级，整叠仍停在鹿下面。
    /// </summary>
    private const int CloseupSoulHostZ = DimZ + 4;

    /// <summary>特写不再画框。这个层级留着，避免以后把框加回来时盖过鹿或被暗幕盖住。</summary>
    private const int CloseupZ = 3006;

    /// <summary>Z 提示在鹿和特写上面，魂上读得到。</summary>
    private const int PromptZ = 3024;

    private const string RoarSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";

    /// <summary>
    /// 假拼刀开始的水平距离：大约 180 DR，也就是 1.8 × 一次满蓄橙魂冲刺 100 DR
    /// （<c>minimumdistance</c> 40 + <c>chargedistance</c> 60）。乘像素比得到屏幕像素。
    /// 不用 id=61 镜头多推的那一截。
    /// </summary>
    private static readonly float RoarDistancePx = 180f * PixelScale;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet > 0 ? damagePerBullet : StarContactDamage);

    private static async Task RunAsync(MonsterModel enemy, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null)
            return;

        var field = arena.BulletField;
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        var run = new CryRun(arena, field, soul, enemy, rig, damage);
        var began = false;
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!run.Alive())
                return;

            run.Open();
            field.ConfigureBounds(arena.BulletCoordinateBounds);
            field.BeginSimulation(enemy, soul);
            began = true;
            run.Spawn();
            await run.LoopAsync();
        }
        finally
        {
            run.Cleanup();
            if (began && GodotObject.IsInstanceValid(field.Node))
                field.EndSimulation();
        }
    }

    private enum Phase
    {
        Approach,
        Spotlight,
        Decel,
        Turn,
        RewindAccel,
        Rewind,
    }

    private sealed class CryRun
    {
        private readonly DanmakuArena _arena;

        private readonly DanmakuBulletField _field;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly DanmakuCeremonialBeastRig? _rig;

        private readonly int _damage;

        private Phase _phase = Phase.Approach;

        private float _phaseFrames;

        private float _runTime;

        private float _entryCam;

        private float _pairAnchorX;

        private float _deerAnchorX;

        private float _deerPlaceX;

        private float _speedAtRoar;

        private float _rewindBase;

        private bool _pairAhead;

        private DanmakuScreenDim? _dim;

        private float _spotWeight;

        private bool _dimFading;

        private bool _closeupArenaHidden;

        private bool _arenaWasVisible = true;

        private Control? _closeupHost;

        private Control? _soulHome;

        private int _soulHomeIndex = -1;

        private int _soulZ = 2;

        private bool _soulZRelative = true;

        private DanmakuWorldSlowMotion? _slow;

        private DanmakuZHoldPrompt? _prompt;

        private DanmakuCrySoulCloseup? _closeup;

        private Node2D? _border;

        internal CryRun(
            DanmakuArena arena,
            DanmakuBulletField field,
            DanmakuSoul soul,
            MonsterModel enemy,
            DanmakuCeremonialBeastRig? rig,
            int damage)
        {
            _arena = arena;
            _field = field;
            _soul = soul;
            _enemy = enemy;
            _rig = rig;
            _damage = damage;
        }

        internal bool Alive() =>
            GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && !_enemy.Creature.IsDead;

        internal void Open()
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
            // chargetype 默认就是 1，X 锁在框的固定比例上。基础速度为负：世界向左。尖头朝右。
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
            Face(0f);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            // 战斗框是平的。回头只改假镜头和尖头，这里不转框。
            _arena.Node.Rotation = 0f;
            HoldGrazeFrame();

            if (_rig != null && _rig.IsValid)
            {
                // Same absolute z as id=61. Sustain keeps the pin without moving world Y.
                _rig.Lift(BeastDrawZ);
                _rig.SustainAboveBox();
                _rig.PlayStand();
            }
        }

        internal void Spawn()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var outerW = _arena.ComputeOrangeSoulOuterSize().X;
            var round = RoundSpacingScale * outerW;
            _entryCam = DanmakuOrangeSoulGameplay.FakeCamXDr;
            _pairAnchorX = bounds.Position.X + bounds.Size.X * PairAnchorFrac + SpawnLeadOuterFrac * outerW;
            var opposingX = _pairAnchorX + round;
            var orbitX = _pairAnchorX + round * 2f;
            var upX = _pairAnchorX + round * 3f;
            var downX = _pairAnchorX + round * 4f;
            _deerAnchorX = downX + DeerPastFrac * outerW;

            var interior = _arena.Interior;
            if (GodotObject.IsInstanceValid(interior))
                _border = DanmakuCryBorderStars.Create(interior, bounds.Size);

            var band = ComputeClearBand(bounds.Size.Y);
            SpawnPair(band);
            SpawnOpposing(opposingX, band);
            SpawnOrbit(orbitX, band);
            SpawnConveyor(upX, bounds.Size.Y, upward: true);
            SpawnConveyor(downX, bounds.Size.Y, upward: false);
            SyncDeer();
        }

        internal async Task LoopAsync()
        {
            while (_runTime < MaxRunSec)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _runTime += dt;
                if (!Alive())
                    return;

                _soul.ScriptedMotion = false;
                if (GodotObject.IsInstanceValid(_arena.Node))
                    _arena.Node.Rotation = 0f;

                HoldGrazeFrame();
                SyncDeer();
                if (_phase == Phase.Approach)
                {
                    if (GapToDeer() <= RoarDistancePx)
                        BeginSpotlight();
                }
                else if (_phase == Phase.Spotlight)
                {
                    TickSpotlight(dt);
                }
                else if (_phase == Phase.Decel)
                {
                    TickDecel(dt);
                }
                else if (_phase == Phase.Turn)
                {
                    TickTurn(dt);
                }
                else if (_phase == Phase.RewindAccel)
                {
                    TickRewindAccel(dt);
                }
                else if (PassedOriginalPair())
                {
                    await DanmakuFrameWait.WaitSecondsAsync(EndHoldSec);
                    return;
                }

                TickPresentation(dt);
            }
        }

        internal void Cleanup()
        {
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
            Face(0f);
            if (GodotObject.IsInstanceValid(_soul.Node))
                _soul.GrazeAppear.SetHoldFrame(false);
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.InterruptCharge();

            // 魂送不回去也要放开宽橙框和灰杆。保证在 RestoreWideArena 里。
            RestoreWideArena();
            _slow?.Restore();
            _slow = null;
            if (_prompt != null)
            {
                _prompt.Free();
                _prompt = null;
            }

            _closeup?.Free();
            _closeup = null;
            if (_border != null && GodotObject.IsInstanceValid(_border))
                _border.QueueFree();
            _border = null;
            FreeDim();
            _rig?.Restore();
        }

        private readonly struct ClearBand
        {
            internal ClearBand(float top, float bottom)
            {
                Top = top;
                Bottom = bottom;
            }

            internal float Top { get; }

            internal float Bottom { get; }

            internal float Span => Mathf.Max(0f, Bottom - Top);

            internal float Mid => (Top + Bottom) * 0.5f;
        }

        /// <summary>中带星的中心离开上下边框星。边框最大半径 60，再让出半颗中带星。</summary>
        private static ClearBand ComputeClearBand(float height)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var inset = BorderReachPx + half + 8f;
            var top = inset;
            var bottom = height - inset;
            if (bottom - top < half * 4f)
            {
                top = half + 8f;
                bottom = Mathf.Max(top + half * 4f, height - half - 8f);
            }

            return new ClearBand(top, bottom);
        }

        private void SpawnPair(ClearBand band)
        {
            var upper = band.Mid - band.Span * 0.32f;
            var lower = band.Mid + band.Span * 0.32f;
            var amp = band.Span * 0.16f;
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, upper, -amp, PairSpin);
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, lower, amp, -PairSpin);
        }

        private void SpawnOpposing(float x, ClearBand band)
        {
            var amp = band.Span * 0.22f;
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Opposing, x, band.Mid, -amp, PairSpin);
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Opposing, x, band.Mid, amp, -PairSpin);
        }

        private void SpawnOrbit(float x, ClearBand band)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var baseRadius = Mathf.Min(band.Span * 0.28f, band.Span * 0.5f - half - 8f);
            if (baseRadius < 16f)
                return;

            // +30% radius. Clamp only so the star center stays inside the clear band.
            // Along-track speed is compensated in PathScale so the bigger circle is not a faster orbit.
            var radius = baseRadius * DanmakuCeremonialBeastCryStarBullet.OrbitRadiusScale;
            var fit = Mathf.Max(baseRadius, band.Span * 0.5f - 4f);
            if (radius > fit)
                radius = fit;

            for (var i = 0; i < 3; i++)
            {
                var spin = i == 1 ? -1.8f : 1.8f;
                SpawnMid(
                    DanmakuCeremonialBeastCryStarKind.Orbit,
                    x,
                    band.Mid,
                    0f,
                    spin,
                    orbitRadius: radius,
                    orbitOmega: OrbitOmega,
                    orbitPhase: i * Mathf.Tau / 3f,
                    pathSpeedScale: PathScale(DanmakuCeremonialBeastCryStarKind.Orbit, baseRadius, radius));
            }
        }

        private void SpawnConveyor(float x, float height, bool upward)
        {
            var gap = DanmakuCeremonialBeastCryStarBullet.ConveyorGapPx;
            if (gap < 1f || height < 1f)
                return;

            var period = Mathf.Max(gap, Mathf.Ceil(height / gap) * gap);
            var count = Mathf.Max(1, Mathf.RoundToInt(period / gap));
            var speed = upward
                ? -DanmakuCeremonialBeastCryStarBullet.ConveyorSpeedPx
                : DanmakuCeremonialBeastCryStarBullet.ConveyorSpeedPx;
            for (var i = 0; i < count; i++)
            {
                var spin = (i & 1) == 0 ? 1.5f : -1.5f;
                SpawnMid(
                    DanmakuCeremonialBeastCryStarKind.Conveyor,
                    x,
                    0f,
                    0f,
                    spin,
                    belt: speed,
                    loopPeriod: period,
                    loopOffset: i * gap);
            }
        }

        private void SpawnMid(
            DanmakuCeremonialBeastCryStarKind kind,
            float x,
            float y,
            float bobAmp,
            float spinRate,
            float orbitRadius = 0f,
            float orbitOmega = 0f,
            float orbitPhase = 0f,
            float belt = 0f,
            float loopPeriod = 0f,
            float loopOffset = 0f,
            float pathSpeedScale = 0f)
        {
            if (pathSpeedScale <= 0f)
                pathSpeedScale = PathScale(kind, 1f, 1f);
            _field.Spawn(DanmakuCeremonialBeastCryStarBullet.Create(
                kind,
                new Vector2(x, y),
                _entryCam,
                0f,
                spinRate,
                bobAmp,
                BobOmega,
                _damage,
                _enemy,
                orbitRadius,
                orbitOmega,
                orbitPhase,
                belt,
                loopPeriod,
                loopOffset,
                pathSpeedScale));
        }

        /// <summary>
        /// ①②③ vertical and ④ along-track: 0.85 on top of the 0.7 baseline.
        /// ④ also divides by the radius growth so along-track speed stays at that 0.85 and does not rise with the circle.
        /// ⑤⑥: 1.25, not 0.85. Spin is not in either number.
        /// </summary>
        private static float PathScale(DanmakuCeremonialBeastCryStarKind kind, float baseRadius, float radius)
        {
            if (kind == DanmakuCeremonialBeastCryStarKind.Conveyor)
                return DanmakuCeremonialBeastCryStarBullet.ConveyorSpeedScale;

            var scale = DanmakuCeremonialBeastCryStarBullet.NonConveyorMotionScale;
            if (kind == DanmakuCeremonialBeastCryStarKind.Orbit && baseRadius > 1f && radius > 1f)
                scale *= baseRadius / radius;
            return scale;
        }

        private void BeginSpotlight()
        {
            _phase = Phase.Spotlight;
            _phaseFrames = 0f;
            _spotWeight = 0f;
            _dimFading = false;
            // 这一拍不锁蓄力。长按 Z 就是橙魂蓄力，诱你往鹿上冲。咆哮到点才清，不是确认键。
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            var room = NCombatRoom.Instance;
            if (room != null && GodotObject.IsInstanceValid(room))
            {
                _dim = DanmakuScreenDim.Create(room, DimZ);
                // 慢动作先采样，把还在框里的魂排除掉。暗幕不依赖把框抬上来。
                _slow = DanmakuWorldSlowMotion.Capture(room, _arena.Node, _dim.Node);
                // 宽橙框整段关掉。不调用 LiftArena：抬上去的就是还包着魂的那块框。
                HideWideArena();
                // 不画绿框，开场尺寸只用于 Z 提示的高度。
                _closeup = DanmakuCrySoulCloseup.Create(room, CloseupZ);
            }

            ApplyWorldScale(1f);
            _prompt = DanmakuZHoldPrompt.Create(_arena.GetSoulTransitionParent(), PromptZ);
            PlacePrompt();
        }

        private void TickSpotlight(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var intro = Mathf.Max(1, SpotlightInLogicFrames);
            var u = EaseOut(Mathf.Clamp(_phaseFrames / intro, 0f, 1f));
            _spotWeight = u;
            ApplyWorldScale(Mathf.Lerp(1f, SpotlightWorldScale, u));
            if (_phaseFrames < SpotlightInLogicFrames + SpotlightHoldLogicFrames)
                return;

            BeginRoar();
        }

        private void TickPresentation(float dt)
        {
            if (_closeupArenaHidden)
            {
                AlignCloseupHost();
                if (GodotObject.IsInstanceValid(_arena.Node))
                    _arena.Node.Visible = false;
                DanmakuOrangeSoulScroll.SetCloseupSuppressed(true);
            }

            if (_prompt != null)
            {
                PlacePrompt();
                _prompt.Tick(dt, DanmakuOrangeSoulGameplay.IsChargeHeld, DanmakuOrangeSoulGameplay.Charge01);
                if (_prompt.IsGone)
                {
                    _prompt.Free();
                    _prompt = null;
                }
            }

            if (_dimFading)
                _spotWeight = Mathf.Max(0f, _spotWeight - dt / DimOutSec);

            var shown = DimAlpha * Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_spotWeight, 0f, 1f));
            _dim?.Tick(shown);
            if (_closeup != null && GodotObject.IsInstanceValid(_soul.Node))
            {
                var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
                _closeup.Tick(center, _spotWeight);
            }

            if (_dimFading && _spotWeight <= 0f)
                FreeDim();
        }

        /// <summary>
        /// 时间到了才咆哮。同一帧清掉 chargecon / chargetimer / dashing / fakecamxspeedadditional / dashtimer。
        /// 清完立刻用覆盖速度接住刚才的镜头速度，后面的减速才看得到。
        /// Z 提示从这里淡出，回头过程里不再像一颗确认键。
        /// </summary>
        private void BeginRoar()
        {
            _phase = Phase.Decel;
            _phaseFrames = 0f;
            var speed = DanmakuOrangeSoulGameplay.CameraSpeedDr;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = true;
            DanmakuOrangeSoulGameplay.InterruptCharge();
            _speedAtRoar = speed;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = speed;
            Face(0f);
            _prompt?.Retire();
            PlayRoar();
        }

        private void TickDecel(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var u = EaseOutCubic(Mathf.Clamp(_phaseFrames / DecelLogicFrames, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(_speedAtRoar, 0f, u);
            // 尖头先不动。转 180° 是下一拍，不和减速叠在同一段缓动里。
            Face(0f);
            if (_phaseFrames < DecelLogicFrames)
                return;

            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            Face(0f);
            _phase = Phase.Turn;
            _phaseFrames = 0f;
        }

        private void TickTurn(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var u = EaseInOut(Mathf.Clamp(_phaseFrames / TurnLogicFrames, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            // 同一帧把尖头写进擦弹环。0 朝右，π 朝左，判定轴在这两个角度不交换。
            Face(Mathf.Lerp(0f, Mathf.Pi, u));
            if (_phaseFrames < TurnLogicFrames)
                return;

            Face(Mathf.Pi);
            BeginRewind();
        }

        /// <summary>
        /// 翻转 fakecamxspeedbase 的符号。中带星和鹿读 FakeCamX，会跟世界一起倒卷。
        /// 战斗框保持 Rotation = 0，不把平的框转 180°。
        /// </summary>
        private void BeginRewind()
        {
            _phase = Phase.RewindAccel;
            _phaseFrames = 0f;
            DanmakuOrangeSoulGameplay.SetForwardSign(1f);
            Face(Mathf.Pi);
            _rewindBase = -DanmakuOrangeSoulGameplay.CameraBaseDr;
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(_rewindBase);
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.Node.Rotation = 0f;

            // 特写到这里结束。魂尽量回内底；框的 Visible 和灰杆压制一定放开。慢动作和暗幕从这一拍收回。
            RestoreWideArena();
            // Reparent can run between the sign flip and the next orange-soul tick. Put the
            // graze frame and mask back on the soul in the same frame, still facing π.
            HoldGrazeFrame();
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            _slow?.Restore();
            _slow = null;
            _dimFading = true;
        }

        private void TickRewindAccel(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var u = EaseOut(Mathf.Clamp(_phaseFrames / RewindAccelLogicFrames, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(0f, _rewindBase, u);
            Face(Mathf.Pi);
            if (_phaseFrames < RewindAccelLogicFrames)
                return;

            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            // 新方向已经写进 ForwardSign。之后松手的 Z 会沿这个方向加 fakecamxspeedadditional。
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            _phase = Phase.Rewind;
            _pairAhead = false;
        }

        private void PlayRoar()
        {
            if (_enemy is not CeremonialBeast beast || beast.Creature.IsDead)
                return;

            // 不 await，也不结算伤害。这一下不是命中，不扣血，也不算撞上鹿。
            _ = CreatureCmd.TriggerAnim(beast.Creature, "Cast", 0f);
            SfxCmd.Play(RoarSfx);
            VfxCmd.PlayOnCreatureCenter(beast.Creature, "vfx/vfx_scream");
        }

        /// <summary>
        /// 尖头朝右时「前」是屏幕 +X。掉头之后尖头朝左，「前」改成屏幕 −X。
        /// 锚是开场 ①② 的 X，加上镜头位移。星星被清掉也算，不读场上的子弹。
        /// 回卷加速还没完成时不结束。
        /// </summary>
        private bool PassedOriginalPair()
        {
            if (_phase != Phase.Rewind || !GodotObject.IsInstanceValid(_soul.Node))
                return false;

            var soulX = _soul.GetHitbox().GetCenter().X;
            var pairX = _pairAnchorX + (DanmakuOrangeSoulGameplay.FakeCamXDr - _entryCam) * PixelScale;
            // ForwardSign +1：世界向右回卷，尖头朝左，屏幕 −X 才是「前」。
            var tip = -DanmakuOrangeSoulGameplay.ForwardSign;
            var rel = (pairX - soulX) * tip;
            var slack = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            if (rel > slack)
                _pairAhead = true;
            return _pairAhead && rel < -slack;
        }

        /// <summary>尖头（画出的心的右缘，朝右时）到鹿左缘的水平距离。只在靠近阶段用来触发特写。</summary>
        private float GapToDeer()
        {
            var tip = _soul.GetHitbox().GetCenter().X
                + DanmakuCeremonialBeastCryStarBullet.DrawnSoulHeightPx * 0.5f;
            return DeerContactX() - tip;
        }

        private float DeerContactX() =>
            _deerAnchorX + (DanmakuOrangeSoulGameplay.FakeCamXDr - _entryCam) * PixelScale;

        private void SyncDeer()
        {
            if (_rig == null || !_rig.IsValid || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
            {
                _rig.SetBoxFog(false);
                return;
            }

            _rig.SustainAboveBox();
            _rig.UpdateShape();
            if (TryDeerRect(out var rect))
            {
                // X follows the scroll. Y stays 0 so the deer keeps its combat stance (id=61 d=1/2/3).
                var target = interior.GetGlobalTransform() * new Vector2(DeerContactX(), 0f);
                _deerPlaceX += target.X - rect.Position.X;
                _rig.Place(_deerPlaceX, 0f);
            }

            // 钉在框上面之后身体仍可能探进内底。相交才叠蓝雾，离开就卸。
            SyncBoxFog(interior);
        }

        /// <summary>立绘（含鹿头）和内底相交。立绘标记没跟着抬走时退回碰撞形状。</summary>
        private void SyncBoxFog(Control interior)
        {
            if (_rig == null)
                return;

            var hasBody = TryDeerRect(out var body);
            var box = interior.GetGlobalRect();
            _rig.SetBoxFog(hasBody && body.Intersects(box, includeBorders: true));
        }

        /// <summary>立绘包围盒和碰撞形状取并。左缘对齐接触点。纵向留在原位。不缩放、不旋转。</summary>
        private bool TryDeerRect(out Rect2 rect)
        {
            rect = default;
            if (_rig == null)
                return false;

            var hasVisual = _rig.TryVisualGlobalRect(out var visual);
            var shape = _rig.Bounds;
            var hasShape = shape.Size.X >= 1f && shape.Size.Y >= 1f;
            if (hasVisual && hasShape)
            {
                if (visual.GetCenter().DistanceTo(shape.GetCenter()) > StaleBoundsPx)
                {
                    rect = shape;
                    return true;
                }

                var left = Mathf.Min(visual.Position.X, shape.Position.X);
                var top = Mathf.Min(visual.Position.Y, shape.Position.Y);
                var right = Mathf.Max(visual.End.X, shape.End.X);
                var bottom = Mathf.Max(visual.End.Y, shape.End.Y);
                rect = new Rect2(left, top, right - left, bottom - top);
                return true;
            }

            if (hasVisual)
            {
                rect = visual;
                return true;
            }

            if (!hasShape)
                return false;

            rect = shape;
            return true;
        }

        /// <summary>尖头角度和擦弹环同一帧写上。橙魂逻辑下一拍也会再写一次。回头之后也每帧再写，符号翻转不会把环清掉。</summary>
        private void Face(float radians)
        {
            DanmakuOrangeSoulGameplay.SetFacingRadians(radians);
            HoldGrazeFrame();
        }

        /// <summary>
        /// Orange-soul graze mask and the graze frame stay up for the whole turn, including after
        /// <see cref="DanmakuOrangeSoulGameplay.SetForwardSign"/> flips to +1. 0 and π keep the same axis.
        /// </summary>
        private void HoldGrazeFrame()
        {
            var radians = DanmakuOrangeSoulGameplay.FacingRadians;
            DanmakuGraze.SetLyingFlat(true);
            DanmakuGraze.SetTipRadians(radians);
            if (!GodotObject.IsInstanceValid(_soul.Node))
                return;

            _soul.Node.ClipContents = false;
            _soul.GrazeAppear.SetLyingFlat(true);
            _soul.GrazeAppear.SetTipRadians(radians);
            _soul.GrazeAppear.SetHoldFrame(true);
        }

        private void ApplyWorldScale(float scale)
        {
            scale = Mathf.Clamp(scale, 0.05f, 1f);
            DanmakuOrangeSoulGameplay.WorldTimeScale = scale;
            _slow?.Apply(scale);
        }

        private void PlacePrompt()
        {
            if (_prompt == null || !GodotObject.IsInstanceValid(_soul.Node))
                return;

            var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
            var y = center.Y - DanmakuCrySoulCloseup.FrameHalf - PromptGapPx - DanmakuZHoldPrompt.KeyHalfHeight;
            var viewport = _soul.Node.GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero;
            var margin = DanmakuZHoldPrompt.KeyHalfHeight + 4f;
            var x = center.X;
            if (viewport.X > margin * 2f)
                x = Mathf.Clamp(x, margin, viewport.X - margin);
            if (viewport.Y > margin * 2f)
                y = Mathf.Clamp(y, margin, viewport.Y - margin);
            _prompt.SetAnchorGlobal(new Vector2(x, y));
        }

        /// <summary>
        /// 假拼刀特写不要宽橙框包着魂。整棵战斗框 <c>Visible = false</c>（边、内底、边框星一起走），
        /// 不把这块框抬到暗幕上。暗幕自己盖画面；慢动作已经把框排除，不靠 Z。
        /// 魂改挂到房间上的空宿主，原点对齐内底，逻辑坐标不变，所以仍是正常大小。
        /// 中带星留在框里，特写这一拍跟着框一起不画，判定还在；回头时框打开就回到原位。
        /// </summary>
        private void HideWideArena()
        {
            if (_closeupArenaHidden || !GodotObject.IsInstanceValid(_arena.Node) || !GodotObject.IsInstanceValid(_soul.Node))
                return;

            var interior = _arena.Interior;
            var room = _arena.Node.GetParent();
            if (!GodotObject.IsInstanceValid(interior) || room == null || !GodotObject.IsInstanceValid(room))
                return;

            var host = new Control
            {
                Name = "CryCloseupSoulHost",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ClipContents = false,
                ClipChildren = CanvasItem.ClipChildrenMode.Disabled,
                ZAsRelative = false,
                ZIndex = CloseupSoulHostZ,
            };
            room.AddChildSafely(host);
            host.ZAsRelative = false;
            host.ZIndex = CloseupSoulHostZ;
            _closeupHost = host;
            AlignCloseupHost();

            _soulHome = _soul.Node.GetParent() as Control;
            _soulHomeIndex = _soul.Node.GetIndex();
            _soulZ = _soul.Node.ZIndex;
            _soulZRelative = _soul.Node.ZAsRelative;
            var position = _soul.Node.Position;
            _soul.ReparentTo(host);
            _soul.Node.Position = position;
            if (_soul.Node.GetParent() != host)
            {
                host.QueueFree();
                _closeupHost = null;
                _soulHome = null;
                return;
            }

            DanmakuOrangeSoulScroll.SetCloseupSuppressed(true);
            _arenaWasVisible = _arena.Node.Visible;
            _arena.Node.Visible = false;
            _closeupArenaHidden = true;
        }

        /// <summary>
        /// 宿主和战斗框同一个父节点。用框和内底的本地变换对齐，不读 GlobalPosition，
        /// 框 <c>Visible = false</c> 之后原点也不会漂。
        /// </summary>
        private void AlignCloseupHost()
        {
            var host = _closeupHost;
            var interior = _arena.Interior;
            if (host == null
                || !GodotObject.IsInstanceValid(host)
                || !GodotObject.IsInstanceValid(_arena.Node)
                || !GodotObject.IsInstanceValid(interior)
                || host.GetParent() != _arena.Node.GetParent())
                return;

            var arena = _arena.Node;
            var scale = new Vector2(arena.Scale.X * interior.Scale.X, arena.Scale.Y * interior.Scale.Y);
            if (!host.Scale.IsEqualApprox(scale))
                host.Scale = scale;

            var rotation = arena.Rotation + interior.Rotation;
            if (!Mathf.IsEqualApprox(host.Rotation, rotation))
                host.Rotation = rotation;

            var offset = interior.Position * arena.Scale;
            if (Mathf.Abs(arena.Rotation) > 0.0001f)
                offset = offset.Rotated(arena.Rotation);
            var position = arena.Position + offset;
            if (!host.Position.IsEqualApprox(position))
                host.Position = position;

            if (!host.Size.IsEqualApprox(interior.Size))
                host.Size = interior.Size;
        }

        /// <summary>
        /// 特写结束。先尽量把魂送回内底。送不回去也要把宽橙框的 Visible 放回特写前的值，
        /// 并关掉灰杆压制，免得框一直藏着、灰杆也不再画。
        /// 魂还挂在宿主上时不释放宿主，避免把魂一起清掉；<see cref="Cleanup"/> 和回头开始会再试一次。
        /// </summary>
        private void RestoreWideArena()
        {
            if (!_closeupArenaHidden && _closeupHost == null)
            {
                DanmakuOrangeSoulScroll.SetCloseupSuppressed(false);
                return;
            }

            try
            {
                ReturnSoulFromCloseupHost();
            }
            catch (Exception)
            {
                // 送回中途抛错也不能挡住下面的放开。
            }
            finally
            {
                _closeupArenaHidden = false;
                if (GodotObject.IsInstanceValid(_arena.Node))
                    _arena.Node.Visible = _arenaWasVisible;

                DanmakuOrangeSoulScroll.SetCloseupSuppressed(false);

                if (!SoulStillOnCloseupHost())
                {
                    if (_closeupHost != null && GodotObject.IsInstanceValid(_closeupHost))
                        _closeupHost.QueueFree();

                    _closeupHost = null;
                    _soulHome = null;
                    _soulHomeIndex = -1;
                }
            }
        }

        /// <summary>把魂送回内底。失败就留在宿主上，由 <see cref="RestoreWideArena"/> 放开框。</summary>
        private void ReturnSoulFromCloseupHost()
        {
            if (!GodotObject.IsInstanceValid(_soul.Node))
                return;

            var position = _soul.Node.Position;
            var home = _soulHome != null && GodotObject.IsInstanceValid(_soulHome)
                ? _soulHome
                : _arena.Interior;
            if (home != null && GodotObject.IsInstanceValid(home) && _soul.Node.GetParent() != home)
            {
                _soul.ReparentTo(home);
                if (_soul.Node.GetParent() == home)
                {
                    _soul.Node.Position = position;
                    if (_soulHomeIndex >= 0 && _soulHomeIndex < home.GetChildCount())
                        home.MoveChild(_soul.Node, _soulHomeIndex);
                }
            }

            if (!SoulStillOnCloseupHost())
            {
                _soul.Node.ZAsRelative = _soulZRelative;
                _soul.Node.ZIndex = _soulZ;
            }
        }

        private bool SoulStillOnCloseupHost() =>
            _closeupHost != null
            && GodotObject.IsInstanceValid(_closeupHost)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.Node.GetParent() == _closeupHost;

        private void FreeDim()
        {
            _dim?.Free();
            _dim = null;
        }

        private static float EaseOut(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return 1f - (1f - t) * (1f - t);
        }

        private static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            var u = 1f - t;
            return 1f - u * u * u;
        }

        private static float EaseInOut(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
