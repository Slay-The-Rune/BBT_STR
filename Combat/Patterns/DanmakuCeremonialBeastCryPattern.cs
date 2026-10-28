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
/// 中带沿滚屏六段，间距是 0.4 × <see cref="DanmakuArena.ComputeOrangeSoulOuterSize"/> 的外宽，再整体右移半个外宽：
/// ① 整组在魂右上方，两星和摆动都留在战斗框水平中轴之上，挡住右上的路。上星先向上，下星先向下，互不穿过。
/// ② 再往右，整组在水平中轴之下，更紧的一竖对，挡住右下的路。没有一上一下跨轴的对。
/// ③ 三组相同的逆时针公转（每组起势为上、左下、右下）。保留原来那一组，在它中心的左上和右上各放一组，
/// 再把三组一起下移，使三个圆心的重心落在橙魂战斗框的水平中轴上。然后向上传送、向下传送。鹿在最右。
/// ① 的 X 仍是回卷结束锚。草图把六段画在一屏里；间距沿滚屏展开，不会同时挤在框里。
/// 中带星 FIRST=8，不可擦、不可消。边框星伤害 0，不是子弹。
/// 尖头离鹿的接触点大约 180 DR（1.8 × 100 DR 满蓄冲刺，不是镜头多推的那一截）：开场尺寸的特写（不套战斗框、不放大魂）、世界慢动作、魂上的长按 Z。
/// 特写只关掉包住魂的宽内底填色，并把魂挂到框外。长条滚屏框（上下绿边、灰杆、边框星、中带星）留在暗幕上面。
/// 不把整棵框 <c>Visible = false</c>，也不只摘绿边，也不在内底仍包着魂时把框抬到暗幕上。回头开始时填色和层级放回。
/// 特写时长是原来的 1.2 倍（淡入、停、减速、转身）。180 DR 仍只是开始距离。
/// 鹿的身体和框内底相交时叠和 id=61 d=0 相同的蓝雾，离开就卸。钉在框上也不摘。
/// Z 仍是橙魂蓄力，用来诱你冲，不是确认回头的键。咆哮按时间到，清掉这一下蓄力。
/// 然后很快减速、至少 10 个逻辑帧把尖头转 180°，再翻转假镜头，让中带和鹿倒卷。
/// 战斗框保持平放。擦弹环跟着尖头，0 和 π 不交换判定轴。
/// 回卷后越过开场 ① 的 X 结束。结算只上耳鸣，不再打第二下 8。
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
    /// 特写期间魂的空宿主。高于暗幕和长条框，低于鹿（3012）和 Z 提示（3024）。
    /// 魂自己的 Z 是相对 +2，残影再往上几级，整叠仍停在鹿下面。
    /// </summary>
    private const int CloseupSoulHostZ = DimZ + 4;

    /// <summary>
    /// 长条滚屏框画在暗幕上，魂仍在它上面。内底填色是关掉的，所以这不是包着魂的宽盒子。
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

        private bool _pairAhead;

        private DanmakuScreenDim? _dim;

        private float _spotWeight;

        private bool _dimFading;

        private bool _closeupActive;

        private bool _arenaWasVisible = true;

        private bool _stripLifted;

        private int _savedArenaZ;

        private bool _savedArenaZRelative = true;

        private bool _fillCleared;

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
            var axisY = bounds.GetCenter().Y;
            SpawnUpperRightStation(band, axisY);
            SpawnLowerRightStation(opposingX, band, axisY);
            SpawnOrbitGroups(orbitX, band, axisY);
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

            // 魂送不回去也要恢复内底填色、长条层级和灰杆。保证在 RestoreWideArena 里。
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

        /// <summary>
        /// ① Upper-right half of the box. Both stars and their bob stay above the horizontal mid-axis,
        /// so the pair blocks the up-right lane instead of straddling it.
        /// </summary>
        private void SpawnUpperRightStation(ClearBand band, float axisY)
        {
            var lane = LaneOnSide(band, axisY, upper: true);
            // Wide: centers sit near the two ends of the upper lane. The outer star moves up first.
            SpawnConfinedPair(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, lane.Min, lane.Max, 0.72f, 1f);
        }

        /// <summary>
        /// ② Lower-right half. A tighter pair, both stars below the mid-axis, blocking the down-right lane.
        /// </summary>
        private void SpawnLowerRightStation(float x, ClearBand band, float axisY)
        {
            var lane = LaneOnSide(band, axisY, upper: false);
            SpawnConfinedPair(DanmakuCeremonialBeastCryStarKind.Opposing, x, lane.Min, lane.Max, 0.42f, 0.35f);
        }

        /// <summary>Y range whose centers stay on one side of <paramref name="axisY"/>. Min is the smaller Y.</summary>
        private readonly struct SideLane
        {
            internal SideLane(float min, float max)
            {
                Min = min;
                Max = max;
            }

            internal float Min { get; }

            internal float Max { get; }
        }

        /// <summary>
        /// Prefer a lane inset by half a mid-band sprite so the drawn star does not cross the axis.
        /// On a short box that inset collapses; the centers still stay strictly on this side.
        /// </summary>
        private static SideLane LaneOnSide(ClearBand band, float axisY, bool upper)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            const float gap = 4f;
            if (upper)
            {
                var inner = axisY - half - gap;
                if (inner - band.Top >= 24f)
                    return new SideLane(band.Top, inner);

                var fallback = Mathf.Max(band.Top, axisY - gap);
                return new SideLane(Mathf.Min(band.Top, fallback - 8f), fallback);
            }

            var outerInner = axisY + half + gap;
            if (band.Bottom - outerInner >= 24f)
                return new SideLane(outerInner, band.Bottom);

            var floor = Mathf.Min(band.Bottom, axisY + gap);
            return new SideLane(floor, Mathf.Max(band.Bottom, floor + 8f));
        }

        /// <summary>
        /// Two stars on one X. <paramref name="spread"/> is the fraction of [yMin, yMax] between the centers.
        /// Bob is the leftover room at each end, capped by <paramref name="ampRoomFrac"/> of that room.
        /// Travel stays inside the lane: the upper star moves up first, the lower star moves down first.
        /// </summary>
        private void SpawnConfinedPair(
            DanmakuCeremonialBeastCryStarKind kind,
            float x,
            float yMin,
            float yMax,
            float spread,
            float ampRoomFrac)
        {
            if (yMax < yMin)
                (yMin, yMax) = (yMax, yMin);

            var span = yMax - yMin;
            if (span < 8f)
            {
                var y = (yMin + yMax) * 0.5f;
                SpawnMid(kind, x, y - span * 0.25f, 0f, PairSpin);
                SpawnMid(kind, x, y + span * 0.25f, 0f, -PairSpin);
                return;
            }

            spread = Mathf.Clamp(spread, 0.2f, 0.92f);
            var mid = (yMin + yMax) * 0.5f;
            var gap = span * spread;
            var top = mid - gap * 0.5f;
            var bottom = mid + gap * 0.5f;
            var room = Mathf.Min(top - yMin, yMax - bottom);
            var amp = room * Mathf.Clamp(ampRoomFrac, 0f, 1f);
            if (amp < 0f)
                amp = 0f;

            SpawnMid(kind, x, top, -amp, PairSpin);
            SpawnMid(kind, x, bottom, amp, -PairSpin);
        }

        /// <summary>
        /// ③ Three identical orbits. The original group is the one this station used to spawn
        /// (same radius, same counter-clockwise pose). Copies sit upper-left and upper-right of that
        /// center, one radius to the side. The rise is 1.5× the clear-band slack left after
        /// <see cref="DanmakuCeremonialBeastCryStarBullet.OrbitRadiusScale"/>, so the shifted trio
        /// still keeps every star center inside the band. A full radius upward would bury the
        /// lower group in the border stars. All three then move down together
        /// until the centroid of the three centers is on the battle-box horizontal mid-axis.
        /// <see cref="PathScale"/> divides angular rate by the radius growth, so the larger circle is not faster.
        /// </summary>
        private void SpawnOrbitGroups(float x, ClearBand band, float axisY)
        {
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            var baseRadius = Mathf.Min(band.Span * 0.28f, band.Span * 0.5f - half - 8f);
            if (baseRadius < 16f)
                return;

            // Clamp only so one circle's star centers would stay inside the clear band.
            // The orange frame does not hit this clamp at 1.3 × 1.2. Do not replace 1.3 with 1.2.
            var radius = baseRadius * DanmakuCeremonialBeastCryStarBullet.OrbitRadiusScale;
            var fit = Mathf.Max(baseRadius, band.Span * 0.5f - 4f);
            if (radius > fit)
                radius = fit;

            var low = band.Top + radius;
            var high = band.Bottom - radius;
            var originalY = high >= low ? Mathf.Clamp(axisY, low, high) : band.Mid;
            var original = new Vector2(x, originalY);
            // Screen Y grows downward. Side step is one radius so the rings stay separate groups.
            // Rise is 1.5× the clear-band slack. After the downward centroid shift, the lowest star
            // center sits on the bottom of the band and the highest stays inside the top.
            var slack = Mathf.Max(0f, band.Span * 0.5f - radius);
            var rise = slack * 1.5f;
            var upLeft = original + new Vector2(-radius, -rise);
            var upRight = original + new Vector2(radius, -rise);
            var centroid = (original + upLeft + upRight) / 3f;
            var shift = new Vector2(0f, axisY - centroid.Y);
            var speed = PathScale(DanmakuCeremonialBeastCryStarKind.Orbit, baseRadius, radius);
            SpawnOrbitGroup(original + shift, radius, speed);
            SpawnOrbitGroup(upLeft + shift, radius, speed);
            SpawnOrbitGroup(upRight + shift, radius, speed);
        }

        private void SpawnOrbitGroup(Vector2 center, float radius, float pathSpeedScale)
        {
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
                    orbitOmega: OrbitOmega,
                    // π/2 puts one star straight up; the other two are lower-left and lower-right.
                    // +angle with y = center - sin(angle) * r is counter-clockwise on screen.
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
                pathSpeedScale,
                bobPhase));
        }

        /// <summary>
        /// Evening motion rates, by kind. ①② are the vertical pairs, ③ is the orbit, then the two conveyors.
        /// Vertical pairs and the orbit along-track: 0.85 on top of the 0.7 baseline.
        /// The orbit also divides by the radius growth so along-track speed stays at that 0.85 and does not rise with the circle.
        /// Conveyors: 1.25, not 0.85. Spin is not in either number.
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
                // 框排除掉，魂还在框里时不会被骨骼放慢。鹿也排除：Cast 必须和尖啸同一速度。
                Node? beastNode = NCombatRoom.Instance?.GetCreatureNode(_enemy.Creature);
                _slow = DanmakuWorldSlowMotion.Capture(room, _arena.Node, _dim.Node, beastNode);
                // 只拿掉包住魂的宽内底。长条滚屏框留着，不走 LiftArena 那条还包着魂的旧路。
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
            DanmakuOrangeSoulGameplay.SetForwardSign(1f);
            Face(Mathf.Pi);
            _rewindBase = -DanmakuOrangeSoulGameplay.CameraBaseDr;
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(_rewindBase);
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.Node.Rotation = 0f;

            // 特写到这里结束。魂尽量回内底；内底填色和长条层级放回。慢动作和暗幕从这一拍收回。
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
            VfxCmd.PlayOnCreatureCenter(beast.Creature, "vfx/vfx_scream");
        }

        /// <summary>咆哮骨骼保持 1 倍速，跟尖啸对齐。世界滚屏仍走 <see cref="SpotlightWorldScale"/>。</summary>
        private void HoldRoarClock()
        {
            _rig?.SetSpineTimeScale(1f);
        }

        private static float CloseupFrames(int logicFrames) => logicFrames * CloseupDurationScale;

        /// <summary>
        /// 尖头朝右时「前」是屏幕 +X。掉头之后尖头朝左，「前」改成屏幕 −X。
        /// 锚是开场 ① 的 X，加上镜头位移。星星被清掉也算，不读场上的子弹。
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
        /// 假拼刀只拿掉包住魂的宽内底（实心黑矩形）。长条滚屏框留着：上下绿边、灰杆、边框星、中带星。
        /// 魂挂到房间上的空宿主，原点对齐内底，逻辑坐标不变，所以仍是正常大小，也不再是内底的子节点。
        /// 灰杆钉在内底上，避免跟着魂重建成第二块宽盒子。整棵框保持可见，并抬到暗幕上面；
        /// 填色是透明的，所以这不是「内底仍包着魂时 LiftArena」。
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
        /// 长条框可见、画在暗幕上，灰杆不压制。宽内底填色保持透明，避免实心矩形重新包住魂。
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
            {
                if (!_fillCleared)
                {
                    _savedFill = fill.Color;
                    _fillCleared = true;
                }

                if (fill.Color.A > 0.001f)
                    _arena.SetInteriorFill(new Color(fill.Color.R, fill.Color.G, fill.Color.B, 0f));
            }
        }

        private void ReleaseCloseupStrip()
        {
            if (_fillCleared && GodotObject.IsInstanceValid(_arena.Node))
            {
                _arena.SetInteriorFill(_savedFill);
                _fillCleared = false;
            }
            else
            {
                _fillCleared = false;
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
