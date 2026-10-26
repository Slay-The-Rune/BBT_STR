using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽 id=62 难度 0：橙魂宽框里的野兽咆哮。
/// 魂的 X 锁住（<c>chargetype = 1</c>），世界向左滚。鹿的 Spine 一直在框上方，X 跟着世界。
/// 三层分开，不要混：
/// <list type="bullet">
/// <item>边框星：上下边各一排，是框的子节点池，不跟镜头、不追魂。</item>
/// <item>中带 A/B：出生点尖头前方、同一 X 的上/下一对。各自旋转，并反向上下移动。</item>
/// <item>单边传送带：中带靠下边的一列星，跟着世界走，再沿边平移。上边只有挂着的边框星。</item>
/// </list>
/// C–F 这一档不生成。咆哮和聚光都不扣血。接触伤害是星星的 8，结算只上耳鸣。
/// 水平距离第一次落到 180 DR 时强制打断（正在冲刺也打断），减速、掉头、镜头反向。
/// 回卷后再越过原来那对 A/B（最后一对星星）就结束。
/// </summary>
internal static class DanmakuCeremonialBeastCryPattern
{
    internal const int PatternId = 62;

    /// <summary>星星接触伤害，和 <c>SingleAttackIntent(8)</c> 同一个字面量。咆哮本身不打这一下。</summary>
    internal const int StarContactDamage = 8;

    private const float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>1.8×100 DR。不是冲刺多推的那约 76 DR。</summary>
    private const float RoarDistanceDr = 180f;

    private const float RoarDistancePx = RoarDistanceDr * PixelScale;

    /// <summary>一轮的水平间距 = 1.3 × <see cref="DanmakuArena.ComputeOrangeSoulOuterSize"/> 的宽。不用 336。</summary>
    private const float RoundSpacingScale = 1.3f;

    /// <summary>
    /// 开场 A/B 在尖头前方多远，按外宽的比例。
    /// 文档没写这对离出生点的距离。0.45 让它们落在框内偏右，是先遇到的同一 X 上下星。
    /// </summary>
    private const float PairLeadFrac = 0.45f;

    /// <summary>咆哮时传送带已经从心左边擦过去多少。A/B 还在再往左一轮的地方，回卷时它是最后一对。</summary>
    private const float DeerPastConveyorPx = 80f;

    /// <summary>
    /// 聚光期间的世界倍率。文档没写。0.45 能看出来在放慢，一轮间距仍是数秒。
    /// 只乘橙魂的 <see cref="DanmakuOrangeSoulGameplay.WorldTimeScale"/> 和场景慢动作，不碰 Engine.TimeScale。
    /// </summary>
    private const float SpotlightWorldScale = 0.45f;

    /// <summary>清掉冲刺惯性之后，把剩下的镜头速度收到 0 的时间。</summary>
    private const float DecelSec = 0.22f;

    /// <summary>掉头之后，新方向的基础滚屏拉起来的时间。拉完才允许新的 Z 冲刺。</summary>
    private const float RewindAccelSec = 0.14f;

    private const float BobAmpPx = 32f;

    private const float BobOmega = 2.6f;

    /// <summary>传送带沿边的额外速度（屏幕 px/秒，朝世界 X 减小的方向）。文档没写。</summary>
    private const float ConveyorBeltPxPerSec = 48f;

    private const int ConveyorCount = 3;

    private const float ConveyorSpacingPx = 50f;

    private const float BorderStepPx = 88f;

    /// <summary>回卷时，星星中心要比尖头前方再过去这么多，才算越过。</summary>
    private const float PassSlackPx = 36f;

    private const float DeerAboveGapPx = 18f;

    private const float MaxRunSec = 42f;

    private const float EndHoldSec = 0.2f;

    private const float DimAlpha = 0.62f;

    private const float DimInSec = 0.18f;

    private const float DimOutSec = 0.35f;

    private const int DimZ = 3000;

    private const int ArenaOverDimZ = DimZ + 1;

    private const int BeastZ = DimZ + 10;

    private const int PromptZ = DimZ + 20;

    private const float PromptGapPx = 30f;

    private const string RoarSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";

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
        Decel,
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

        private float _phaseT;

        private float _runTime;

        private float _entryCam;

        private float _pairAnchorX;

        private float _deerAnchorX;

        private float _deerPlaceX;

        private float _deerPlaceY;

        private float _speedAtRoar;

        private bool _pairAhead;

        private DanmakuScreenDim? _dim;

        private float _dimWeight;

        private bool _dimFading;

        private bool _arenaLifted;

        private int _arenaZ;

        private bool _arenaZRelative;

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
            // chargetype 默认就是 1，X 锁在框的固定比例上。基础速度为负：世界向左。
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);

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
            var conveyorX = _pairAnchorX + round;
            _deerAnchorX = conveyorX + RoarDistancePx + DeerPastConveyorPx;
            if (_deerAnchorX - soulX <= RoarDistancePx + 120f)
                _deerAnchorX = soulX + round + RoarDistancePx + DeerPastConveyorPx;

            SpawnBorder(bounds);
            SpawnPair(bounds);
            SpawnConveyor(bounds, conveyorX);
            BeginSpotlight();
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
                TickSpotlight(dt);
                SyncDeer();

                if (_phase == Phase.Approach)
                {
                    var dist = DeerLeft() - _soul.GetHitbox().GetCenter().X;
                    if (dist <= RoarDistancePx)
                        BeginRoar();
                }
                else if (_phase == Phase.Decel)
                {
                    TickDecel(dt);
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

            FreeDim();
            _rig?.Restore();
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
                    // 边框星只钉在框上：朝向散列一次，不再转、不跟镜头。
                    _field.Spawn(DanmakuCeremonialBeastCryStarBullet.Create(
                        DanmakuCeremonialBeastCryStarKind.Border,
                        new Vector2(x, y),
                        extent,
                        _entryCam,
                        salt * 0.73f,
                        0f,
                        0f,
                        0f,
                        0f,
                        _damage,
                        _enemy));
                }
            }
        }

        private void SpawnPair(Rect2 bounds)
        {
            var height = Mathf.Max(1f, bounds.Size.Y);
            var fringe = DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx;
            var midTop = fringe;
            var midH = Mathf.Max(80f, height - fringe * 2f);
            var upperY = midTop + midH * 0.32f;
            var lowerY = midTop + midH * 0.68f;
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, upperY, BobAmpPx, 2.4f, 0f);
            SpawnMid(DanmakuCeremonialBeastCryStarKind.Pair, _pairAnchorX, lowerY, -BobAmpPx, -2.4f, 0f);
        }

        private void SpawnConveyor(Rect2 bounds, float anchorX)
        {
            var height = Mathf.Max(1f, bounds.Size.Y);
            var fringe = DanmakuCeremonialBeastCryStarBullet.MaxDisplayHeightPx;
            var half = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx * 0.5f;
            // 整颗星留在中带，不压进上下边那 120px 的挂星区。
            var lowest = height - fringe - half;
            for (var i = 0; i < ConveyorCount; i++)
            {
                var spin = (i & 1) == 0 ? 1.5f : -1.5f;
                SpawnMid(
                    DanmakuCeremonialBeastCryStarKind.Conveyor,
                    anchorX,
                    lowest - i * ConveyorSpacingPx,
                    0f,
                    spin,
                    ConveyorBeltPxPerSec);
            }
        }

        private void SpawnMid(
            DanmakuCeremonialBeastCryStarKind kind,
            float x,
            float y,
            float bobAmp,
            float spinRate,
            float belt)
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
                _enemy));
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
            DanmakuOrangeSoulGameplay.WorldTimeScale = SpotlightWorldScale;
            var room = NCombatRoom.Instance;
            if (room == null || !GodotObject.IsInstanceValid(room))
                return;

            _dim = DanmakuScreenDim.Create(room, DimZ);
            _dimWeight = 0f;
            LiftArena();
            _slow = DanmakuWorldSlowMotion.Capture(room, _arena.Node, _dim.Node);
            _slow.Apply(SpotlightWorldScale);
            // 提示只读真实蓄力环。Z 就是橙魂蓄力，不是确认键。
            _prompt = DanmakuZHoldPrompt.Create(_arena.GetSoulTransitionParent(), PromptZ);
            PlacePrompt();
        }

        private void TickSpotlight(float dt)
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

            _dim.Tick(DimAlpha * Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_dimWeight, 0f, 1f)));
        }

        private void BeginRoar()
        {
            _phase = Phase.Decel;
            _phaseT = 0f;
            // 先记下含冲刺的速度，再清 chargecon / timer / dashing / additional / dashtimer。
            // 覆盖速度把这股惯性快速收到 0，而不是让 additional 继续推。
            var speed = DanmakuOrangeSoulGameplay.CameraSpeedDr;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = true;
            DanmakuOrangeSoulGameplay.InterruptCharge();
            _speedAtRoar = speed;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = speed;
            _prompt?.Retire();
            _dimFading = true;
            PlayRoar();
        }

        private void TickDecel(float dt)
        {
            _phaseT += dt;
            var u = EaseOut(Mathf.Clamp(_phaseT / DecelSec, 0f, 1f));
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(_speedAtRoar, 0f, u);
            DanmakuOrangeSoulGameplay.SetFacingRadians(Mathf.Lerp(0f, Mathf.Pi, u));
            if (u < 1f)
                return;

            DanmakuOrangeSoulGameplay.SetForwardSign(1f);
            DanmakuOrangeSoulGameplay.SetFacingRadians(Mathf.Pi);
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(-DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            _slow?.Restore();
            _slow = null;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = 0f;
            _phase = Phase.RewindAccel;
            _phaseT = 0f;
        }

        private void TickRewindAccel(float dt)
        {
            _phaseT += dt;
            var u = EaseOut(Mathf.Clamp(_phaseT / RewindAccelSec, 0f, 1f));
            var target = -DanmakuOrangeSoulGameplay.CameraBaseDr;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = Mathf.Lerp(0f, target, u);
            if (u < 1f)
                return;

            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            _phase = Phase.Rewind;
            _pairAhead = false;
        }

        private void PlayRoar()
        {
            if (_enemy is not CeremonialBeast beast || beast.Creature.IsDead)
                return;

            // 不 await。这一下不是命中，不扣血，也不算撞上鹿。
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
            if (!GodotObject.IsInstanceValid(_soul.Node))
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

        private static float EaseOut(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return 1f - (1f - t) * (1f - t);
        }
    }
}
