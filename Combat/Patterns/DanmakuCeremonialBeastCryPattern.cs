using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽 id=62 难度 0：橙魂宽框里的野兽咆哮。<c>d=1</c> 是敲钟的封闭框，见 <c>DanmakuCeremonialBeastCryPattern.Bells.cs</c>。
/// 魂的 X 锁住（<c>chargetype = 1</c>），世界向左滚。鹿只抬绘制层，和 id=61 d=1/2/3 一样，世界 Y 留在原位，X 跟着世界。
/// 上下边框的四芒星随滚屏沿当前框边循环，没有蓝锯齿。
/// 中带由三块运动模板组成，块的先后每次随机，块与块之间的空隙相同，高度不变：
/// 1 号时钟式一对（顺时针、逆时针各一根，四颗首尾相接，绕中轴上的枢轴转）；
/// 2 号公转式三组（尖朝下的大三角：左上顺时针、右上逆时针、正下逆时针）；
/// 3 号传送带一对（向上、向下）。最后一块后面是特写触发距离，再后面是鹿。
/// 时钟的针长让外端那颗正好落在贴顶、贴底的魂上，所以针竖直时贴边也躲不过；针在另一半圈时才有路。
/// 公转每组半径仍是 1.3×1.2，角速度按这个放大补偿，圆变大并不转得更快。上两组同高，下组在中轴下方同样的深度。
/// 第一块的左缘是回卷结束锚。其余块都在它右边，回卷先过它们，越过这里时开场已经过完。
/// 中带和边框星接触伤害 12，可擦弹、不可消。
/// 尖头离鹿的接触点大约 180 DR（1.8 × 100 DR 满蓄冲刺，不是镜头多推的那一截）：开场尺寸的特写（不套战斗框、不放大魂）、世界慢动作、魂上的长按 Z。
/// 特写把魂挂到框外，不另造一块包住魂的宽橙框。长条滚屏框（上下绿边、灰杆、边框星、中带星）留在暗幕上面。
/// 内底纯黑在特写期间保持不透明，和特写前同一块实心黑。魂在更高的空宿主上，填色在魂后面，不会把魂重新包进填色节点。
/// 不把整棵框 <c>Visible = false</c>，也不只摘绿边，也不在内底仍包着魂时把框抬到暗幕上，也不把填色调成半透明。回头开始时层级放回。
/// 特写时长是原来的 1.2 倍（淡入、停、减速、转身）。180 DR 仍只是开始距离。
/// 鹿的蓝雾走全场规则：离魂三次冲撞距离以内才叠，见 <c>DanmakuCeremonialBeastRig.NearFog.cs</c>。
/// Z 仍是橙魂蓄力，用来诱你冲，不是确认回头的键。咆哮按时间到，清掉这一下蓄力。
/// 然后很快减速、至少 10 个逻辑帧把尖头转 180°，再翻转假镜头，让中带和鹿倒卷。
/// 中带水平滚屏和直线、公转的角速度再乘 <see cref="DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale"/>（0.88）。传送带只慢水平，纵向仍是 1.25。
/// 尖啸挂在被抬起的身体上，和鹿同一层一起走，不留在 CombatVfxContainer 的旧中心点。
/// 特写里三层声波各把魂往左轻推一下，回头时清掉。
/// 战斗框保持平放。擦弹环跟着尖头，0 和 π 不交换判定轴。
/// 回卷后越过第一块的左缘结束。结算只上耳鸣，不再打第二下 8。
/// </summary>
internal static partial class DanmakuCeremonialBeastCryPattern
{
    internal const int PatternId = 62;

    /// <summary>中带星的接触伤害，和 <c>SingleAttackIntent(12)</c> 同一个字面量。咆哮、特写、边框星都不打这一下。</summary>
    internal const int StarContactDamage = 12;

    /// <summary>
    /// Same kind of absolute draw order id=61 uses (<c>DimZ + 10</c>).
    /// Above the dim (3000) and the battle box, below the Z prompt (3024).
    /// Applied in place on the creature sprite. It does not move world Y.
    /// </summary>
    internal const int BeastDrawZ = 3012;

    private const float StarGrazePoints = 1f;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>第一块的左缘，按内宽的比例。回卷结束读这个锚，不读已经被清掉的子弹。</summary>
    private const float PairAnchorFrac = 0.78f;

    /// <summary>
    /// Extra lead-in for the first block and the deer, in outer-widths.
    /// Shifts the whole set to the right of the soul so the first block is not on top of the heart at entry.
    /// Border stars do not read this.
    /// </summary>
    private const float SpawnLeadOuterFrac = 0.5f;

    /// <summary>最后一块的右缘再往前这么多外宽，是鹿左缘的接触点。</summary>
    private const float DeerPastFrac = 0.42f;

    /// <summary>特写淡入的逻辑帧。</summary>
    private const int SpotlightInLogicFrames = 8;

    /// <summary>淡入之后再停这么多逻辑帧才咆哮。满蓄要 16 帧，这里留得下一次真正的蓄力。</summary>
    private const int SpotlightHoldLogicFrames = 18;

    /// <summary>减速不少于 8 个橙魂逻辑帧。三次方缓出，停得很快，但还能看见。</summary>
    private const int DecelLogicFrames = 9;

    /// <summary>尖头转到新前方不少于 10 个逻辑帧。减速期间不转。</summary>
    private const int TurnLogicFrames = 18;

    /// <summary>
    /// Fake-clash close-up length. Spotlight, brake, and the 180° turn each take this times their
    /// previous frame count. 180 DR is only the distance where the close-up starts.
    /// </summary>
    private const float CloseupDurationScale = 1.2f;

    /// <summary>符号已经翻过之后，把镜头从 0 收到新的基础速度。</summary>
    private const int RewindAccelLogicFrames = 8;

    /// <summary>
    /// 特写期间的世界倍率。只乘橙魂的 <see cref="DanmakuOrangeSoulGameplay.WorldTimeScale"/>
    /// 和场景慢动作，不碰 <c>Engine.TimeScale</c>，也不 FreezeTime。
    /// </summary>
    private const float SpotlightWorldScale = 0.22f;

    private const float BobOmega = 2.4f;

    /// <summary>
    /// Angular rate of a clock hand, before the mid-band speed scales.
    /// Positive is counter-clockwise. The clockwise hand negates it. The four stars share it, so the hand stays straight.
    /// Same 1.40 as <see cref="OrbitOmega"/>. <see cref="DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale"/> multiplies on top.
    /// The idle-crossing phase lead reads this same value, times that pace scale.
    /// </summary>
    private const float LineOmega = 1.40f;

    /// <summary>
    /// Self-spin of a hand star. The ticker multiplies bullet motion scale on top. Sign alternates along the hand.
    /// </summary>
    private const float LineSpin = 1.8f;

    /// <summary>
    /// Angle at which the hand points straight up.
    /// Spawn offsets this by the idle-scroll travel, so the hand is upright when its pivot crosses the soul.
    /// </summary>
    private const float LinePhase = Mathf.Pi / 2f;

    /// <summary>1 号时钟式：四颗。枢轴那颗在中轴上，另外三颗依次往外。</summary>
    private const int ClockStarCount = 4;

    /// <summary>
    /// 相邻两颗判定之间最多留这么宽。魂判定是 16，比它窄才钻不过去。
    /// 显示边长 78 比判定宽，所以这个间距画出来是首尾相接、没有空隙。
    /// </summary>
    private const float ClockMaxHitGapPx = 15f;

    /// <summary>
    /// 块与块之间（以及同一块里两根针、两条传送带之间）的空隙，单位是针长。
    /// 量的是扫过范围的外缘，不是中心。名义内高上针长约 213，空隙也是 213。
    /// </summary>
    private const float BlockGapHands = 1f;

    /// <summary>
    /// Angular rate of one orbit group, before the mid-band speed scales and before the per-group sign.
    /// Positive is counter-clockwise. <see cref="PathScale"/> then divides by the radius growth,
    /// so the larger circle is not a faster spin. Was 1.55, nudged to 1.40 with <see cref="LineOmega"/>.
    /// The magnitude stays 1.40. <see cref="DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale"/> multiplies on top.
    /// Direction is <see cref="OrbitTopLeftOmegaSign"/> and the two siblings.
    /// </summary>
    private const float OrbitOmega = 1.40f;

    /// <summary>
    /// Sign stored on the top-left group's angular rate. Negative is clockwise.
    /// The ticker multiplies this by <see cref="OrbitOmega"/> and a positive path scale, so the sign
    /// is the whole direction. The three groups do not share one sign.
    /// </summary>
    private const float OrbitTopLeftOmegaSign = -1f;

    /// <summary>Sign stored on the top-right group. Positive is counter-clockwise, opposite the top-left group.</summary>
    private const float OrbitTopRightOmegaSign = 1f;

    /// <summary>Sign stored on the bottom-center group. Positive is counter-clockwise.</summary>
    private const float OrbitBottomOmegaSign = 1f;

    /// <summary>
    /// Distance between the top-left and top-right orbit centers, in orbit radii.
    /// The bottom group sits on the midpoint, so each top group is half of this out from the station.
    /// One radius piled the three rings together. Four radii still let a top group's star sprite
    /// overlap the bottom group's star at closest approach (about 11 px). 5.5 leaves 60.648 px of
    /// sprite daylight on that pair, less than one 78 px star, so the two still read as one clump.
    /// 6.2 reaches 95.980 (one sprite plus one soul hitbox is 94) and 127.231 px between the
    /// horizontal projections. Playtest still crowds that pair. Vertical depth is the hug depth
    /// and is not scaled, so the base stops at <see cref="OrbitColinearSpanFraction"/>.
    /// 6.5 is the last tenth that stays above the bar: vertical span 188.971, base 751.820,
    /// span − base×0.25 = 1.016. The check is strict, so the nominal interior does not warn.
    /// Closest top-to-bottom star centers are 189.406 apart, 111.406 px of sprite daylight
    /// (was 95.980). The swept circles' horizontal projections are 144.581 px apart (was 127.231).
    /// 6.54 crosses the bar.
    /// </summary>
    private const float OrbitGroupSideRadii = 6.5f;

    /// <summary>
    /// Vertical span / base below this reads as nearly colinear.
    /// The retired flattened rise was about 25 px on a 347 px step (about 0.07), and that layout
    /// still falls under this bar. A 6.5-radius base on the nominal interior is about 0.251,
    /// 1.016 px above this bar. Depth is not reduced to buy a wider base.
    /// </summary>
    private const float OrbitColinearSpanFraction = 0.25f;

    /// <summary>
    /// Idle camera for this pattern. <see cref="DanmakuOrangeSoulGameplay.CameraBaseDr"/> stays −16
    /// so cleanup can put it back. Rewind flips this paced value, not the unpaced −16, or the
    /// rewind would outrun the approach. Float32: −14.08 DR/logic frame, 844.8 px/s.
    /// </summary>
    private static float PacedCameraBaseDr =>
        DanmakuOrangeSoulGameplay.CameraBaseDr * DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale;

    /// <summary>
    /// One leftward step per roar-wave layer, in soul-node pixels. Negative is left.
    /// Three steps stack. Each eases on its own beat. Tension, not a knockback:
    /// a plow kick is 28 px, and the old roar shove of 96 was rejected.
    /// </summary>
    private const float WaveNudgePx = -5f;

    /// <summary>How long one step takes to arrive. Short enough that the three beats stay separate.</summary>
    private const float WaveNudgeEaseSec = 0.07f;

    /// <summary>
    /// Seconds after the roar. The scream is one effect with three visible layers
    /// (polar ring, streaks, distortion), not three timed particle bursts, so these are the keys.
    /// Decel is 0.36 s and the turn ends at 1.08 s. Rewind clears the shift.
    /// </summary>
    private const float WaveNudgeInnerSec = 0.12f;

    /// <summary>Second wave layer. Starts after the inner step has settled.</summary>
    private const float WaveNudgeMiddleSec = 0.40f;

    /// <summary>Third wave layer. Settles before the close-up ends.</summary>
    private const float WaveNudgeOuterSec = 0.68f;

    /// <summary>
    /// 边框星最大半径。净空带用它把普通中带圆心和边框错开。
    /// 直线外端和公转的上下两组会进入这条：边框星不造成伤害，贴边的魂还走得到。
    /// </summary>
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
    /// 特写期间魂的空宿主。高于暗幕和长条框，低于鹿（3012）和 Z 提示（3024）。
    /// 魂自己的 Z 是相对 +2，残影再往上几级，整叠仍停在鹿下面。
    /// </summary>
    private const int CloseupSoulHostZ = DimZ + 4;

    /// <summary>
    /// 长条滚屏框画在暗幕上，魂仍在它上面。内底填色保持不透明黑，魂不在这个填色节点里。
    /// </summary>
    private const int StripAboveDimZ = DimZ + 1;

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
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!run.Alive())
                return;

            run.Open();
            field.ConfigureBounds(arena.BulletCoordinateBounds);
            run.BeginSimulation();
            run.Spawn();
            await run.LoopAsync();
        }
        finally
        {
            run.Cleanup();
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
        private readonly Func<bool> _canAccessArena = DanmakuPhase.CaptureArenaStateAccess();

        private int? _fieldGeneration;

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

        /// <summary>Body-origin offset from the contact edge, locked once. Idle bounds must not drag X.</summary>
        private float _deerLeftBias;

        private bool _deerXSeated;

        private float _speedAtRoar;

        private float _rewindBase;

        /// <summary>Seconds since the roar. Negative means the close-up nudges are off.</summary>
        private float _roarTime = -1f;

        private bool _pairAhead;

        private DanmakuScreenDim? _dim;

        private float _spotWeight;

        private bool _dimFading;

        private bool _closeupActive;

        private bool _arenaWasVisible = true;

        private bool _stripLifted;

        private int _savedArenaZ;

        private bool _savedArenaZRelative = true;

        private bool _fillPinned;

        private Color _savedFill = DanmakuArena.FrameInteriorFill;

        private Control? _closeupHost;

        private Control? _soulHome;

        private int _soulHomeIndex = -1;

        private int _soulZ = 2;

        private bool _soulZRelative = true;

        private DanmakuWorldSlowMotion? _slow;

        private DanmakuZHoldPrompt? _prompt;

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

        private bool OwnsLiveField => _fieldGeneration is int generation
            && DanmakuArenaHost.IsAttachedArena(_arena)
            && GodotObject.IsInstanceValid(_field.Node) && _field.IsSimulationLive(generation);

        private bool CanRestoreSharedState => _canAccessArena()
            && DanmakuArenaHost.IsAttachedArena(_arena)
            && (_fieldGeneration == null || OwnsLiveField);

        internal void BeginSimulation()
        {
            _fieldGeneration = _field.SimulationGeneration;
            _field.BeginSimulation(_enemy, _soul);
        }

        internal bool Alive() =>
            GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && !_enemy.Creature.IsDead;

        internal void Open()
        {
            DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            DanmakuOrangeSoulScroll.Restart();
            DanmakuOrangeSoulScroll.Alpha = 1f;
            _soul.ScriptedMotion = false;
            // chargetype 默认就是 1，X 锁在框的固定比例上。基础速度为负：世界向左。尖头朝右。
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(PacedCameraBaseDr);
            DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
            Face(0f);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            _soul.GrazeAppear.Reset();
            // 战斗框是平的。回头只改假镜头和尖头，这里不转框。
            _arena.Node.Rotation = 0f;
            SyncGrazeOrientation();

            if (_rig != null && _rig.IsValid)
            {
                // Same absolute z as id=61. Sustain keeps the pin without moving world Y.
                _rig.Lift(BeastDrawZ);
                _rig.SustainAboveBox();
                _rig.PlayStand();
            }
        }

        /// <summary>
        /// 三块模板随机排序，块与块之间留同样的空隙。第一块的左缘就是回卷结束锚，最后一块的右缘再往前是鹿。
        /// 每块按扫过范围的外缘算宽度，所以空隙量的是画出来的空当，不是中心距。
        /// </summary>
        internal void Spawn()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var outerW = _arena.ComputeOrangeSoulOuterSize().X;
            _entryCam = DanmakuOrangeSoulGameplay.FakeCamXDr;
            _pairAnchorX = bounds.Position.X + bounds.Size.X * PairAnchorFrac + SpawnLeadOuterFrac * outerW;

            DanmakuCryBorderStars.Spawn(_field, bounds, _enemy, _damage, grazePoints: StarGrazePoints);

            var band = ComputeClearBand(bounds.Size.Y);
            var clock = ComputeClockHand(bounds);
            if (!clock.CoversHugs || !clock.Gapless)
            {
                GD.PushWarning(
                    "BBT cry 62 clock hand off spec "
                    + $"(hugs {clock.CoversHugs}, gapless {clock.Gapless}, "
                    + $"length {clock.Length:0.###}, spacing {clock.Spacing:0.###}).");
            }

            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var gap = clock.Length * BlockGapHands;
            var blocks = new List<Block>();

            var handReach = clock.Length + half;
            var handPitch = handReach * 2f + gap;
            blocks.Add(new Block(handReach, handPitch + handReach, x =>
            {
                SpawnClockHand(DanmakuCeremonialBeastCryStarKind.ClockwiseLine, x, clock);
                SpawnClockHand(DanmakuCeremonialBeastCryStarKind.CounterClockwiseLine, x + handPitch, clock);
            }));

            var orbit = ComputeOrbitTrio(bounds, band, clock.AxisY);
            if (orbit.Ok)
            {
                var orbitReach = orbit.HalfBase + orbit.Radius + half;
                blocks.Add(new Block(orbitReach, orbitReach, x => SpawnOrbitGroups(x, bounds, clock.AxisY, orbit)));
            }
            else
            {
                GD.PushWarning("BBT cry 62 orbit trio skipped (clear band too short for one circle).");
            }

            var beltPitch = half * 2f + gap;
            blocks.Add(new Block(half, beltPitch + half, x =>
            {
                SpawnConveyor(x, bounds.Size.Y, upward: true);
                SpawnConveyor(x + beltPitch, bounds.Size.Y, upward: false);
            }));

            var rng = new RandomNumberGenerator();
            DanmakuPatternRandom.Initialize(rng, "beast.cry.block-order");
            for (var i = blocks.Count - 1; i > 0; i--)
            {
                var j = rng.RandiRange(0, i);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }

            var left = _pairAnchorX;
            var right = left;
            foreach (var block in blocks)
            {
                var anchor = left + block.LeftReach;
                block.Spawn(anchor);
                right = anchor + block.RightReach;
                left = right + gap;
            }

            _deerAnchorX = right + DeerPastFrac * outerW;
            SyncDeer();
        }

        /// <summary>一块模板：锚点左右各扫到多远，以及在锚点上生成。</summary>
        private readonly record struct Block(float LeftReach, float RightReach, Action<float> Spawn);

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

                SyncGrazeOrientation();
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
            try
            {
                if (CanRestoreSharedState)
                {
                    DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
                    DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
                    DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
                    Face(0f);
                    ClearWaveNudges();
                    DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
                    DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
                    if (DanmakuOrangeSoulGameplay.IsActive)
                        DanmakuOrangeSoulGameplay.InterruptCharge();
                    if (GodotObject.IsInstanceValid(_soul.Node))
                        _soul.GrazeAppear.SetHoldFrame(false);

                    RestoreWideArena();
                    _field.DestroyBulletsWhere(b => b.CryStarRuntime is { Kind: DanmakuCeremonialBeastCryStarKind.Border });
                }
            }
            finally
            {
                // 旧阶段也须释放独占演出；宿主仍挂着共享魂时等魂离开再释放，不能连魂一起删除。
                FreeCloseupHost();
                _slow?.Restore();
                _slow = null;
                _prompt?.Free();
                _prompt = null;
                FreeDim();
                _rig?.Restore();
                if (OwnsLiveField)
                    _field.EndSimulation();
                _fieldGeneration = null;
            }
        }

        private void FreeCloseupHost()
        {
            var host = _closeupHost;
            if (host == null || !GodotObject.IsInstanceValid(host))
                return;
            _closeupHost = null;
            _soulHome = null;
            if (!GodotObject.IsInstanceValid(_soul.Node) || _soul.Node.GetParent() != host)
            {
                host.QueueFree();
                return;
            }

            void FreeAfterSoulLeaves()
            {
                if (GodotObject.IsInstanceValid(_soul.Node) && _soul.Node.GetParent() == host)
                    return;
                host.ChildOrderChanged -= FreeAfterSoulLeaves;
                host.QueueFree();
            }
            host.ChildOrderChanged += FreeAfterSoulLeaves;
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

        /// <summary>
        /// Interior Y a mid-band center would use to stay clear of the border sprites
        /// (border reach 60, plus half a mid-band star, plus 8). The clock hands do not clamp to this.
        /// 中带中心使用这段净空；贴上下边也会接触随框滚动的边框星。
        /// </summary>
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

        /// <summary>
        /// 1 号时钟式的一根针。枢轴那颗在中轴上，另外三颗依次往外，四颗共用一个角度。
        /// 针长让外端那颗的中心正好落在贴顶、贴底的魂的中心上，竖直时判定整颗盖住贴边的魂。
        /// 相邻间距是针长的三分之一，判定之间的缝比魂窄，画出来首尾相接。
        /// </summary>
        private readonly struct ClockHand
        {
            internal float Length { get; init; }

            internal float Spacing { get; init; }

            internal float AxisY { get; init; }

            /// <summary>针竖直时外端判定盖住贴顶、贴底的魂。</summary>
            internal bool CoversHugs { get; init; }

            /// <summary>相邻判定之间的缝不超过 <see cref="ClockMaxHitGapPx"/>。</summary>
            internal bool Gapless { get; init; }
        }

        private static ClockHand ComputeClockHand(Rect2 bounds)
        {
            var axisY = bounds.GetCenter().Y;
            ClampedSoulNodeY(bounds, out var nodeTop, out var nodeBottom);
            var soulHalf = DanmakuSoul.HitboxSize.Y * 0.5f;
            var topSoul = nodeTop + soulHalf;
            var bottomSoul = nodeBottom + soulHalf;
            var length = Mathf.Max(0f, Mathf.Max(axisY - topSoul, bottomSoul - axisY));
            var spacing = length / Math.Max(1, ClockStarCount - 1);
            var hit = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * DanmakuCeremonialBeastCryStarBullet.HitboxScale;
            var hitHalf = hit * 0.5f;
            const float slack = 0.05f;
            var topCenter = axisY - length;
            var bottomCenter = axisY + length;
            var coversTop = topCenter - hitHalf <= nodeTop + slack && topCenter + hitHalf >= nodeTop + soulHalf * 2f - slack;
            var coversBottom = bottomCenter + hitHalf >= nodeBottom + soulHalf * 2f - slack
                && bottomCenter - hitHalf <= nodeBottom + slack;
            return new ClockHand
            {
                Length = length,
                Spacing = spacing,
                AxisY = axisY,
                CoversHugs = coversTop && coversBottom,
                Gapless = spacing - hit <= ClockMaxHitGapPx + slack,
            };
        }

        /// <summary>
        /// Same margins as the orange soul's private Y clamp: 5 DR from the top, 23 DR from the bottom,
        /// times the pixel scale, then shifted by the drawn-heart offset. Returns the legal node Y.
        /// The hitbox is <see cref="DanmakuSoul.HitboxSize"/> tall with its top on that node.
        /// </summary>
        private static void ClampedSoulNodeY(Rect2 bounds, out float nodeTop, out float nodeBottom)
        {
            var scale = DanmakuOrangeSoulAssets.PixelScale;
            var heartTop = DanmakuSoul.HitboxSize.Y * 0.5f
                - DanmakuOrangeSoulAssets.HeartSourceSize * scale * 0.5f;
            nodeTop = bounds.Position.Y + 5f * scale - heartTop;
            nodeBottom = bounds.End.Y - 23f * scale - heartTop;
            if (nodeBottom < nodeTop)
            {
                var mid = (nodeTop + nodeBottom) * 0.5f;
                nodeTop = mid;
                nodeBottom = mid;
            }
        }

        /// <summary>
        /// 一根时针，枢轴钉在 <paramref name="x"/> 的中轴上。顺时针存负角速度。
        /// 共用的起始相位让针在空闲滚屏下枢轴过魂时正好竖直朝上：那一刻贴顶的魂躲不过，下半边是路。
        /// 冲刺改了滚屏速度，过魂时的角度就不再是这一下。
        /// </summary>
        private void SpawnClockHand(DanmakuCeremonialBeastCryStarKind kind, float x, ClockHand clock)
        {
            var clockwise = kind == DanmakuCeremonialBeastCryStarKind.ClockwiseLine;
            var omega = (clockwise ? -1f : 1f) * LineOmega;
            var speed = PathScale(kind);
            var phase = PhaseForVerticalCrossing(x, clockwise);
            for (var i = 0; i < ClockStarCount; i++)
            {
                SpawnMid(
                    kind,
                    x,
                    clock.AxisY,
                    0f,
                    (i & 1) == 0 ? LineSpin : -LineSpin,
                    orbitRadius: clock.Spacing * i,
                    orbitOmega: omega,
                    orbitPhase: phase,
                    pathSpeedScale: speed);
            }
        }

        /// <summary>
        /// Idle scroll is |paced camera| × 30 logic frames × pixel scale.
        /// At pace 0.88 that is 844.8 px/s (camera −14.08 DR/frame), not the unpaced 960.
        /// Star angle uses the same world-time scale and the same pace factor, so the travel
        /// angle is unchanged from the 0.85-only pose: both the scroll and ω are ×0.88.
        /// The drawn pose trails that integral by ω / <see cref="DanmakuCeremonialBeastCryStarBullet.PoseEaseRate"/>.
        /// The spawn phase leads by that lag, so the picture is vertical at the crossing.
        /// Clockwise integrates the negated rate and therefore leads π/2 instead of lagging it.
        /// </summary>
        private float PhaseForVerticalCrossing(float stationX, bool clockwise)
        {
            var soulX = _soul.GetHitbox().GetCenter().X;
            var pixels = stationX - soulX;
            var scroll = Mathf.Abs(PacedCameraBaseDr)
                * DanmakuOrangeSoulGameplay.LogicFps
                * PixelScale;
            if (scroll < 1f)
                return LinePhase;

            var omega = LineOmega
                * DanmakuCeremonialBeastCryStarBullet.MidBandYSpeedScale
                * DanmakuCeremonialBeastCryStarBullet.NonConveyorMotionScale
                * DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale;
            var advance = omega * (pixels / scroll);
            var ease = DanmakuCeremonialBeastCryStarBullet.PoseEaseRate;
            var lag = ease > 1f ? omega / ease : 0f;
            // CCW: phase + ωt, so start behind π/2 and add the chase lag.
            // CW: phase − ωt, so start ahead of π/2 and subtract the chase lag.
            return clockwise ? LinePhase + advance - lag : LinePhase - advance + lag;
        }

        /// <summary>
        /// Template 2 (orbit), three groups of equal radius. Top-left spins clockwise
        /// (<see cref="OrbitTopLeftOmegaSign"/>). Top-right and bottom-center spin counter-clockwise
        /// (<see cref="OrbitTopRightOmegaSign"/>, <see cref="OrbitBottomOmegaSign"/>). Radius stays the clear-band radius times
        /// <see cref="DanmakuCeremonialBeastCryStarBullet.OrbitRadiusScale"/> (1.3 × 1.2).
        /// <see cref="PathScale"/> divides the angular rate by that growth and stays positive,
        /// so it does not flip a group's sign.
        /// Centers form a large tip-down triangle: top-left, top-right, bottom-center.
        /// Screen Y grows downward, so the two top groups share the smaller Y.
        /// The centroid X is the station. The centroid Y sits above <paramref name="axisY"/>
        /// by one third of the depth, because both edge hugs use that full depth.
        /// </summary>
        private void SpawnOrbitGroups(float x, Rect2 bounds, float axisY, OrbitTrioLayout layout)
        {
            if (!layout.Ok)
                return;

            var topLeft = new Vector2(x - layout.HalfBase, axisY - layout.Depth);
            var topRight = new Vector2(x + layout.HalfBase, axisY - layout.Depth);
            var bottom = new Vector2(x, axisY + layout.Depth);
            var centroid = (topLeft + topRight + bottom) / 3f;
            var expectedCentroidY = axisY - layout.Depth / 3f;
            if (Mathf.Abs(centroid.X - x) > 0.05f || Mathf.Abs(centroid.Y - expectedCentroidY) > 0.05f)
            {
                GD.PushWarning(
                    "BBT cry 62 orbit centroid missed the tip-down seat "
                    + $"(centroid {centroid.X:0.###},{centroid.Y:0.###}, "
                    + $"expected {x:0.###},{expectedCentroidY:0.###}).");
            }

            var tipDown = Mathf.Abs(topLeft.Y - topRight.Y) <= 0.05f
                && bottom.Y > topLeft.Y + 0.05f
                && Mathf.Abs(bottom.X - x) <= 0.05f
                && Mathf.Abs((topLeft.X + topRight.X) * 0.5f - x) <= 0.05f;
            if (!tipDown)
            {
                GD.PushWarning(
                    "BBT cry 62 orbit centers are not a tip-down triangle "
                    + $"(top-left {topLeft.X:0.###},{topLeft.Y:0.###}, "
                    + $"top-right {topRight.X:0.###},{topRight.Y:0.###}, "
                    + $"bottom {bottom.X:0.###},{bottom.Y:0.###}).");
            }

            var verticalSpan = bottom.Y - topLeft.Y;
            // Flat when the altitude is a small fraction of the base. The retired
            // upper-left / upper-right rise was about 25 px on a 347 px step.
            if (layout.Side > 1f && verticalSpan < layout.Side * OrbitColinearSpanFraction)
            {
                GD.PushWarning(
                    "BBT cry 62 orbit centers are still nearly colinear "
                    + $"(vertical span {verticalSpan:0.###}, base {layout.Side:0.###}, "
                    + $"depth {layout.Depth:0.###}, radius {layout.Radius:0.###}).");
            }

            var highest = topLeft.Y - layout.Radius;
            var lowest = bottom.Y + layout.Radius;
            if (highest < bounds.Position.Y - 0.05f || lowest > bounds.End.Y + 0.05f)
            {
                GD.PushWarning(
                    "BBT cry 62 orbit star centers left the interior "
                    + $"(highest {highest:0.###}, lowest {lowest:0.###}, "
                    + $"interior {bounds.Position.Y:0.###}..{bounds.End.Y:0.###}).");
            }

            if (!layout.CoversTopHug || !layout.CoversBottomHug)
            {
                GD.PushWarning(
                    "BBT cry 62 orbit triangle misses an edge hug "
                    + $"(top {layout.CoversTopHug}, bottom {layout.CoversBottomHug}, "
                    + $"vertical span {verticalSpan:0.###}, depth {layout.Depth:0.###}, "
                    + $"radius {layout.Radius:0.###}).");
            }

            var speed = PathScale(DanmakuCeremonialBeastCryStarKind.Orbit, layout.BaseRadius, layout.Radius);
            SpawnOrbitGroup(topLeft, layout.Radius, speed, OrbitTopLeftOmegaSign);
            SpawnOrbitGroup(topRight, layout.Radius, speed, OrbitTopRightOmegaSign);
            SpawnOrbitGroup(bottom, layout.Radius, speed, OrbitBottomOmegaSign);
        }

        private readonly struct OrbitTrioLayout
        {
            internal bool Ok { get; init; }

            internal float Radius { get; init; }

            internal float BaseRadius { get; init; }

            /// <summary>Distance between the top-left and top-right centers. The near-colinear bar reads this.</summary>
            internal float Side { get; init; }

            /// <summary>
            /// How far the top centers sit above the mid-axis, and how far the bottom center sits below it.
            /// Vertical span is twice this. The centroid is one third of this above the axis.
            /// </summary>
            internal float Depth { get; init; }

            /// <summary>Half the base. Top-left is minus this, top-right is plus this, bottom X is the station.</summary>
            internal float HalfBase { get; init; }

            /// <summary>How far left of the centroid a swept circle extends.</summary>
            internal float LeftReach { get; init; }

            /// <summary>How far right of the centroid a swept circle extends.</summary>
            internal float RightReach { get; init; }

            internal bool CoversTopHug { get; init; }

            internal bool CoversBottomHug { get; init; }
        }

        /// <summary>
        /// One circle's radius matches the old station: clear-band radius × 1.3 × 1.2, clamped only
        /// so that one circle's star centers would stay inside the band. The orange frame does not
        /// hit that clamp. The base between the two top centers is 6.5 radii.
        /// Depth uses the interior room beyond that circle, inset by one hitbox half-extent, so a
        /// top group's upper star and the bottom group's lower star each contain the clamped soul.
        /// Widening the base does not reduce that depth. Putting the centroid back on the axis would
        /// drop one of those hugs: the bottom vertex would need twice the offset of the top edge.
        /// The retired right-pointing layout (high and low sharing an X, side group on the axis)
        /// is not this triangle.
        /// Nominal float32 (interior 478.8, axis 239.4): radius 115.665, depth 94.485, vertical span
        /// 188.971, base 751.820. Offsets from the station on the axis:
        /// top-left (−375.910, 144.915), top-right (375.910, 144.915), bottom (0, 333.885).
        /// Centroid (0, 207.905), depth/3 above the axis. Top apex star center Y 29.25, bottom apex
        /// star center Y 449.55. Those centers sit inside the top soul [22, 38] and the bottom soul
        /// [444.8, 460.8], and the apex hitboxes contain those souls. Vertical span / base is 0.251,
        /// above the near-colinear bar of 0.25 by 1.016 px. Closest top-to-bottom centers are 420.736
        /// apart, which is 111.406 px of sprite daylight. The chord inside one group is unchanged.
        /// </summary>
        private static OrbitTrioLayout ComputeOrbitTrio(Rect2 bounds, ClearBand band, float axisY)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var baseRadius = Mathf.Min(band.Span * 0.28f, band.Span * 0.5f - half - 8f);
            if (baseRadius < 16f)
                return default;

            var radius = baseRadius * DanmakuCeremonialBeastCryStarBullet.OrbitRadiusScale;
            var fit = Mathf.Max(baseRadius, band.Span * 0.5f - 4f);
            if (radius > fit)
                radius = fit;

            var hitHalf = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx
                * DanmakuCeremonialBeastCryStarBullet.HitboxScale
                * 0.5f;
            // Star-center inset so the apex hitbox reaches the interior edge.
            var room = Mathf.Min(axisY - bounds.Position.Y, bounds.End.Y - axisY) - radius - hitHalf;
            var depth = Mathf.Max(0f, room);
            var side = radius * OrbitGroupSideRadii;
            var halfBase = side * 0.5f;

            ClampedSoulNodeY(bounds, out var nodeTop, out var nodeBottom);
            var soulH = DanmakuSoul.HitboxSize.Y;
            var walkTop = nodeTop;
            var walkBottom = nodeBottom + soulH;
            const float slack = 0.05f;
            // At the apex the star center is one radius beyond the group center.
            // Its hitbox has to contain the soul that is clamped against that edge.
            // Both top groups share the high apex. The bottom group owns the low apex.
            var highApex = axisY - depth - radius;
            var lowApex = axisY + depth + radius;
            var coversTop = highApex - hitHalf <= walkTop + slack
                && highApex + hitHalf >= walkTop + soulH - slack;
            var coversBottom = lowApex + hitHalf >= walkBottom - slack
                && lowApex - hitHalf <= walkBottom - soulH + slack;

            return new OrbitTrioLayout
            {
                Ok = true,
                Radius = radius,
                BaseRadius = baseRadius,
                Side = side,
                Depth = depth,
                HalfBase = halfBase,
                LeftReach = halfBase + radius,
                RightReach = halfBase + radius,
                CoversTopHug = coversTop,
                CoversBottomHug = coversBottom,
            };
        }

        private void SpawnOrbitGroup(Vector2 center, float radius, float pathSpeedScale, float omegaSign)
        {
            // Path scale is positive. This sign is the only direction bit for the group.
            var omega = omegaSign * OrbitOmega;
            for (var i = 0; i < 3; i++)
            {
                var spin = i == 1 ? -1.8f : 1.8f;
                SpawnMid(
                    DanmakuCeremonialBeastCryStarKind.Orbit,
                    center.X,
                    center.Y,
                    0f,
                    spin,
                    orbitRadius: radius,
                    orbitOmega: omega,
                    // Shared phase, not a per-star offset. π/2 puts one star straight up; +120° and
                    // +240° are lower-left and lower-right, so the group starts as a tip-up triangle.
                    // The layout sketch draws that upper star larger. The three centers sit on this
                    // one circle, so the bullet size stays the shared mid-band extent.
                    // +angle with y = center − sin(angle) * r is counter-clockwise on screen.
                    // A negative omega decreases that angle, which is clockwise. The top groups store
                    // the negative sign. The bottom group stores the positive sign.
                    orbitPhase: Mathf.Pi / 2f + i * Mathf.Tau / 3f,
                    pathSpeedScale: pathSpeedScale);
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
            float pathSpeedScale = 0f,
            float bobPhase = 0f)
        {
            if (pathSpeedScale <= 0f)
                pathSpeedScale = PathScale(kind);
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
                pathSpeedScale,
                bobPhase,
                grazePoints: StarGrazePoints), _enemy, "beast.cry.path-star");
        }

        /// <summary>
        /// Along-track rate. The clock hands use 0.85 × pace on the shared angle and are not divided by hand length.
        /// The orbit uses that product times <paramref name="baseRadius"/> / <paramref name="radius"/>,
        /// so a larger circle keeps the same along-track speed. Conveyors use 1.25 and do not take the 0.85 or the pace.
        /// Self-spin is outside this number. Horizontal scroll is the paced camera, not a second factor here.
        /// </summary>
        private static float PathScale(
            DanmakuCeremonialBeastCryStarKind kind,
            float baseRadius = 1f,
            float radius = 1f)
        {
            if (kind == DanmakuCeremonialBeastCryStarKind.Conveyor)
                return DanmakuCeremonialBeastCryStarBullet.ConveyorSpeedScale;

            var scale = DanmakuCeremonialBeastCryStarBullet.NonConveyorMotionScale
                * DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale;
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
                // 框排除掉，魂还在框里时不会被骨骼放慢。鹿也排除：Cast 必须和尖啸同一速度。
                Node? beastNode = NCombatRoom.Instance?.GetCreatureNode(_enemy.Creature);
                _slow = DanmakuWorldSlowMotion.Capture(room, _arena.Node, _dim.Node, beastNode);
                // 魂挂到框外，不另造包住魂的宽框。长条滚屏框留着，内底纯黑保持不透明。不走 LiftArena 那条还包着魂的旧路。
                HideWideArena();
            }

            ApplyWorldScale(1f);
            _prompt = DanmakuZHoldPrompt.Create(_arena.GetSoulTransitionParent(), PromptZ);
            PlacePrompt();
        }

        private void TickSpotlight(float dt)
        {
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var intro = Mathf.Max(1f, CloseupFrames(SpotlightInLogicFrames));
            var u = EaseOut(Mathf.Clamp(_phaseFrames / intro, 0f, 1f));
            _spotWeight = u;
            ApplyWorldScale(Mathf.Lerp(1f, SpotlightWorldScale, u));
            if (_phaseFrames < CloseupFrames(SpotlightInLogicFrames + SpotlightHoldLogicFrames))
                return;

            BeginRoar();
        }

        private void TickPresentation(float dt)
        {
            if (_closeupActive)
            {
                AlignCloseupHost();
                HoldCloseupStrip();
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

            TickWaveNudges(dt);

            // 慢动作若在这一拍之后又写了骨骼倍率，咆哮嘴型仍拉回 1，跟尖啸同一速度。
            if (_phase == Phase.Decel || _phase == Phase.Turn)
                HoldRoarClock();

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
            _roarTime = 0f;
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, 0f);
            PlayRoar();
        }

        private void TickDecel(float dt)
        {
            HoldRoarClock();
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var decel = Mathf.Max(1f, CloseupFrames(DecelLogicFrames));
            var u = EaseOutCubic(Mathf.Clamp(_phaseFrames / decel, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(_speedAtRoar, 0f, u);
            // 尖头先不动。转 180° 是下一拍，不和减速叠在同一段缓动里。
            Face(0f);
            if (_phaseFrames < decel)
                return;

            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            Face(0f);
            _phase = Phase.Turn;
            _phaseFrames = 0f;
        }

        private void TickTurn(float dt)
        {
            HoldRoarClock();
            _phaseFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
            var turn = Mathf.Max(1f, CloseupFrames(TurnLogicFrames));
            var u = EaseInOut(Mathf.Clamp(_phaseFrames / turn, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            // 同一帧把尖头写进擦弹环。0 朝右，π 朝左，判定轴在这两个角度不交换。
            Face(Mathf.Lerp(0f, Mathf.Pi, u));
            if (_phaseFrames < turn)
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
            ClearWaveNudges();
            DanmakuOrangeSoulGameplay.SetForwardSign(1f);
            Face(Mathf.Pi);
            // Flip the paced base. Negating the unpaced −16 would rewind faster than the approach.
            _rewindBase = -PacedCameraBaseDr;
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(_rewindBase);
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.Node.Rotation = 0f;

            // 特写到这里结束。魂尽量回内底；长条层级放回，内底仍是不透明黑。慢动作和暗幕从这一拍收回。
            RestoreWideArena();
            // Reparent can run between the sign flip and the next orange-soul tick. Put the
            // graze orientation and mask back on the soul in the same frame, still facing π.
            SyncGrazeOrientation();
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
            // 和分身开场一样直接触发 Cast，和尖啸同一帧。走 CreatureCmd 会晚一拍，慢动作再把嘴型拉长。
            HoldRoarClock();
            if (_rig != null && _rig.IsValid)
                _rig.PlayCry();
            else
                _ = CreatureCmd.TriggerAnim(beast.Creature, "Cast", 0f);

            HoldRoarClock();
            SfxCmd.Play(RoarSfx);
            PlayRoarWave(beast);
        }

        /// <summary>
        /// <c>VfxCmd.PlayOnCreatureCenter</c> parents <c>vfx/vfx_scream</c> into CombatVfxContainer
        /// at CenterPos. That marker does not follow <c>Place</c>, and the container sits under the dim,
        /// so the rings leave the body and read as another layer. Mount on the lifted sprite instead.
        /// The container spawn remains only when that mount fails.
        /// </summary>
        private void PlayRoarWave(CeremonialBeast beast)
        {
            var wave = NScreamVfx.Create(Vector2.Zero);
            if (wave != null && _rig != null && _rig.TryMountCryWave(wave))
                return;

            if (wave != null && GodotObject.IsInstanceValid(wave) && wave.GetParent() == null)
                wave.QueueFree();

            VfxCmd.PlayOnCreatureCenter(beast.Creature, "vfx/vfx_scream");
        }

        /// <summary>
        /// Three stacked leftward steps, one per roar-wave layer. Each beat eases on its own.
        /// They run only through the close-up. Rewind and cleanup clear the shift so dodging
        /// uses the locked X again.
        /// </summary>
        private void TickWaveNudges(float dt)
        {
            if (_roarTime < 0f)
                return;

            if (_phase != Phase.Decel && _phase != Phase.Turn)
                return;

            _roarTime += dt;
            var shift = WaveStep(_roarTime, WaveNudgeInnerSec)
                + WaveStep(_roarTime, WaveNudgeMiddleSec)
                + WaveStep(_roarTime, WaveNudgeOuterSec);
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, shift);
        }

        private static float WaveStep(float time, float beat)
        {
            var t = time - beat;
            if (t <= 0f || WaveNudgeEaseSec <= 0f)
                return 0f;

            var u = Mathf.Clamp(t / WaveNudgeEaseSec, 0f, 1f);
            return WaveNudgePx * EaseOutCubic(u);
        }

        private void ClearWaveNudges()
        {
            _roarTime = -1f;
            DanmakuOrangeSoulGameplay.SetHitShiftX(_soul, 0f);
        }

        /// <summary>咆哮骨骼保持 1 倍速，跟尖啸对齐。世界滚屏仍走 <see cref="SpotlightWorldScale"/>。</summary>
        private void HoldRoarClock()
        {
            _rig?.SetSpineTimeScale(1f);
        }

        private static float CloseupFrames(int logicFrames) => logicFrames * CloseupDurationScale;

        /// <summary>
        /// 尖头朝右时「前」是屏幕 +X。掉头之后尖头朝左，「前」改成屏幕 −X。
        /// 锚是第一块的左缘，加上镜头位移。其余块都在它右边，回卷朝左时先过它们，越过这里时开场已经过完。
        /// 星星被清掉也算，不读场上的子弹。回卷加速还没完成时不结束。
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

        /// <summary>Rods glide between logic steps. The deer uses that same X so it does not hitch against the strip.</summary>
        private float DeerVisualContactX() =>
            _deerAnchorX + (DanmakuOrangeSoulGameplay.VisualFakeCamXDr - _entryCam) * PixelScale;

        private void SyncDeer()
        {
            if (_rig == null || !_rig.IsValid || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return;

            _rig.SustainAboveBox();
            _rig.UpdateShape();
            var desiredLeft = (interior.GetGlobalTransform() * new Vector2(DeerVisualContactX(), 0f)).X;
            if (!_deerXSeated)
            {
                if (TryDeerRect(out var rect))
                {
                    // One alignment to the contact edge, then the offset is frozen.
                    // Chasing the idle silhouette every frame shakes the whole body sideways.
                    _deerPlaceX += desiredLeft - rect.Position.X;
                    _rig.Place(_deerPlaceX, 0f);
                    _deerLeftBias = _rig.BodyGlobal.X - desiredLeft;
                    _deerXSeated = true;
                }
            }
            else
            {
                // X follows the scroll. Y stays 0 so the deer keeps its combat stance (id=61 d=1/2/3).
                var error = desiredLeft - (_rig.BodyGlobal.X - _deerLeftBias);
                _deerPlaceX += error;
                _rig.Place(_deerPlaceX, 0f);
            }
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
            SyncGrazeOrientation();
        }

        /// <summary>
        /// 同步擦弹判定与朝向；可见反馈由真实擦弹触发，不为整场强制点亮。
        /// </summary>
        private void SyncGrazeOrientation()
        {
            var radians = DanmakuOrangeSoulGameplay.FacingRadians;
            DanmakuGraze.SetLyingFlat(true);
            DanmakuGraze.SetTipRadians(radians);
            if (!GodotObject.IsInstanceValid(_soul.Node))
                return;

            _soul.Node.ClipContents = false;
            _soul.GrazeAppear.SetLyingFlat(true);
            _soul.GrazeAppear.SetTipRadians(radians);
            _soul.GrazeAppear.SetHoldFrame(false);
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
            // 不画特写框。高度锚是开场小框外沿的一半，只认 Plow 的 OpeningOuterSize。
            var y = center.Y - DanmakuCeremonialBeastPlowPattern.OpeningFrameHalf - PromptGapPx - DanmakuZHoldPrompt.KeyHalfHeight;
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
        /// 假拼刀把魂挂出宽框，不另造一块包住魂的宽橙框。长条滚屏框留着：上下绿边、灰杆、边框星、中带星，内底纯黑保持不透明。
        /// 魂挂到房间上的空宿主，原点对齐内底，逻辑坐标不变，所以仍是正常大小，也不再是内底的子节点。
        /// 灰杆钉在内底上，避免跟着魂重建成第二块宽盒子。整棵框保持可见，并抬到暗幕上面。
        /// 实心黑在这条长条上，魂在更高的宿主上，所以这不是「内底仍包着魂时 LiftArena」，也不是把填色调透明。
        /// </summary>
        private void HideWideArena()
        {
            if (_closeupActive || !GodotObject.IsInstanceValid(_arena.Node) || !GodotObject.IsInstanceValid(_soul.Node))
                return;

            var interior = _arena.Interior;
            var room = _arena.Node.GetParent();
            if (!GodotObject.IsInstanceValid(interior) || room == null || !GodotObject.IsInstanceValid(room))
                return;

            // Pin before the reparent so a Present in this frame cannot rebuild the rods on the host.
            DanmakuOrangeSoulScroll.SetPinnedHost(interior);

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
                DanmakuOrangeSoulScroll.SetPinnedHost(null);
                host.QueueFree();
                _closeupHost = null;
                _soulHome = null;
                return;
            }

            _arenaWasVisible = _arena.Node.Visible;
            _closeupActive = true;
            HoldCloseupStrip();
        }

        /// <summary>
        /// 长条框可见、画在暗幕上，灰杆不压制。内底保持特写前的不透明黑。
        /// 魂在更高的空宿主上，实心填色不会重新把魂包进这个节点。
        /// </summary>
        private void HoldCloseupStrip()
        {
            var interior = _arena.Interior;
            if (GodotObject.IsInstanceValid(interior))
                DanmakuOrangeSoulScroll.SetPinnedHost(interior);

            DanmakuOrangeSoulScroll.SetGrayRodSuppressed(false);

            if (GodotObject.IsInstanceValid(_arena.Node))
            {
                if (!_arena.Node.Visible)
                    _arena.Node.Visible = true;

                if (!_stripLifted)
                {
                    _savedArenaZ = _arena.Node.ZIndex;
                    _savedArenaZRelative = _arena.Node.ZAsRelative;
                    _stripLifted = true;
                }

                _arena.Node.ZAsRelative = false;
                if (_arena.Node.ZIndex != StripAboveDimZ)
                    _arena.Node.ZIndex = StripAboveDimZ;
            }

            if (interior is ColorRect fill)
                PinOpaqueInterior(fill);
        }

        /// <summary>
        /// Close-up used to write fill alpha 0. The box then showed the dim through it and read as
        /// semi-transparent black. The interior stays the opaque black from before the close-up.
        /// A fill that is already faded is replaced with <see cref="DanmakuArena.FrameInteriorFill"/>.
        /// </summary>
        private void PinOpaqueInterior(ColorRect fill)
        {
            if (!_fillPinned)
            {
                _savedFill = fill.Color.A >= 0.999f ? fill.Color : DanmakuArena.FrameInteriorFill;
                _fillPinned = true;
            }

            var opaque = _savedFill.A >= 0.999f ? _savedFill : DanmakuArena.FrameInteriorFill;
            if (opaque.A < 0.999f)
                opaque = new Color(opaque.R, opaque.G, opaque.B, 1f);

            if (!fill.Color.IsEqualApprox(opaque))
                _arena.SetInteriorFill(opaque);
        }

        private void ReleaseCloseupStrip()
        {
            if (_fillPinned && GodotObject.IsInstanceValid(_arena.Node))
            {
                var restore = _savedFill.A >= 0.999f ? _savedFill : DanmakuArena.FrameInteriorFill;
                _arena.SetInteriorFill(restore);
                _fillPinned = false;
            }
            else
            {
                _fillPinned = false;
            }

            if (_stripLifted && GodotObject.IsInstanceValid(_arena.Node))
            {
                _arena.Node.ZIndex = _savedArenaZ;
                _arena.Node.ZAsRelative = _savedArenaZRelative;
                _stripLifted = false;
            }

            DanmakuPhase.TryUpdateArenaState(() =>
            {
                if (!SoulStillOnCloseupHost())
                    DanmakuOrangeSoulScroll.SetPinnedHost(null);
                DanmakuOrangeSoulScroll.SetGrayRodSuppressed(false);
            });
        }

        /// <summary>
        /// 宿主和战斗框同一个父节点。用框和内底的本地变换对齐，不读 GlobalPosition。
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
        /// 特写结束。先尽量把魂送回内底。送不回去也要恢复内底填色和长条层级，并放开灰杆压制。
        /// 魂还挂在宿主上时不释放宿主，避免把魂一起清掉；灰杆继续钉在内底上，免得包住魂。
        /// <see cref="Cleanup"/> 和回头开始会再试一次。
        /// </summary>
        private void RestoreWideArena()
        {
            if (!_closeupActive && _closeupHost == null)
            {
                ReleaseCloseupStrip();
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
                _closeupActive = false;
                ReleaseCloseupStrip();
                if (GodotObject.IsInstanceValid(_arena.Node))
                    _arena.Node.Visible = _arenaWasVisible;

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
