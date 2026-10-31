using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

// id=62 难度 1。难度 0 的中带滚屏在另一半类里，这里不碰。难度 2 及以上没有 runner。
internal static partial class DanmakuCeremonialBeastCryPattern
{
    internal static async Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet)
    {
        CloneChargeRun.CheckLockedShape();
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null || !soul.ParticipatesInDanmaku)
            return;

        var player = FindPlayer(soul);
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        if (player == null || rig == null || !rig.IsValid)
        {
            rig?.Restore();
            CloneChargeRun.Log("跳过：没有玩家或没有鹿骨架");
            await DanmakuFrameWait.WaitSecondsAsync(0.5f);
            return;
        }

        var run = new CloneChargeRun(arena, soul, enemy, player, rig, damagePerBullet);
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            await run.ExecuteAsync();
            if (run.HitTask != null)
                await run.HitTask;
        }
        finally
        {
            run.Cleanup();
        }
    }

    private static Creature? FindPlayer(DanmakuSoul soul)
    {
        if (soul.BoundPlayerNetId is not ulong netId)
            return null;

        var state = CombatManager.Instance?.DebugOnlyGetState();
        return state?.Players.FirstOrDefault(p => p.NetId == netId)?.Creature;
    }

    /// <summary>
    /// 六只假身用 id=61 d≥3 的 <see cref="DanmakuCeremonialBeastRig.SpawnPhantom"/>。
    /// 开场是同一套咆哮变白、缩到一半、从叠位滑出。滑完真身回到原大，不留常驻白雾，也不参加冲撞。
    /// 假身休息态跟现仓 d≥3 一样：0.5 倍、雾着色器关掉、半透明 alpha，判定走骨骼网格。
    /// 整回合从六只里随机抽，正好冲 6 次，可以重复抽到同一只。短闪结束的那一帧就开冲，没有预告串，也不响铃。
    /// 假身右缘离开框左缘的那一帧，真身从头后掷出两颗 id=61 d≥4 的即时追踪四角星。
    /// 上一只回到自己站位之前，不开始下一次短闪。
    /// </summary>
    private sealed class CloneChargeRun
    {
        internal const int CloneCount = 6;

        private const int ChargeCount = 6;

        private const int StarsPerCharge = 2;

        /// <summary>
        /// 和 <c>DanmakuCeremonialBeastPlowPattern</c> 的 <c>PhantomRestAlpha</c> 相同。
        /// d≥3 假身休息时靠这个半透明，不再叠雾着色器。
        /// </summary>
        private const float CloneRestAlpha = 0.48f;

        private const float CloneScale = 0.5f;

        /// <summary>开场变白帧数，与 id=61 d≥3 的 IntroWhiteFrames 相同。</summary>
        private const int IntroWhiteFrames = 8;

        /// <summary>开场缩半帧数，与 id=61 d≥3 的 IntroShrinkFrames 相同。</summary>
        private const int IntroShrinkFrames = 22;

        /// <summary>从叠位滑到站位的帧数，与 id=61 d≥3 的 IntroSplitFrames 相同。</summary>
        private const int IntroSplitFrames = 28;

        /// <summary>
        /// 当次冲撞前的短闪，单位是逻辑帧（30 帧为 1 秒）。闪满的那一帧立刻开冲。
        /// 实战可调。初值 8 帧，大约 0.27 秒，和 id=61 单次闪白一样长，但后面不再等扬身。
        /// </summary>
        private const int FlashFrames = 8;

        /// <summary>
        /// 六只站定之后、第一次短闪之前的空档。实战可调。初值 6 帧。
        /// </summary>
        private const int AfterIntroReadFrames = 6;

        /// <summary>
        /// 两颗星掷出之后，至少再过这么多逻辑帧才允许下一次短闪。
        /// 回程更长时，还要等那只假身回到自己的站位。实战可调。初值 8 帧，大约 0.27 秒。
        /// </summary>
        private const int AfterStarsReadFrames = 8;

        /// <summary>
        /// 冲出框后回到自己站位的速度，相对去程冲撞速度的倍率。
        /// 实战可调。初值 2：回程大约是去程时间的一半，六次之间偏紧，假身仍看得到回来。
        /// </summary>
        private const float ReturnSpeedScale = 2f;

        /// <summary>跟 id=61 冲撞相同：每逻辑帧 20 DR 像素。短闪结束就用这个速度，不再另做加速。</summary>
        private const float ChargeSpeedPx = 20f * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;

        /// <summary>站位右缘离内底右缘。假身整只留在框内右侧，短闪在画面里。</summary>
        private const float RightInsetPx = 16f;

        private const float LaneMarginPx = 12f;

        private const float ExitPadPx = 12f;

        /// <summary>
        /// 头骨再沿后脑方向推出的距离，与 id=61 d≥4 身后星的 <c>EmergeBehindDeerDr</c> 相同。
        /// </summary>
        private const float BehindHeadPadPx =
            DanmakuCeremonialBeastDeathStarBullet.EmergeBehindDeerDr * PixelScale;

        /// <summary>
        /// 两颗星中心的间隔，大约不到一颗星的显示边长，只把一对分开。
        /// 实战可调。不排成心形墙。
        /// </summary>
        private const float StarPairGapPx = 36f;

        private const float StarHoldSec = 3.2f;

        private const float TailAfterExitSec = 0.4f;

        private const float MaxRunSec = 32f;

        private const string ChargeSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_plow";

        private const string CrySfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_shrill";

        private readonly DanmakuArena _arena;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly Creature _player;

        private readonly DanmakuCeremonialBeastRig _real;

        private readonly int _damage;

        private readonly List<Clone> _clones = [];

        private readonly List<int> _picks = [];

        private readonly RandomNumberGenerator _rng = new();

        private float _runTime;

        private float _logicFrames;

        private float _introTime;

        private float _splitTime;

        private float _lastStarAt = -1f;

        private float _nextFlashNotBefore;

        private int _chargesStarted;

        private int _starsSpawned;

        private int _starSerial;

        private int _spawnTries;

        private bool _sim;

        private bool _cryPlayed;

        private bool _spawned;

        private bool _introDone;

        private bool _abort;

        private bool _loggedHead;

        internal Task? HitTask { get; private set; }

        internal CloneChargeRun(
            DanmakuArena arena,
            DanmakuSoul soul,
            MonsterModel enemy,
            Creature player,
            DanmakuCeremonialBeastRig real,
            int damagePerBullet)
        {
            _arena = arena;
            _soul = soul;
            _enemy = enemy;
            _player = player;
            _real = real;
            _damage = Math.Max(1, damagePerBullet > 0 ? damagePerBullet : StarContactDamage);
            _rng.Randomize();
        }

        internal static void CheckLockedShape()
        {
            if (CloneCount != 6 || ChargeCount != 6)
                throw new InvalidOperationException("仪式兽 id=62 难度 1 要一次摆出六只假身，并且整回合正好冲撞六次。");

            if (StarsPerCharge != 2)
                throw new InvalidOperationException("仪式兽 id=62 难度 1 每次冲撞出框时，真身都要从后脑勺掷出两颗追踪星。");
        }

        internal async Task ExecuteAsync()
        {
            if (!Alive())
                return;

            OpenOrange();
            var field = _arena.BulletField;
            field.ConfigureBounds(_arena.BulletCoordinateBounds);
            field.BeginSimulation(_enemy, _soul);
            _sim = true;
            Log($"难度 1：六只假身，冲撞 {ChargeCount} 次，每次出框 {StarsPerCharge} 颗星。短闪 {FlashFrames} 帧，星后至少 {AfterStarsReadFrames} 帧，回程 {ReturnSpeedScale:0.00} 倍，星距 {StarPairGapPx:0} 像素。");

            if (!await WaitUntilReadyAsync())
            {
                Log("跳过：战斗框或身体还没准备好");
                return;
            }

            while (Alive() && _runTime < MaxRunSec && !_abort)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                _runTime += dt;
                if (!TryBox(out var box))
                    break;

                if (!_introDone)
                {
                    _introTime += dt;
                    TickIntro(box, dt);
                    if (_abort || !_introDone)
                        continue;
                }

                _logicFrames += dt * DanmakuOrangeSoulGameplay.LogicFps;
                HoldTrueBody();
                var heart = HeartRect();
                foreach (var clone in _clones)
                    TickMover(clone, dt, box, heart);

                ConsiderNextFlash();
                if (FightFinished())
                    break;
            }

            Log($"结束 t={_runTime:0.00} 冲={_chargesStarted} 星={_starsSpawned} 抽取={string.Join(",", _picks)}");
        }

        internal void Cleanup()
        {
            foreach (var clone in _clones)
            {
                clone.Rig.SetTelegraphFlash(0f);
                clone.Rig.SetFogAlpha(0f);
                clone.Rig.Restore();
            }

            if (_sim && GodotObject.IsInstanceValid(_arena.BulletField.Node))
                _arena.BulletField.EndSimulation();

            _sim = false;
            _real.SetTelegraphFlash(0f);
            _real.SetFogAlpha(0f);
            _real.Restore();
        }

        internal static void Log(string message) =>
            MainFile.Logger.Info("[BBT cry d1] " + message);

        private void OpenOrange()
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
            _arena.Node.Rotation = 0f;
            _real.PlayStand();
            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetGhostAlpha(1f);
            _real.SetTelegraphFlash(0f);
            _real.Place(0f, 0f);
            _real.Lift(BeastDrawZ);
            _real.SustainAboveBox();
        }

        private async Task<bool> WaitUntilReadyAsync()
        {
            for (var i = 0; i < 12; i++)
            {
                _real.Place(0f, 0f);
                _real.UpdateShape();
                if (TryBox(out _) && _real.Bounds.Size.X > 8f && _real.Bounds.Size.Y > 8f)
                    return true;

                await DanmakuFrameWait.NextClampedDeltaAsync();
            }

            return false;
        }

        /// <summary>
        /// 跟 id=61 d≥3 一样：先咆哮变白并缩到一半，再一次把假身从叠位滑出去。
        /// 滑的同时真身缩回原大，白雾褪尽。真身不留下常驻白雾，之后也不参加冲撞。
        /// </summary>
        private void TickIntro(Rect2 box, float dt)
        {
            if (!_cryPlayed)
            {
                _cryPlayed = true;
                _real.PlayCry();
                SfxCmd.Play(CrySfx);
                Log($"开场咆哮 t={_runTime:0.00}");
            }

            var shrinkSec = IntroShrinkFrames / DanmakuOrangeSoulGameplay.LogicFps;
            var splitSec = IntroSplitFrames / DanmakuOrangeSoulGameplay.LogicFps;
            var whiteSec = IntroWhiteFrames / DanmakuOrangeSoulGameplay.LogicFps;
            var shrinkU = Smooth(_introTime / shrinkSec);
            var whiteU = Smooth(whiteSec <= 0.0001f ? 1f : _introTime / whiteSec);
            whiteU = Mathf.Clamp(whiteU * 1.15f, 0f, 1f);

            _real.SustainAboveBox();
            _real.Place(0f, 0f);
            _real.SetGhostAlpha(1f);

            if (!_spawned)
            {
                _real.SetVisualScale(Mathf.Lerp(1f, CloneScale, shrinkU));
                _real.SetFogAlpha(whiteU);
                _real.SetTelegraphFlash(whiteU);
                _real.UpdateShape();
                if (shrinkU < 0.999f)
                    return;

                if (!TrySpawnClones(box))
                {
                    if (++_spawnTries < 8)
                        return;

                    Log($"跳过：六只假身没有到齐");
                    _abort = true;
                    return;
                }

                _spawned = true;
                Log($"分身={_clones.Count} 比例={CloneScale:0.00} 休息透明度={CloneRestAlpha:0.00}");
            }
            else
            {
                _splitTime += dt;
            }

            var splitU = Smooth(splitSec <= 0.0001f ? 1f : _splitTime / splitSec);
            var fade = 1f - splitU;
            _real.SetVisualScale(Mathf.Lerp(CloneScale, 1f, splitU));
            _real.SetFogAlpha(fade);
            _real.SetTelegraphFlash(fade);
            _real.UpdateShape();

            foreach (var clone in _clones)
            {
                var rig = clone.Rig;
                if (!rig.IsValid)
                    continue;

                rig.SustainAboveBox();
                rig.SetVisualScale(CloneScale);
                rig.SetFogAlpha(0f);
                rig.SetGhostAlpha(Mathf.Lerp(1f, CloneRestAlpha, splitU));
                rig.SetTelegraphFlash(fade);
                rig.Place(clone.Seat.X * splitU, clone.Seat.Y * splitU);
                rig.UpdateShape();
            }

            if (splitU < 0.999f)
                return;

            foreach (var clone in _clones)
            {
                var rig = clone.Rig;
                if (!rig.IsValid)
                    continue;

                rig.ShiftHome(clone.Seat);
                rig.Place(0f, 0f);
                rig.SetVisualScale(CloneScale);
                rig.SetGhostAlpha(CloneRestAlpha);
                rig.SetFogAlpha(0f);
                rig.SetTelegraphFlash(0f);
                rig.UpdateShape();
                clone.X = 0f;
            }

            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetTelegraphFlash(0f);
            _real.SetGhostAlpha(1f);
            _real.PlayStand();
            _introDone = true;
            _nextFlashNotBefore = AfterIntroReadFrames;
            Log($"开场结束 t={_runTime:0.00}");
        }

        private bool TrySpawnClones(Rect2 box)
        {
            var spawned = new List<Clone>();
            for (var i = 0; i < CloneCount; i++)
            {
                var rig = _real.SpawnPhantom(Vector2.Zero);
                if (rig == null || !rig.IsValid)
                {
                    ReleasePartial(spawned);
                    return false;
                }

                rig.SetVisualScale(CloneScale);
                rig.AttachPhantomLook();
                rig.SetFogAlpha(0f);
                rig.SetGhostAlpha(1f);
                rig.SetTelegraphFlash(1f);
                rig.Lift(BeastDrawZ);
                rig.SustainAboveBox();
                rig.Place(0f, 0f);
                rig.UpdateShape();
                var bounds = rig.Bounds;
                if (bounds.Size.X < 8f || bounds.Size.Y < 8f)
                {
                    spawned.Add(new Clone(i, rig, Vector2.Zero));
                    ReleasePartial(spawned);
                    return false;
                }

                var laneY = Mathf.Lerp(
                    box.Position.Y + LaneMarginPx,
                    box.End.Y - LaneMarginPx,
                    (i + 0.5f) / CloneCount);
                var seat = new Vector2(
                    box.End.X - RightInsetPx - bounds.End.X,
                    laneY - bounds.GetCenter().Y);
                spawned.Add(new Clone(i, rig, seat));
            }

            _clones.AddRange(spawned);
            return _clones.Count == CloneCount;
        }

        private static void ReleasePartial(List<Clone> spawned)
        {
            foreach (var clone in spawned)
                clone.Rig.Restore();
        }

        private void HoldTrueBody()
        {
            _real.SetVisualScale(1f);
            _real.SetFogAlpha(0f);
            _real.SetGhostAlpha(1f);
            _real.SetTelegraphFlash(0f);
            _real.Place(0f, 0f);
            _real.SustainAboveBox();
        }

        private void TickMover(Clone clone, float dt, Rect2 box, Rect2 heart)
        {
            var rig = clone.Rig;
            if (!rig.IsValid)
            {
                if (clone.Move != Move.Wait)
                {
                    clone.Move = Move.Wait;
                    clone.X = 0f;
                    if (!clone.StarsSent)
                    {
                        clone.StarsSent = true;
                        ArmNextFlashGap();
                    }
                }

                return;
            }

            if (clone.Move == Move.Wait)
            {
                HoldClone(clone, 0f);
                return;
            }

            if (clone.Move == Move.Flash)
            {
                HoldClone(clone, 1f);
                if (_logicFrames + 0.001f < clone.FlashStart + FlashFrames)
                    return;

                clone.Move = Move.Out;
                clone.FromX = clone.X;
                rig.SetTelegraphFlash(0f);
                rig.SetFogAlpha(0f);
                rig.SetGhostAlpha(CloneRestAlpha);
                rig.PlayCharge();
                SfxCmd.Play(ChargeSfx);
                Log($"冲撞 {clone.Index} 第{_picks.Count}次 t={_runTime:0.00}");
            }

            if (clone.Move == Move.Out)
            {
                clone.FromX = clone.X;
                clone.X -= (ChargeSpeedPx + DashPushPxPerSec()) * dt;
                HoldClone(clone, 0f);
                rig.UpdateShape();
                TryHit(clone, heart);
                if (rig.Bounds.End.X < box.Position.X - ExitPadPx)
                {
                    clone.Move = Move.Back;
                    rig.PlayStand();
                    TrySpawnStars(clone);
                }

                return;
            }

            clone.FromX = clone.X;
            clone.X = Mathf.Min(0f, clone.X + ChargeSpeedPx * ReturnSpeedScale * dt);
            HoldClone(clone, 0f);
            rig.UpdateShape();
            TryHit(clone, heart);
            if (!clone.StarsSent)
                TrySpawnStars(clone);

            if (clone.X < -0.5f)
                return;

            clone.X = 0f;
            clone.Move = Move.Wait;
            HoldClone(clone, 0f);
            if (!clone.StarsSent)
            {
                clone.StarsSent = true;
                ArmNextFlashGap();
                Log($"冲撞 {clone.Index} 出框后没有掷出星");
            }
        }

        private void ConsiderNextFlash()
        {
            if (_clones.Count != CloneCount || _chargesStarted >= ChargeCount)
                return;

            if (_logicFrames + 0.001f < _nextFlashNotBefore)
                return;

            foreach (var clone in _clones)
            {
                if (clone.Move != Move.Wait)
                    return;
            }

            var index = _rng.RandiRange(0, _clones.Count - 1);
            var picked = _clones[index];
            _chargesStarted++;
            _picks.Add(picked.Index);
            picked.Move = Move.Flash;
            picked.FlashStart = _logicFrames;
            picked.Struck = false;
            picked.StarsSent = false;
            picked.FromX = picked.X;
            HoldClone(picked, 1f);
            Log($"短闪 {picked.Index} 第{_chargesStarted}次");
        }

        private void HoldClone(Clone clone, float flash)
        {
            var rig = clone.Rig;
            if (!rig.IsValid)
                return;

            var weight = Mathf.Clamp(flash, 0f, 1f);
            rig.SustainAboveBox();
            rig.SetVisualScale(CloneScale);
            rig.SetFogAlpha(0f);
            rig.SetGhostAlpha(Mathf.Lerp(CloneRestAlpha, 1f, weight));
            rig.SetTelegraphFlash(weight);
            rig.Place(clone.X, 0f);
        }

        private void TryHit(Clone clone, Rect2 heart)
        {
            if (clone.Struck || DanmakuInvulnerability.IsInvulnerable(_player))
                return;

            var step = clone.FromX - clone.X;
            var swept = heart;
            if (step > 0.01f)
                swept = new Rect2(heart.Position, heart.Size + new Vector2(step, 0f));
            else if (step < -0.01f)
                swept = new Rect2(heart.Position + new Vector2(step, 0f), heart.Size + new Vector2(-step, 0f));

            if (!clone.Rig.Overlaps(swept))
                return;

            clone.Struck = true;
            var hit = DanmakuBulletHit.TryApplyHitAsync(_player, _enemy, _damage);
            HitTask = HitTask == null ? hit : Task.WhenAll(HitTask, hit);
        }

        private void TrySpawnStars(Clone clone)
        {
            if (clone.StarsSent)
                return;

            if (!TryBehindHead(out var behind, out var side, out var how))
                return;

            var globals = new[]
            {
                behind - side * (StarPairGapPx * 0.5f),
                behind + side * (StarPairGapPx * 0.5f),
            };
            var locals = new Vector2[StarsPerCharge];
            for (var s = 0; s < StarsPerCharge; s++)
            {
                if (!TryInteriorLocal(globals[s], out locals[s]))
                    return;
            }

            var field = _arena.BulletField;
            var spawned = 0;
            for (var s = 0; s < StarsPerCharge; s++)
            {
                var bullet = DanmakuCeremonialBeastDeathStarBullet.CreateImmediateSeek(
                    locals[s],
                    _starSerial++,
                    PixelScale,
                    _damage);
                if (field.Spawn(bullet, _enemy) != null)
                    spawned++;
            }

            if (spawned <= 0)
                return;

            clone.StarsSent = true;
            ArmNextFlashGap();

            _starsSpawned += spawned;
            _lastStarAt = _runTime;
            if (!_loggedHead)
            {
                _loggedHead = true;
                Log($"头后星来源 {how} 位置=({behind.X:0.0},{behind.Y:0.0})");
            }

            if (spawned != StarsPerCharge)
            {
                Log($"冲撞 {clone.Index} 出框时星不够：{spawned}/{StarsPerCharge}");
                return;
            }

            Log($"冲撞 {clone.Index} 出框，掷出 {spawned} 颗星");
        }

        private void ArmNextFlashGap()
        {
            var at = _logicFrames + AfterStarsReadFrames;
            if (at > _nextFlashNotBefore)
                _nextFlashNotBefore = at;
        }

        private bool TryBehindHead(out Vector2 behind, out Vector2 side, out string how)
        {
            behind = default;
            side = Vector2.Down;
            how = "none";
            if (_real.TryBoneGlobal("head", out var head))
            {
                var back = Vector2.Right;
                if (_real.TryBoneGlobal("face", out var face) && head.DistanceSquaredTo(face) > 16f)
                    back = (head - face).Normalized();
                else if (_real.TryBoneGlobal("neck", out var neck) && head.DistanceSquaredTo(neck) > 16f)
                    back = (neck - head).Normalized();

                behind = head + back * BehindHeadPadPx;
                side = new Vector2(-back.Y, back.X);
                if (side.LengthSquared() > 0.01f)
                    side = side.Normalized();
                how = "bone";
                return side.LengthSquared() > 0.01f;
            }

            _real.UpdateShape();
            var bounds = _real.Bounds;
            if (bounds.Size.X < 8f || bounds.Size.Y < 8f)
                return false;

            behind = new Vector2(bounds.End.X + BehindHeadPadPx, bounds.GetCenter().Y);
            how = "bounds";
            return true;
        }

        private bool TryInteriorLocal(Vector2 global, out Vector2 local)
        {
            local = global;
            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return false;

            local = interior.GetGlobalTransform().AffineInverse() * global;
            return true;
        }

        private bool FightFinished()
        {
            if (!_introDone || _chargesStarted < ChargeCount)
                return false;

            foreach (var clone in _clones)
            {
                if (clone.Move != Move.Wait)
                    return false;
            }

            if (_lastStarAt < 0f)
                return _runTime >= TailAfterExitSec;

            if (!_arena.BulletField.AnyUnconsumed(bullet =>
                    bullet.TypeId == DanmakuCeremonialBeastDeathStarBullet.TypeId))
                return true;

            return _runTime >= _lastStarAt + StarHoldSec;
        }

        private bool TryBox(out Rect2 box)
        {
            box = default;
            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return false;

            box = interior.GetGlobalRect();
            return box.Size.X > 64f && box.Size.Y > 64f;
        }

        private Rect2 HeartRect()
        {
            var center = _soul.Node.GetGlobalTransform() * (DanmakuSoul.HitboxSize * 0.5f);
            var half = DanmakuOrangeSoulAssets.HeartSourceSize * PixelScale * 0.5f;
            return new Rect2(center - Vector2.One * half, Vector2.One * half * 2f);
        }

        private static float DashPushPxPerSec() =>
            DanmakuOrangeSoulGameplay.IsActive
                ? DanmakuOrangeSoulGameplay.DashPushDr * PixelScale * DanmakuOrangeSoulGameplay.LogicFps
                : 0f;

        private static float Smooth(float u)
        {
            u = Mathf.Clamp(u, 0f, 1f);
            return u * u * (3f - 2f * u);
        }

        private bool Alive() =>
            !_enemy.Creature.IsDead
            && !_player.IsDead
            && GodotObject.IsInstanceValid(_arena.Node)
            && GodotObject.IsInstanceValid(_soul.Node)
            && _soul.ParticipatesInDanmaku
            && _real.IsValid;

        private enum Move
        {
            Wait,
            Flash,
            Out,
            Back,
        }

        private sealed class Clone
        {
            internal Clone(int index, DanmakuCeremonialBeastRig rig, Vector2 seat)
            {
                Index = index;
                Rig = rig;
                Seat = seat;
            }

            internal int Index { get; }

            internal DanmakuCeremonialBeastRig Rig { get; }

            internal Vector2 Seat { get; }

            internal float X { get; set; }

            internal float FromX { get; set; }

            internal float FlashStart { get; set; }

            internal Move Move { get; set; }

            internal bool Struck { get; set; }

            internal bool StarsSent { get; set; }
        }
    }
}
