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
/// 魂的 X 锁住（<c>chargetype = 1</c>），世界向左滚。鹿的 Spine 一直在框上方，X 跟着世界。
/// 中带沿滚屏六种站，间距是 1.3 × <see cref="DanmakuArena.ComputeOrangeSoulOuterSize"/> 的外宽：
/// A/B 同一 X 对称摆（开场那对就是回卷后的结束条件）、C 反向竖对、D 三星公转、E 上传送带、F 下传送带。
/// 草图上的灰线只是振幅帽，不生成实体墙。
/// 蓝锯齿是另一层环境，不占 A–F。齿尖深度钉死，最窄走廊正好一颗画出的魂高。
/// 边框星钉在框边上，<c>FollowsWorld=false</c>，伤害 0，不可消，没有 FIRST=8。中带星 FIRST=8，可消。
/// 水平距离第一次落到 180 DR：先黄聚光和世界慢动作（不碰 <c>Engine.TimeScale</c> / FreezeTime），
/// Z 仍是真正的橙魂蓄力。然后咆哮：清蓄力、至少 8 个逻辑帧减速、至少 10 个逻辑帧把尖头转 180°、
/// 再翻转 <c>fakecamxspeedbase</c> 让中带和鹿跟世界倒卷。战斗框保持平放，不旋转 180°。
/// 咆哮不打鹿。回卷后越过原来那对 A/B 结束。结算只上耳鸣，不再打第二下 8。
/// </summary>
internal static class DanmakuCeremonialBeastCryPattern
{
    internal const int PatternId = 62;

    /// <summary>中带星和蓝锯齿的接触伤害，和 <c>SingleAttackIntent(8)</c> 同一个字面量。咆哮、聚光、边框星都不打这一下。</summary>
    internal const int StarContactDamage = 8;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>1.8×100 DR。不是冲刺多推的那约 76 DR。</summary>
    private const float RoarDistanceDr = 180f;

    private const float RoarDistancePx = RoarDistanceDr * PixelScale;

    /// <summary>一轮的水平间距 = 1.3 × <see cref="DanmakuArena.ComputeOrangeSoulOuterSize"/> 的宽。不用 336。</summary>
    private const float RoundSpacingScale = 1.3f;

    /// <summary>
    /// 开场 A/B 在尖头前方多远，按外宽的比例。
    /// 让它们落在框内偏右，是先遇到的同一 X 上下星，回卷后也用这一对结束。
    /// </summary>
    private const float PairLeadFrac = 0.45f;

    /// <summary>聚光淡入的逻辑帧。这一拍在咆哮之前，不能省。</summary>
    private const int SpotlightInLogicFrames = 8;

    /// <summary>
    /// 黄光停满再咆哮。淡入加停满约半秒，慢动作下鹿还在魂前方，然后黄光一直留到尖头转完。
    /// </summary>
    private const int SpotlightHoldLogicFrames = 8;

    /// <summary>硬验收 (b)：减速不少于 8 个橙魂逻辑帧（30fps）。这里用 12。</summary>
    private const int DecelLogicFrames = 12;

    /// <summary>硬验收 (c)：尖头转到新前方不少于 10 个逻辑帧。这里用 14。减速期间不转。</summary>
    private const int TurnLogicFrames = 14;

    /// <summary>符号已经翻过之后，把镜头从 0 收到新的基础速度。</summary>
    private const int RewindAccelLogicFrames = 8;

    /// <summary>
    /// 聚光期间的世界倍率。只乘橙魂的 <see cref="DanmakuOrangeSoulGameplay.WorldTimeScale"/>
    /// 和场景慢动作，不碰 <c>Engine.TimeScale</c>，也不 FreezeTime。
    /// </summary>
    private const float SpotlightWorldScale = 0.30f;

    private const float BobOmega = 2.4f;

    private const float PairSpin = 2.2f;

    /// <summary>C 在振幅帽之间来回的速度（屏幕 px/秒，再乘世界倍率）。</summary>
    private const float OpposingSpeedPx = 150f;

    private const float OrbitOmega = 1.55f;

    private const float ConveyorBeltPxPerSec = 40f;

    private const int ConveyorCount = 3;

    private const float ConveyorSpacingPx = 42f;

    private const float BorderStepPx = 88f;

    private const float ToothWidthPx = 46f;

    /// <summary>回卷时，星星中心要比尖头前方再过去这么多，才算越过。</summary>
    private const float PassSlackPx = 36f;

    private const float DeerAboveGapPx = 18f;

    private const float MaxRunSec = 90f;

    private const float EndHoldSec = 0.2f;

    private const float DimAlpha = 0.74f;

    private const float DimOutSec = 0.35f;

    private const int DimZ = 3000;

    private const int ArenaOverDimZ = DimZ + 1;

    private const int BeastZ = DimZ + 10;

    private const int PromptZ = DimZ + 20;

    private const float PromptGapPx = 30f;

    private const string RoarSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";

    private static readonly Color SpotlightYellow = new(1f, 0.9f, 0.28f, 1f);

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

        private float _deerPlaceY;

        private float _speedAtRoar;

        private float _rewindBase;

        private bool _pairAhead;

        private DanmakuScreenDim? _dim;

        private float _spotWeight;

        private bool _dimFading;

        private bool _arenaLifted;

        private int _arenaZ;

        private bool _arenaZRelative;

        private DanmakuWorldSlowMotion? _slow;

        private DanmakuZHoldPrompt? _prompt;

        private Node2D? _beam;

        private Polygon2D? _beamWide;

        private Polygon2D? _beamCore;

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
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            // 战斗框是平的。回头只改假镜头和尖头，这里不转框。
            _arena.Node.Rotation = 0f;

            if (_rig != null && _rig.IsValid)
            {
                _rig.Lift(BeastZ);
                _rig.PlayStand();
            }
        }

        internal void Spawn()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var outerW = _arena.ComputeOrangeSoulOuterSize().X;
            var round = RoundSpacingScale * outerW;
            var soulX = _soul.GetHitbox().GetCenter().X;
            _entryCam = DanmakuOrangeSoulGameplay.FakeCamXDr;
            _pairAnchorX = soulX + PairLeadFrac * outerW;
            // 沿滚屏从近到远：A/B、C、D、E、F。蓝锯齿夹在站与站中间。
            var stationC = _pairAnchorX + round;
            var stationD = _pairAnchorX + round * 2f;
            var stationE = _pairAnchorX + round * 3f;
            var stationF = _pairAnchorX + round * 4f;
            _deerAnchorX = stationF + round * 0.55f + RoarDistancePx;

            SpawnBorder(bounds);
            var caps = ComputeAmplitudeCaps(bounds.Size.Y);
            SpawnPair(caps);
            SpawnOpposing(stationC, caps);
            SpawnOrbit(stationD, caps);
            SpawnConveyor(stationE, caps, top: true, ConveyorBeltPxPerSec);
            SpawnConveyor(stationF, caps, top: false, -ConveyorBeltPxPerSec);
            SpawnNarrowers(bounds.Size.Y, round);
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
                SyncDeer();
                TickPresentation(dt);

                if (_phase == Phase.Approach)
                {
                    var dist = DeerLeft() - _soul.GetHitbox().GetCenter().X;
                    if (dist <= RoarDistancePx)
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
            }
        }

        internal void Cleanup()
        {
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.InterruptCharge();

            _slow?.Restore();
            _slow = null;
            if (_prompt != null)
            {
                _prompt.Free();
                _prompt = null;
            }

            FreeBeam();
            FreeDim();
            _rig?.Restore();
        }

        private readonly struct AmplitudeCaps
        {
            internal AmplitudeCaps(float top, float bottom)
            {
                Top = top;
                Bottom = bottom;
            }

            internal float Top { get; }

            internal float Bottom { get; }

            internal float Span => Mathf.Max(0f, Bottom - Top);

            internal float Mid => (Top + Bottom) * 0.5f;
        }

        /// <summary>草图灰线：中带星的振幅帽。只用来夹运动，不生成碰撞。</summary>
        private static AmplitudeCaps ComputeAmplitudeCaps(float height)
        {
            var fringe = DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx;
            var top = fringe;
            var bottom = height - fringe;
            var soul = DanmakuCeremonialBeastCryStarBullet.DrawnSoulHeightPx;
            if (bottom - top < soul * 2f)
            {
                top = soul;
                bottom = Mathf.Max(top + soul, height - soul);
            }

            return new AmplitudeCaps(top, bottom);
        }

        private void SpawnBorder(Rect2 bounds)
        {
            var width = Mathf.Max(1f, bounds.Size.X);
            var height = Mathf.Max(1f, bounds.Size.Y);
            var count = Mathf.Max(8, Mathf.FloorToInt(width / BorderStepPx));
            var step = width / count;
            for (var edge = 0; edge < 2; edge++)
            {
                var top = edge == 0;
                for (var i = 0; i < count; i++)
                {
                    var salt = edge * 1000 + i;
                    var extent = BorderExtent(salt);
                    var jitter = salt % 17 - 8;
                    var x = (i + 0.5f) * step + jitter;
                    var y = top ? extent * 0.5f - 2f : height - extent * 0.5f + 2f;
                    // 边框星只钉在框上。伤害参数传了也会被 Create 收成 0，并且不可消。
                    _field.Spawn(DanmakuCeremonialBeastCryStarBullet.Create(
                        DanmakuCeremonialBeastCryStarKind.Border,
                        new Vector2(x, y),
                        extent,
                        _entryCam,
                        salt * 0.17f,
                        ((salt & 1) == 0 ? 0.6f : -0.6f),
                        0f,
                        0f,
                        0f,
                        0,
                        _enemy));
                }
            }
        }

        private void SpawnPair(AmplitudeCaps caps)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var upperY = caps.Top + caps.Span * 0.30f;
            var lowerY = caps.Bottom - caps.Span * 0.30f;
            // 峰值刚好碰到灰线，正弦到不了线外。线不是墙。
            var amp = Mathf.Max(8f, upperY - (caps.Top + half));
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, upperY, -amp, PairSpin, 0f);
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, lowerY, amp, -PairSpin, 0f);
        }

        private void SpawnOpposing(float x, AmplitudeCaps caps)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var min = caps.Top + half;
            var max = caps.Bottom - half;
            if (max <= min)
                return;

            SpawnMid(
                DanmakuCeremonialBeastCryStarKind.Opposing,
                x,
                min,
                0f,
                PairSpin,
                0f,
                travelSpeed: OpposingSpeedPx,
                travelMin: min,
                travelMax: max);
            SpawnMid(
                DanmakuCeremonialBeastCryStarKind.Opposing,
                x,
                max,
                0f,
                -PairSpin,
                0f,
                travelSpeed: -OpposingSpeedPx,
                travelMin: min,
                travelMax: max);
        }

        private void SpawnOrbit(float x, AmplitudeCaps caps)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var radius = Mathf.Min(78f, caps.Span * 0.5f - half - 6f);
            if (radius < 12f)
                return;

            for (var i = 0; i < 3; i++)
            {
                var spin = i == 1 ? -1.8f : 1.8f;
                SpawnMid(
                    DanmakuCeremonialBeastCryStarKind.Orbit,
                    x,
                    caps.Mid,
                    0f,
                    spin,
                    0f,
                    orbitRadius: radius,
                    orbitOmega: OrbitOmega,
                    orbitPhase: i * Mathf.Tau / 3f);
            }
        }

        private void SpawnConveyor(float x, AmplitudeCaps caps, bool top, float belt)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var y0 = top ? caps.Top + half + 4f : caps.Bottom - half - 4f;
            var step = top ? ConveyorSpacingPx : -ConveyorSpacingPx;
            for (var i = 0; i < ConveyorCount; i++)
            {
                var y = y0 + i * step;
                if (y < caps.Top + half || y > caps.Bottom - half)
                    break;

                var spin = (i & 1) == 0 ? 1.5f : -1.5f;
                SpawnMid(DanmakuCeremonialBeastCryStarKind.Conveyor, x, y, 0f, spin, belt);
            }
        }

        private void SpawnNarrowers(float height, float round)
        {
            var soulH = Mathf.Max(
                DanmakuCeremonialBeastCryStarBullet.DrawnSoulHeightPx,
                DanmakuSoul.HitboxSize.Y);
            var intrusion = DanmakuCeremonialBeastCryStarBullet.NailIntrusionDepth(height, soulH);
            if (intrusion < 8f)
                return;

            var budget = Mathf.Min(ToothWidthPx * 9f, Mathf.Max(ToothWidthPx * 3f, round * 0.36f));
            var count = Mathf.Max(3, Mathf.FloorToInt(budget / ToothWidthPx));
            var width = count * ToothWidthPx;
            // A/B 与 C、C 与 D、D 与 E、E 与 F 之间各一道，不和站重叠。
            for (var i = 0; i < 4; i++)
            {
                var centerX = _pairAnchorX + (i + 0.5f) * round;
                var left = centerX - width * 0.5f;
                SpawnToothStrip(left, 0f, width, intrusion, count, tipDown: true);
                SpawnToothStrip(left, height - intrusion, width, intrusion, count, tipDown: false);
            }
        }

        private void SpawnToothStrip(float left, float top, float width, float intrusion, int count, bool tipDown)
        {
            var tris = new Vector2[count * 3];
            for (var i = 0; i < count; i++)
            {
                var x0 = i * ToothWidthPx;
                var x1 = x0 + ToothWidthPx;
                var mid = (x0 + x1) * 0.5f;
                var o = i * 3;
                if (tipDown)
                {
                    // 底边贴框边，齿尖正好在 intrusion。再深就没有。
                    tris[o] = new Vector2(x0, 0f);
                    tris[o + 1] = new Vector2(x1, 0f);
                    tris[o + 2] = new Vector2(mid, intrusion);
                }
                else
                {
                    tris[o] = new Vector2(x0, intrusion);
                    tris[o + 1] = new Vector2(x1, intrusion);
                    tris[o + 2] = new Vector2(mid, 0f);
                }
            }

            _field.Spawn(DanmakuCeremonialBeastCryStarBullet.CreateNarrower(
                new Vector2(left, top),
                new Vector2(width, intrusion),
                tris,
                _entryCam,
                _damage,
                _enemy));
        }

        private void SpawnMid(
            DanmakuCeremonialBeastCryStarKind kind,
            float x,
            float y,
            float bobAmp,
            float spinRate,
            float belt,
            float orbitRadius = 0f,
            float orbitOmega = 0f,
            float orbitPhase = 0f,
            float travelSpeed = 0f,
            float travelMin = 0f,
            float travelMax = 0f)
        {
            _field.Spawn(DanmakuCeremonialBeastCryStarBullet.Create(
                kind,
                new Vector2(x, y),
                DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx,
                _entryCam,
                0f,
                spinRate,
                bobAmp,
                BobOmega,
                belt,
                _damage,
                _enemy,
                orbitRadius,
                orbitOmega,
                orbitPhase,
                travelSpeed,
                travelMin,
                travelMax));
        }

        /// <summary>边框星高度 56–120，稳定散列，不每帧新造。</summary>
        private static float BorderExtent(int salt)
        {
            var n = (uint)salt * 1103515245u + 12345u;
            var t = (n % 1000) / 999f;
            return Mathf.Lerp(56f, DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx, t);
        }

        private void BeginSpotlight()
        {
            _phase = Phase.Spotlight;
            _phaseFrames = 0f;
            _spotWeight = 0f;
            _dimFading = false;
            var room = NCombatRoom.Instance;
            if (room != null && GodotObject.IsInstanceValid(room))
            {
                _dim = DanmakuScreenDim.Create(room, DimZ);
                LiftArena();
                _slow = DanmakuWorldSlowMotion.Capture(room, _arena.Node, _dim.Node);
            }

            EnsureBeam();
            ApplyWorldScale(1f);
            // 提示只读真实蓄力环。Z 就是橙魂蓄力，用来诱你冲，不是确认键。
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
            TickBeam();
            if (_dimFading && _spotWeight <= 0f)
            {
                FreeBeam();
                FreeDim();
            }
        }

        /// <summary>
        /// (a) 同一帧清掉 chargecon / chargetimer / dashing / fakecamxspeedadditional / dashtimer，冲刺中也清。
        /// 清完立刻用覆盖速度接住刚才的镜头速度，后面的减速才看得到，而不是把冲刺瞬间吃掉。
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
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);
            PlayRoar();
        }

        private void TickDecel(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var u = EaseOut(Mathf.Clamp(_phaseFrames / DecelLogicFrames, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(_speedAtRoar, 0f, u);
            // 尖头先不动。转 180° 是下一拍，不和减速叠在同一段缓动里。
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);
            if (_phaseFrames < DecelLogicFrames)
                return;

            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);
            _phase = Phase.Turn;
            _phaseFrames = 0f;
        }

        private void TickTurn(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var u = EaseInOut(Mathf.Clamp(_phaseFrames / TurnLogicFrames, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            DanmakuOrangeSoulGameplay.SetFacingRadians(Mathf.Lerp(0f, Mathf.Pi, u));
            // 基础速度的符号还没翻，框也不转。
            if (_phaseFrames < TurnLogicFrames)
                return;

            DanmakuOrangeSoulGameplay.SetFacingRadians(Mathf.Pi);
            BeginRewind();
        }

        /// <summary>
        /// (d) 翻转 fakecamxspeedbase 的符号。中带星和鹿读 FakeCamX，会跟世界一起倒卷。
        /// 「战斗框掉头」指的是这一下假镜头，不是把平的框旋转 180°。
        /// </summary>
        private void BeginRewind()
        {
            _phase = Phase.RewindAccel;
            _phaseFrames = 0f;
            DanmakuOrangeSoulGameplay.SetForwardSign(1f);
            DanmakuOrangeSoulGameplay.SetFacingRadians(Mathf.Pi);
            _rewindBase = -DanmakuOrangeSoulGameplay.CameraBaseDr;
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(_rewindBase);
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.Node.Rotation = 0f;

            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            _slow?.Restore();
            _slow = null;
            _dimFading = true;
            _prompt?.Retire();
        }

        private void TickRewindAccel(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var u = EaseOut(Mathf.Clamp(_phaseFrames / RewindAccelLogicFrames, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(0f, _rewindBase, u);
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
        /// 回卷时 A/B 先在新的前方，再被甩到身后，才算越过最后一对。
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
            if (rel > PassSlackPx)
                _pairAhead = true;
            return _pairAhead && rel < -PassSlackPx;
        }

        private float DeerLeft() =>
            _deerAnchorX + (DanmakuOrangeSoulGameplay.FakeCamXDr - _entryCam) * PixelScale;

        private void SyncDeer()
        {
            if (_rig == null || !_rig.IsValid || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return;

            _rig.UpdateShape();
            var bounds = _rig.Bounds;
            if (bounds.Size.X < 1f || bounds.Size.Y < 1f)
                return;

            var target = interior.GetGlobalTransform() * new Vector2(DeerLeft(), 0f);
            var desiredBottom = _arena.Node.GetGlobalRect().Position.Y - DeerAboveGapPx;
            _deerPlaceX += target.X - bounds.Position.X;
            _deerPlaceY += desiredBottom - bounds.End.Y;
            _rig.Place(_deerPlaceX, _deerPlaceY);
        }

        private void ApplyWorldScale(float scale)
        {
            scale = Mathf.Clamp(scale, 0.05f, 1f);
            DanmakuOrangeSoulGameplay.WorldTimeScale = scale;
            _slow?.Apply(scale);
        }

        private void EnsureBeam()
        {
            if (_beam != null)
                return;

            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return;

            var h = Mathf.Max(1f, interior.Size.Y);
            _beam = new Node2D
            {
                Name = "CryYellowSpotlight",
                ZAsRelative = true,
                ZIndex = 1,
            };
            _beamWide = new Polygon2D
            {
                Name = "Wide",
                Color = SpotlightYellow with { A = 0.22f },
                Polygon = BeamPolygon(h, 340f, 200f),
            };
            _beamCore = new Polygon2D
            {
                Name = "Core",
                Color = SpotlightYellow with { A = 0.55f },
                Polygon = BeamPolygon(h, 168f, 92f),
                Material = BeamAdd(),
            };
            _beam.AddChildSafely(_beamWide);
            _beam.AddChildSafely(_beamCore);
            interior.AddChildSafely(_beam);
            _beam.Visible = false;
        }

        private static Vector2[] BeamPolygon(float height, float topWidth, float bottomWidth) =>
        [
            new Vector2(-topWidth * 0.5f, 0f),
            new Vector2(topWidth * 0.5f, 0f),
            new Vector2(bottomWidth * 0.5f, height),
            new Vector2(-bottomWidth * 0.5f, height),
        ];

        private void TickBeam()
        {
            if (_beam == null || !GodotObject.IsInstanceValid(_beam))
                return;

            var weight = Mathf.Clamp(_spotWeight, 0f, 1f);
            _beam.Visible = weight > 0.02f;
            if (!_beam.Visible)
                return;

            var soulX = _soul.GetHitbox().GetCenter().X;
            var deerX = DeerLeft();
            _beam.Position = new Vector2((soulX + deerX) * 0.5f, 0f);
            var pulse = 0.82f + 0.18f * Mathf.Sin(_runTime * 7f);
            if (_beamWide != null)
                _beamWide.Color = SpotlightYellow with { A = 0.36f * weight * pulse };
            if (_beamCore != null)
                _beamCore.Color = SpotlightYellow with { A = 0.88f * weight * pulse };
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

        private void FreeBeam()
        {
            if (_beam != null && GodotObject.IsInstanceValid(_beam))
                _beam.QueueFree();

            _beam = null;
            _beamWide = null;
            _beamCore = null;
        }

        private void FreeDim()
        {
            _dim?.Free();
            _dim = null;
            if (!_arenaLifted || !GodotObject.IsInstanceValid(_arena.Node))
            {
                _arenaLifted = false;
                return;
            }

            _arenaLifted = false;
            _arena.Node.ZIndex = _arenaZ;
            _arena.Node.ZAsRelative = _arenaZRelative;
        }

        private static CanvasItemMaterial BeamAdd() => new()
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            LightMode = CanvasItemMaterial.LightModeEnum.Unshaded,
        };

        private static float EaseOut(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return 1f - (1f - t) * (1f - t);
        }

        private static float EaseInOut(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }
    }
}
