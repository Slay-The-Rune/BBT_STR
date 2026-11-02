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
/// 仪式兽 id=62 难度 0：橙魂宽框里的野兽咆哮。
/// <c>d=1</c> 不走下面的中带滚屏。它走 id=61 的分身 runner，多放五只假身，见 <c>DanmakuCeremonialBeastPlowPattern.RunCryCloneFieldAsync</c>。
/// <c>d≥2</c> 没有单独的 runner。
/// 魂的 X 锁住（<c>chargetype = 1</c>），世界向左滚。鹿只抬绘制层，和 id=61 d=1/2/3 一样，世界 Y 留在原位，X 跟着世界。
/// 边框只有静止的四芒星，相对框不动，没有蓝锯齿。
/// 中带沿滚屏五段，整组右移半个外宽。①② 是两条三星直线，③ 是三组公转，④ 向上传送，⑤ 向下传送。鹿在最右。
/// ① 三颗中带星排成直线，正中那颗在战斗框水平中轴上，整条线绕它顺时针转。
/// 相邻间距是最短贴边臂的 1.245 倍，仍是三颗，不回到五颗密墙。竖直过魂时外端判定仍盖住贴顶贴底。
/// ② 同一条直线，绕中轴那颗逆时针转。两枢轴相距三条臂长：两条扫过半径，再加一条臂长的空隙。相邻星距仍是一条臂长。
/// ③ 左上、右上两组顺时针公转，正下那组逆时针。三组不共用一个角速度符号。每组半径仍是 1.3×1.2，角速度按这个放大补偿，圆变大并不转得更快。
/// 三个圆心是尖朝下的大三角：左上、右上、正下。左右两组的间距是六点五倍半径，下组在它们的水平中点。
/// 上两组同高，下组在中轴下方同样的深度。几何中心的 X 在站位上；Y 比中轴高三分之一深度，因为贴顶贴底都要用满这段深度，圆心不能再压回中轴。
/// 竖直跨度仍用尽圆外的内高，拉宽不压扁。贴顶贴底都会被扫到。
/// 每组起势是尖朝上的小三角（正上、左下、右下）。那是三颗星共用公转相位 π/2 的同一快照，不是另写的出生偏移，顶星也不另放大。
/// ④⑤ 接在公转后面。直线和最近的公转组之间再留一条臂长的空隙。公转比 0.4 外宽更宽时，站距再让开，避免和直线、传送带叠上。
/// ① 的 X 仍是回卷结束锚。②③④⑤ 都在 ① 右边，回卷先过它们，越过 ① 时开场已经过完。
/// 直线的扫过范围要盖住贴顶贴底还能走到的 Y。边框星不造成伤害，那一条不算已经挡住。
/// 中带星 FIRST=8，不可擦、不可消。边框星伤害 0，不是子弹。
/// 尖头离鹿的接触点大约 180 DR（1.8 × 100 DR 满蓄冲刺，不是镜头多推的那一截）：开场尺寸的特写（不套战斗框、不放大魂）、世界慢动作、魂上的长按 Z。
/// 特写把魂挂到框外，不另造一块包住魂的宽橙框。长条滚屏框（上下绿边、灰杆、边框星、中带星）留在暗幕上面。
/// 内底纯黑在特写期间保持不透明，和特写前同一块实心黑。魂在更高的空宿主上，填色在魂后面，不会把魂重新包进填色节点。
/// 不把整棵框 <c>Visible = false</c>，也不只摘绿边，也不在内底仍包着魂时把框抬到暗幕上，也不把填色调成半透明。回头开始时层级放回。
/// 特写时长是原来的 1.2 倍（淡入、停、减速、转身）。180 DR 仍只是开始距离。
/// 鹿的身体和框内底相交时叠和 id=61 d=0 相同的蓝雾，离开就卸。钉在框上也不摘。
/// Z 仍是橙魂蓄力，用来诱你冲，不是确认回头的键。咆哮按时间到，清掉这一下蓄力。
/// 然后很快减速、至少 10 个逻辑帧把尖头转 180°，再翻转假镜头，让中带和鹿倒卷。
/// 中带水平滚屏和直线、公转的角速度再乘 <see cref="DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale"/>（0.88）。传送带只慢水平，纵向仍是 1.25。
/// 尖啸挂在被抬起的身体上，和鹿同一层一起走，不留在 CombatVfxContainer 的旧中心点。
/// 特写里三层声波各把魂往左轻推一下，回头时清掉。
/// 战斗框保持平放。擦弹环跟着尖头，0 和 π 不交换判定轴。
/// 回卷后越过开场 ① 的 X 结束。结算只上耳鸣，不再打第二下 8。
/// </summary>
internal static partial class DanmakuCeremonialBeastCryPattern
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

    /// <summary>开场 ① 的 X，按内宽的比例。② 在它右侧三条臂长处。回卷结束仍用 ①，不读已经被清掉的子弹。</summary>
    private const float PairAnchorFrac = 0.78f;

    /// <summary>
    /// Extra lead-in for stations ①–⑤ and the deer, in outer-widths, added to every anchor including the deer contact.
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
    /// Angular rate of a three-star line, before the mid-band speed scales.
    /// Positive is counter-clockwise. Station ① negates it. The three stars share it, so the line stays straight.
    /// Was 1.55. Stays 1.40 with <see cref="OrbitOmega"/>. <see cref="DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale"/> multiplies on top and does not replace this.
    /// The idle-crossing phase lead reads this same value, times that pace scale.
    /// <see cref="LineNeighborSpacingScale"/> lengthens the arm, so the outer tip's linear speed rises;
    /// this rate is not reduced to cancel that.
    /// </summary>
    private const float LineOmega = 1.40f;

    /// <summary>
    /// Self-spin of a line star. The ticker multiplies bullet motion scale on top. Sign alternates along the line.
    /// </summary>
    private const float LineSpin = 1.8f;

    /// <summary>
    /// Angle at which the line stands vertical (positive slot straight up).
    /// Spawn offsets this by the idle-scroll travel, so the line is vertical when its pivot crosses the soul.
    /// </summary>
    private const float LinePhase = Mathf.Pi / 2f;

    /// <summary>Odd. The middle star is the pivot on the box mid-axis. Three, not five.</summary>
    private const int LineStarCount = 3;

    /// <summary>
    /// Neighbor gap on a three-star line, as a multiple of the shortest arm that still sweeps the hug.
    /// Slots are −1, 0, and +1, so this multiple is the distance from the pivot to each outer star.
    /// 1 leaves the stars on that shortest arm (they read as tight). 1.15 and 1.24 were still tight in play.
    /// 1.24 was the last hundredth whose upright 78 px sprite fully contained a soul clamped to the top.
    /// The hug gate is <see cref="LineHugOverlapPx"/> of hitbox overlap, not that full sprite containment.
    /// An X-locked soul meets the three stars together only while the line is vertical, so the arm stops
    /// at that overlap. Nominal float32: hug-limited arm 240.650 / sweep 193.150 = 1.24592.
    /// 1.245 is the last thousandth under that cap (arm 240.472, top overlap 6.178). The sprite's inner
    /// edge is then 37.928, 0.072 short of the top soul's inner edge at 38, so the sprite no longer
    /// contains that soul. The hitbox still does. 1.246 asks for 240.665 and the helper clamps it to
    /// the 6 px floor. The pivot stays on the mid-axis. This scale is only the neighbor gap.
    /// The pivot pitch is <see cref="LineStationPitchArms"/> and does not move when this stops at the hug floor.
    /// </summary>
    private const float LineNeighborSpacingScale = 1.245f;

    /// <summary>
    /// Upright hitbox overlap with a soul clamped to the top or bottom, in pixels.
    /// Full containment ends at the pose window. This is the overlap that still kills that hug
    /// after the arm grows past the window. The 1.245 arm clears it. The sprite no longer contains
    /// the top soul; the hitbox still overlaps it.
    /// </summary>
    private const float LineHugOverlapPx = 6f;

    /// <summary>Extra arm so the swept hitbox clears the soul edge instead of only touching it.</summary>
    private const float LineCoveragePadPx = 1f;

    /// <summary>
    /// Open rim between two different portions, in line-arm lengths.
    /// Measured between swept circles, not between neighbors on one line.
    /// 0 would set those circles tangent, so a star of each portion can sit on the same point.
    /// 1 leaves one arm of air. On the nominal interior that arm is 240.472, so the sprite
    /// daylight at closest approach is 240.472 − 78 = 162.472, just over two 78 px sprites.
    /// Stations ① and ② spend it as <see cref="LineStationPitchArms"/>. The line pair and the
    /// nearest orbit group spend the same rim; the orbit depth is folded into the scroll step.
    /// The three orbit groups cannot spend a full arm without crossing
    /// <see cref="OrbitColinearSpanFraction"/>. Their base is <see cref="OrbitGroupSideRadii"/>.
    /// The arm and <see cref="LineOmega"/> stay put, so the outer tip's linear speed does not change.
    /// </summary>
    private const float PortionRimGapArms = 1f;

    /// <summary>
    /// Pivot pitch of stations ① and ②, in outer-radius units.
    /// Two units are the two swept radii. The rest is <see cref="PortionRimGapArms"/> of open rim.
    /// 1, the previous pitch, parks each outer star on the other pivot (sprite daylight −78).
    /// 2 makes the outer circles tangent (sprite daylight −78, the sprites can occupy one point).
    /// 3 leaves the open rim above. Nominal float32 pitch is 721.415. Neighbor spacing is not this number.
    /// </summary>
    private const float LineStationPitchArms = 2f + PortionRimGapArms;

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

    /// <summary>Sign stored on the top-right group. Negative is clockwise, same as the top-left group.</summary>
    private const float OrbitTopRightOmegaSign = -1f;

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
    /// 6.54 crosses the bar. A full line-arm of rim does not fit on this base.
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
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(PacedCameraBaseDr);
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

            var interior = _arena.Interior;
            if (GodotObject.IsInstanceValid(interior))
                _border = DanmakuCryBorderStars.Create(interior, bounds.Size);

            var band = ComputeClearBand(bounds.Size.Y);
            var line = ComputeSpinLine(bounds, band);
            // ①② pivots are LineStationPitchArms apart: two swept radii plus one arm of open rim.
            var secondX = _pairAnchorX + line.StationSeparation;
            if (!line.CoversClearBand || !line.CoversWalkable || !line.UprightHugOverlaps)
            {
                GD.PushWarning(
                    "BBT cry 62 spin line missed Y coverage "
                    + $"(clear {line.CoversClearBand}, walk {line.CoversWalkable}, "
                    + $"vertical {line.VerticalPoseContainsExtremes}, "
                    + $"hug {line.UprightHugOverlaps}, radius {line.OuterRadius:0.###}, "
                    + $"pivot gap {line.StationSeparation:0.###}).");
            }

            SpawnSpinLine(DanmakuCeremonialBeastCryStarKind.ClockwiseLine, _pairAnchorX, line);
            SpawnSpinLine(DanmakuCeremonialBeastCryStarKind.CounterClockwiseLine, secondX, line);

            // ③ then ④⑤. The orbit cluster is wider than one round on a narrow frame, so the
            // step grows until the swept circles clear the line and the up conveyor.
            var orbit = ComputeOrbitTrio(bounds, band, line.AxisY);
            float upX;
            if (orbit.Ok)
            {
                var pad = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx
                    + DanmakuCeremonialBeastCryStarBullet.DrawnSoulHeightPx;
                var afterLine = LineOrbitStationStep(round, pad, line, orbit);
                var orbitX = secondX + afterLine;
                SpawnOrbitGroups(orbitX, bounds, line.AxisY, orbit);
                var beforeBelt = Mathf.Max(round, orbit.RightReach + pad);
                upX = orbitX + beforeBelt;
            }
            else
            {
                GD.PushWarning("BBT cry 62 orbit trio skipped (clear band too short for one circle).");
                upX = secondX + round;
            }

            var downX = upX + round;
            _deerAnchorX = downX + DeerPastFrac * outerW;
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
            ClearWaveNudges();
            if (GodotObject.IsInstanceValid(_soul.Node))
                _soul.GrazeAppear.SetHoldFrame(false);
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.InterruptCharge();

            // 魂送不回去也要放回长条层级和灰杆。内底若被改过，这里恢复特写前的不透明黑。保证在 RestoreWideArena 里。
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

        /// <summary>
        /// Interior Y a mid-band center would use to stay clear of the border sprites
        /// (border reach 60, plus half a mid-band star, plus 8). The spinning line does not clamp to this.
        /// It is the band the center paths have to cover. The clamped soul sits further out, inside the
        /// border reach, and those stars deal no damage, so that margin is not already safe.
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
        /// One three-star line. The middle star is the pivot. Over a full turn the segment of
        /// half-length <see cref="SpinLineCoverage.OuterRadius"/> sweeps center Y
        /// [<see cref="SpinLineCoverage.CenterTop"/>, <see cref="SpinLineCoverage.CenterBottom"/>],
        /// and the hitboxes thicken that to the hit sweep. Both lines use the same arm.
        /// ② sits <see cref="LineStationPitchArms"/> arms to the right of ①. The neighbor gap stays one arm.
        /// </summary>
        private readonly struct SpinLineCoverage
        {
            internal float OuterRadius { get; init; }

            internal float Spacing { get; init; }

            /// <summary>
            /// Distance between the two pivots. <see cref="LineStationPitchArms"/> times
            /// <see cref="OuterRadius"/>. The neighbor gap stays one arm.
            /// </summary>
            internal float StationSeparation { get; init; }

            internal float AxisY { get; init; }

            internal float CenterTop { get; init; }

            internal float CenterBottom { get; init; }

            internal float HitTop { get; init; }

            internal float HitBottom { get; init; }

            internal float ClearTop { get; init; }

            internal float ClearBottom { get; init; }

            internal float WalkTop { get; init; }

            internal float WalkBottom { get; init; }

            internal bool CoversClearBand { get; init; }

            internal bool CoversWalkable { get; init; }

            /// <summary>
            /// Straight up and down, the outer star's hitbox fully contains the clamped soul at that end.
            /// False once the arm passes the upright window. <see cref="UprightHugOverlaps"/> is the
            /// weaker check that the same pose still hits that soul.
            /// </summary>
            internal bool VerticalPoseContainsExtremes { get; init; }

            /// <summary>
            /// Straight up and down, the outer hitbox overlaps a soul clamped to that edge by at least
            /// <see cref="LineHugOverlapPx"/>.
            /// </summary>
            internal bool UprightHugOverlaps { get; init; }
        }

        /// <summary>
        /// Arm length for the nominal unclamped interior (180×1.33×2 = 478.8) starts from the walkable
        /// hit sweep, which is longer than the clear band, plus one pixel, then
        /// <see cref="LineNeighborSpacingScale"/>. Evaluated in float32:
        /// clear band [107, 371.8], soul hitbox union [22, 460.8], shortest sweep 193.150,
        /// widened arm 240.472, spacing 240.472 (one step each side, three stars),
        /// pivot gap 721.415 (three arms: two swept radii plus one arm of open rim).
        /// Center sweep [−1.072, 479.872] covers the clear band.
        /// Hit sweep [−30.322, 509.122] covers the clamped soul.
        /// The upright window ends at 230.650. This arm is 9.822 past it, so the outer hitbox no longer
        /// fully contains the soul. It still overlaps the top soul [22, 38] by 6.178 px and the bottom
        /// soul [444.8, 460.8] by 10.178 px, both above <see cref="LineHugOverlapPx"/>. The 78 px sprite's
        /// inner edge is at 37.928, 0.072 short of the top soul, so the sprite no longer contains it.
        /// The next thousandth clamps to the 6 px floor. The pivot gap is not this arm. Still three stars.
        /// A shorter live box runs the same helper and stops at the overlap limit instead of opening a hole.
        /// </summary>
        private static SpinLineCoverage ComputeSpinLine(Rect2 bounds, ClearBand band)
        {
            var axisY = bounds.GetCenter().Y;
            var clearTop = bounds.Position.Y + band.Top;
            var clearBottom = bounds.Position.Y + band.Bottom;
            ClampedSoulNodeY(bounds, out var nodeTop, out var nodeBottom);
            var soulH = DanmakuSoul.HitboxSize.Y;
            var walkTop = nodeTop;
            var walkBottom = nodeBottom + soulH;
            var hitHalf = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx
                * DanmakuCeremonialBeastCryStarBullet.HitboxScale
                * 0.5f;

            // Center paths must reach both edges of the clear band.
            var radiusForClear = Mathf.Max(axisY - clearTop, clearBottom - axisY);
            // Swept hitbox must reach both edges of the clamped soul. The extremes of that sweep
            // are the outer star at the top and bottom of the circle, so this is also the shortest
            // arm whose vertical pose still touches those edges.
            var radiusForWalk = Mathf.Max(axisY - walkTop - hitHalf, walkBottom - axisY - hitHalf);
            var sweep = Mathf.Max(0f, Mathf.Max(radiusForClear, radiusForWalk)) + LineCoveragePadPx;

            // Three slots: the neighbor gap is this radius. The scale opens it past the shortest sweep.
            // Full containment ends at poseMax. Stop instead at the overlap that still hits a hugged soul,
            // which is as far as the upright sprite can go and still cover that soul.
            var radius = sweep * LineNeighborSpacingScale;
            var poseMax = Mathf.Min(
                axisY - walkTop - soulH + hitHalf,
                walkBottom - soulH - axisY + hitHalf);
            var hugLimit = Mathf.Min(
                axisY - walkTop + hitHalf - LineHugOverlapPx,
                walkBottom - LineHugOverlapPx - axisY + hitHalf);
            if (hugLimit >= sweep - LineCoveragePadPx && radius > hugLimit)
                radius = hugLimit;

            var steps = (LineStarCount - 1) / 2;
            if (steps < 1)
                steps = 1;

            var centerTop = axisY - radius;
            var centerBottom = axisY + radius;
            var hitTop = centerTop - hitHalf;
            var hitBottom = centerBottom + hitHalf;
            const float slack = 0.05f;
            var coversClear = centerTop <= clearTop + slack && centerBottom >= clearBottom - slack;
            var coversWalk = hitTop <= walkTop + slack && hitBottom >= walkBottom - slack;
            var poseContains = radius <= poseMax + slack
                && centerTop + hitHalf >= walkTop + soulH - slack
                && centerBottom - hitHalf <= walkBottom - soulH + slack;
            // Overlap of the upright outer hitbox with the soul clamped to that edge.
            var topOverlap = Mathf.Min(centerTop + hitHalf, walkTop + soulH) - Mathf.Max(centerTop - hitHalf, walkTop);
            var bottomOverlap = Mathf.Min(centerBottom + hitHalf, walkBottom)
                - Mathf.Max(centerBottom - hitHalf, walkBottom - soulH);
            var hugOverlaps = topOverlap >= LineHugOverlapPx - slack
                && bottomOverlap >= LineHugOverlapPx - slack;
            return new SpinLineCoverage
            {
                OuterRadius = radius,
                Spacing = radius / steps,
                StationSeparation = radius * LineStationPitchArms,
                AxisY = axisY,
                CenterTop = centerTop,
                CenterBottom = centerBottom,
                HitTop = hitTop,
                HitBottom = hitBottom,
                ClearTop = clearTop,
                ClearBottom = clearBottom,
                WalkTop = walkTop,
                WalkBottom = walkBottom,
                CoversClearBand = coversClear,
                CoversWalkable = coversWalk,
                VerticalPoseContainsExtremes = poseContains && coversWalk,
                UprightHugOverlaps = hugOverlaps && coversWalk,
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
        /// Three stars on one straight line through <see cref="SpinLineCoverage.AxisY"/>.
        /// Slots −1, 0, +1. Slot 0 is the pivot. The negative slot takes phase +π so it stays opposite
        /// the positive slot. Clockwise stores a negative angular rate. The pivot has radius 0 and does
        /// not leave the axis. The shared phase is chosen so the line is vertical when the pivot reaches
        /// the soul at idle scroll. That is the moment a top or bottom hug meets the outer stars.
        /// A dash changes the scroll and can walk the crossing off that pose.
        /// </summary>
        private void SpawnSpinLine(DanmakuCeremonialBeastCryStarKind kind, float x, SpinLineCoverage line)
        {
            var clockwise = kind == DanmakuCeremonialBeastCryStarKind.ClockwiseLine;
            var omega = (clockwise ? -1f : 1f) * LineOmega;
            var speed = PathScale(kind);
            var steps = (LineStarCount - 1) / 2;
            if (steps < 1)
                steps = 1;

            var phase0 = PhaseForVerticalCrossing(x, clockwise);
            for (var slot = -steps; slot <= steps; slot++)
            {
                var radius = Mathf.Abs(slot) == steps
                    ? line.OuterRadius
                    : line.Spacing * Mathf.Abs(slot);
                var phase = phase0 + (slot < 0 ? Mathf.Pi : 0f);
                var spin = (slot & 1) == 0 ? LineSpin : -LineSpin;
                SpawnMid(
                    kind,
                    x,
                    line.AxisY,
                    0f,
                    spin,
                    orbitRadius: radius,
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
        /// ③ Three orbits of equal radius. Top-left and top-right spin clockwise
        /// (<see cref="OrbitTopLeftOmegaSign"/>, <see cref="OrbitTopRightOmegaSign"/>).
        /// Bottom-center spins counter-clockwise (<see cref="OrbitBottomOmegaSign"/>).
        /// They do not share one sign. Radius stays the clear-band radius times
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

        /// <summary>
        /// Along-scroll distance from station ②'s pivot to station ③'s centroid.
        /// The nearest orbit center is the top-left group, one <see cref="OrbitTrioLayout.Depth"/>
        /// above the pivot. Center distance to that group is the line arm, plus the orbit radius,
        /// plus <see cref="PortionRimGapArms"/> of line arm. Nominal float32: depth 94.485,
        /// center distance 596.608, along-scroll dx 589.079. The tight clearance before this rim
        /// was line arm + orbit radius + pad = 474.136, so the extra is 114.942. Sprite daylight
        /// at closest approach is 162.472 (was 49.323). The extra sits outside the 0.4-outer-width
        /// floor. A wide frame keeps that extra, then gives back the half-base growth from 6.2 to 6.5
        /// (17.350). The nearest-center dx is still wider by 97.593. Conveyor ④ still uses the
        /// swept reach plus the same pad, with no extra rim.
        /// </summary>
        private static float LineOrbitStationStep(float round, float pad, SpinLineCoverage line, OrbitTrioLayout orbit)
        {
            var rim = line.OuterRadius * PortionRimGapArms;
            var minDist = line.OuterRadius + orbit.Radius + rim;
            var under = minDist * minDist - orbit.Depth * orbit.Depth;
            var dx = under > 0f ? Mathf.Sqrt(under) : 0f;
            var tightNearest = line.OuterRadius + orbit.Radius + pad;
            var extra = Mathf.Max(0f, dx - tightNearest);
            return Mathf.Max(round, line.OuterRadius + orbit.LeftReach + pad) + extra;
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
                bobPhase));
        }

        /// <summary>
        /// Along-track rate. The spinning lines use 0.85 × pace on the shared angle and are not divided by arm length.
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
            if (_closeup != null && GodotObject.IsInstanceValid(_soul.Node))
            {
                var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
                _closeup.Tick(center, _spotWeight);
            }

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
        /// 锚是开场 ① 的 X，加上镜头位移。②③④⑤ 都在 ① 右边，回卷朝左时先过它们，越过 ① 时开场已经过完。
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
            {
                _rig.SetBoxFog(false);
                return;
            }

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

            DanmakuOrangeSoulScroll.SetCloseupSuppressed(false);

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

            if (!SoulStillOnCloseupHost())
                DanmakuOrangeSoulScroll.SetPinnedHost(null);

            DanmakuOrangeSoulScroll.SetCloseupSuppressed(false);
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
