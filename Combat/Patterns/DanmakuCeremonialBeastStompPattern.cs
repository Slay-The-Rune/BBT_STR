using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽 id=63 踩踏。橙魂滚屏框，鹿站在框顶边正中原地踩踏：d=0 踩 4 次，d≥1 踩 6 次。
/// 每次踩下去，在灵魂前方按等距排一批竖着的碎石列，先在框边露个头抖着预告：
/// <list type="bullet">
/// <item>升起列：从框底逐块震出，各自沿抛物线升起、越过顶点再落下。</item>
/// <item>落下列：从框顶露头，预告 <see cref="DropTelegraphSec"/> 后自由落体，砸到框底停住，成一整面墙滚过去。</item>
/// </list>
/// 一列从框顶排到框底，石头之间留缝，判定缝仍比魂窄，钻不过去。每列有连续几块蓝色碎石（d=0 四块，d≥1 三块），聚成一截口：
/// 冲刺碰到就击碎，魂直接穿过，顿 <see cref="BreakHitstopFrames"/> 帧，不掉头。冲刺中碰蓝石不扣血。
/// 普通碎石接触打踩踏伤害。d≥1 列距略短。
/// </summary>
internal static class DanmakuCeremonialBeastStompPattern
{
    internal const int PatternId = 63;

    private const int FallbackDamage = 9;

    private static readonly float PixelScale = DanmakuOrangeSoulAssets.PixelScale;

    /// <summary>空闲滚屏（DR/逻辑帧）。−16 太快，碎石列一闪就过，放慢到一半。</summary>
    private const float CameraBaseDr = -8f;

    private const int StompCountEasy = 4;

    private const int StompCountHard = 6;

    private const float ColumnSpacingEasyPx = 330f;

    private const float ColumnSpacingHardPx = 270f;

    private const int BreakableEasy = 4;

    private const int BreakableHard = 3;

    /// <summary>第一列离灵魂中心的距离，往后按列距排到框右缘。</summary>
    private const float FirstColumnAheadPx = 420f;

    private const float RightMarginPx = 30f;

    private const float FirstStompSec = 0.5f;

    /// <summary>触发踩踏到脚落地的时间，地面在这一刻震、碎石列露头。</summary>
    private const float StompImpactSec = 0.5f;

    /// <summary>两次踩踏之间至少隔这么久，再按一批列滚完的时间放长，列与列首尾相接。</summary>
    private const float MinStompIntervalSec = 1.4f;

    private const float RockExtentPx = 44f;

    /// <summary>
    /// 目标阵列的最大中心距，实际按框高均分。静止列的判定缝最多为
    /// <see cref="ColumnHitboxGapPx"/>，仍比 16 像素的魂窄。
    /// </summary>
    private const float RockPitchPx = 68f;

    /// <summary>静止列上下两块判定之间的最大缝隙。</summary>
    private const float ColumnHitboxGapPx = 14f;

    /// <summary>预告时露进框里的高度。贴边的魂也碰不到。</summary>
    private const float PeekPx = 10f;

    private const float Gravity = 2600f;

    /// <summary>升起列滚到离灵魂这么近才逐块弹出，约 0.6～0.7 秒到各自的顶点。</summary>
    private const float RiseLeadPx = 380f;

    private const float DropTelegraphSec = 0.35f;

    private const float FallChance = 0.35f;

    /// <summary>
    /// 落下列只排在离灵魂这么远以外：预告加逐块下落最多约 1.1 秒，空闲滚屏到魂之前已落稳成墙。
    /// 所以每批第一列总是升起列。
    /// </summary>
    private const float MinFallAheadPx = 600f;

    private const int BreakHitstopFrames = 2;

    /// <summary>最后一批列全部滚过灵魂之后再收尾；最长再等这么久。</summary>
    private const float TailTimeoutSec = 4f;

    private const float EndHoldSec = 0.35f;

    private const string AttackSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_attack";

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet > 0 ? damagePerBullet : FallbackDamage, hard: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet > 0 ? damagePerBullet : FallbackDamage, hard: true);

    private static async Task RunAsync(MonsterModel enemy, int damage, bool hard)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null)
            return;

        var field = arena.BulletField;
        var rig = DanmakuCeremonialBeastRig.AdoptOrCreate(enemy);
        var run = new StompRun(arena, field, soul, enemy, rig, damage, hard);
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
            run.SpawnBorder();
            await run.LoopAsync();
        }
        finally
        {
            run.Cleanup();
            if (began && GodotObject.IsInstanceValid(field.Node))
                field.EndSimulation();
        }
    }

    /// <summary>挑连续的 <paramref name="pick"/> 块当蓝石，聚成一截可以冲开的口，不撒满整列。</summary>
    internal static HashSet<int> ClusterPick(RandomNumberGenerator rng, int count, int pick)
    {
        var chosen = new HashSet<int>();
        if (count <= 0 || pick <= 0)
            return chosen;

        pick = Math.Min(pick, count);
        var start = rng.RandiRange(0, count - pick);
        for (var i = 0; i < pick; i++)
            chosen.Add(start + i);

        return chosen;
    }

    private sealed class Column
    {
        internal required bool Falling { get; init; }

        internal required List<DanmakuBullet> Rocks { get; init; }

        internal float Telegraph { get; set; }

        internal bool Launched { get; set; }

        internal bool LandedFx { get; set; }

        internal bool Alive => Rocks.Exists(r => !r.Consumed);

        internal float? CenterX
        {
            get
            {
                foreach (var rock in Rocks)
                {
                    if (!rock.Consumed)
                        return DanmakuCeremonialBeastRubbleBullet.Center(rock).X;
                }

                return null;
            }
        }
    }

    private sealed class StompRun
    {
        private readonly DanmakuArena _arena;

        private readonly DanmakuBulletField _field;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly DanmakuCeremonialBeastRig? _rig;

        private readonly DanmakuCeremonialBeastPerch? _perch;

        private readonly int _damage;

        private readonly bool _hard;

        private readonly RandomNumberGenerator _rng = new();

        private readonly List<Column> _columns = [];

        private readonly List<float> _impacts = [];

        private Node2D? _root;

        private DanmakuCeremonialBeastRubbleFx? _rubbleFx;

        private float _time;

        private int _group;

        internal StompRun(
            DanmakuArena arena,
            DanmakuBulletField field,
            DanmakuSoul soul,
            MonsterModel enemy,
            DanmakuCeremonialBeastRig? rig,
            int damage,
            bool hard)
        {
            _arena = arena;
            _field = field;
            _soul = soul;
            _enemy = enemy;
            _rig = rig;
            _damage = damage;
            _hard = hard;
            DanmakuPatternRandom.Initialize(_rng, "beast.stomp.rubble");
            if (rig != null)
                _perch = new DanmakuCeremonialBeastPerch(rig, arena);
        }

        private int StompCount => _hard ? StompCountHard : StompCountEasy;

        private float Spacing => _hard ? ColumnSpacingHardPx : ColumnSpacingEasyPx;

        private int BreakableCount => _hard ? BreakableHard : BreakableEasy;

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
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(CameraBaseDr);
            DanmakuOrangeSoulGameplay.SetForwardSign(-1f);
            DanmakuOrangeSoulGameplay.SetFacingRadians(0f);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            _arena.Node.Rotation = 0f;
            // 升起列藏在框底下、落下列藏在框顶上，只露出预告的那一截。
            _arena.SetInteriorClip(true);

            if (_rig != null && _rig.IsValid)
            {
                _rig.Lift(DanmakuCeremonialBeastCryPattern.BeastDrawZ);
                _rig.SustainAboveBox();
                _rig.SuppressNearSoulFog();
                _rig.PlayStand();
            }

            var interior = _arena.Interior;
            if (GodotObject.IsInstanceValid(interior))
            {
                _root = new Node2D { Name = "StompFx", ZAsRelative = true, ZIndex = 2 };
                interior.AddChildSafely(_root);
                _rubbleFx = new DanmakuCeremonialBeastRubbleFx(_root);
            }
        }

        internal void SpawnBorder() =>
            DanmakuCryBorderStars.Spawn(_field, _arena.BulletCoordinateBounds, _enemy, _damage);

        internal async Task LoopAsync()
        {
            var nextStomp = FirstStompSec;
            var stomps = 0;
            var tail = 0f;
            while (true)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive())
                    return;

                _soul.ScriptedMotion = false;
                var frozen = DanmakuOrangeSoulGameplay.IsFrozen;
                if (!frozen)
                    _time += dt;

                _perch?.Tick();
                if (stomps < StompCount && _time >= nextStomp)
                {
                    Stomp();
                    stomps++;
                    nextStomp += StompInterval();
                }

                for (var i = _impacts.Count - 1; i >= 0; i--)
                {
                    if (_time < _impacts[i])
                        continue;

                    _impacts.RemoveAt(i);
                    Impact();
                }

                _rubbleFx?.Tick(frozen ? 0f : dt);
                TickColumns(frozen ? 0f : dt);
                TryBreak();

                if (stomps < StompCount || _impacts.Count > 0)
                    continue;

                tail += frozen ? 0f : dt;
                if (!AnyAhead() || tail >= TailTimeoutSec)
                    break;
            }

            await DanmakuFrameWait.WaitSecondsAsync(EndHoldSec);
        }

        internal void Cleanup()
        {
            if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.InterruptCharge();
            DanmakuOrangeSoulGameplay.SetCameraBaseDr(DanmakuOrangeSoulGameplay.CameraBaseDr);
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.SetInteriorClip(false);
            _field.RemoveByTypeId(DanmakuCeremonialBeastRubbleBullet.TypeId);
            _field.DestroyBulletsWhere(b => b.CryStarRuntime is { Kind: DanmakuCeremonialBeastCryStarKind.Border });
            _columns.Clear();
            if (_root != null && GodotObject.IsInstanceValid(_root))
                _root.QueueFree();
            _root = null;
            _rubbleFx = null;
            _rig?.Restore();
        }

        /// <summary>一批列刚好滚完一个间隔，下一批的第一列接在上一批最后一列后面。</summary>
        private float StompInterval()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var soulX = SoulCenterX();
            var span = bounds.End.X - RightMarginPx - (soulX + FirstColumnAheadPx);
            var count = Math.Max(1, Mathf.FloorToInt(span / Spacing) + 1);
            var speed = Mathf.Abs(CameraBaseDr) * PixelScale * DanmakuOrangeSoulGameplay.LogicFps;
            return Mathf.Max(MinStompIntervalSec, count * Spacing / Mathf.Max(1f, speed));
        }

        private void Stomp()
        {
            _rig?.PlayStomp();
            SfxCmd.Play(AttackSfx);
            _impacts.Add(_time + StompImpactSec);
        }

        private void Impact()
        {
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, 90f);
            var bounds = _arena.BulletCoordinateBounds;
            _rubbleFx?.EdgeBurst(new Vector2(bounds.GetCenter().X, bounds.Position.Y), ceiling: true, strength: 0.8f);
            SpawnColumns();
        }

        private void SpawnColumns()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var soulX = SoulCenterX();
            var right = bounds.End.X - RightMarginPx;
            var xs = new List<float>();
            for (var x = soulX + FirstColumnAheadPx; x <= right; x += Spacing)
                xs.Add(x);
            if (xs.Count == 0)
                xs.Add(right);

            foreach (var x in xs)
            {
                var falling = x - soulX >= MinFallAheadPx && _rng.Randf() < FallChance;
                _columns.Add(falling ? SpawnFalling(bounds, x) : SpawnRising(bounds, x));
                _rubbleFx?.EdgeBurst(new Vector2(x, falling ? bounds.Position.Y : bounds.End.Y), falling, 0.7f);
            }
        }

        private int RocksPerColumn(Rect2 bounds) =>
            Math.Max(2, Mathf.CeilToInt((bounds.Size.Y - RockExtentPx) / RockPitchPx) + 1);

        /// <summary>石块都埋在地表附近，各自向目标高度弹出，不再把地下排好的整列往上搬。</summary>
        private Column SpawnRising(Rect2 bounds, float x)
        {
            var count = RocksPerColumn(bounds);
            var half = RockExtentPx * 0.5f;
            var topY = bounds.End.Y + half - PeekPx;
            var blue = ClusterPick(_rng, count, BreakableCount);
            var group = ++_group;
            var phase = _rng.Randf() * Mathf.Tau;
            var rocks = new List<DanmakuBullet>(count);
            for (var i = 0; i < count; i++)
            {
                rocks.Add(SpawnRock(
                    new Vector2(x + _rng.RandfRange(-3f, 3f), i == 0 ? topY : bounds.End.Y + half + 14f + i * 3f),
                    blue.Contains(i),
                    group,
                    phase,
                    restY: null));
            }

            return new Column { Falling = false, Rocks = rocks };
        }

        /// <summary>底下那块从框顶露头。落到底那块贴着框底停住，整列从底排到顶。</summary>
        private Column SpawnFalling(Rect2 bounds, float x)
        {
            var count = RocksPerColumn(bounds);
            var half = RockExtentPx * 0.5f;
            var bottomY = bounds.Position.Y - half + PeekPx;
            var restBottom = bounds.End.Y - half;
            var pitch = ColumnPitch(bounds, count);
            var blue = ClusterPick(_rng, count, BreakableCount);
            var group = ++_group;
            var phase = _rng.Randf() * Mathf.Tau;
            var rocks = new List<DanmakuBullet>(count);
            for (var i = 0; i < count; i++)
            {
                var rank = count - 1 - i;
                var up = pitch * rank;
                rocks.Add(SpawnRock(
                    new Vector2(x + _rng.RandfRange(-3f, 3f), rank == 0 ? bottomY : bounds.Position.Y - half - 14f - rank * 3f),
                    blue.Contains(i),
                    group,
                    phase,
                    restY: restBottom - up));
            }

            return new Column { Falling = true, Rocks = rocks, Telegraph = DropTelegraphSec };
        }

        private static float ColumnPitch(Rect2 bounds, int count) =>
            Mathf.Min(RockPitchPx, (bounds.Size.Y - RockExtentPx) / Math.Max(1, count - 1));

        private DanmakuBullet SpawnRock(Vector2 center, bool breakable, int group, float phase, float? restY)
        {
            var bullet = DanmakuCeremonialBeastRubbleBullet.Create(
                center,
                RockExtentPx,
                _rng.RandiRange(1, 3),
                breakable,
                followsWorld: true,
                DanmakuOrangeSoulGameplay.VisualFakeCamXDr,
                _damage,
                _enemy,
                _rng.RandfRange(-Mathf.Pi, Mathf.Pi),
                group,
                waiting: true,
                gravity: Gravity,
                restY: restY,
                onFloor: OnColumnLanded,
                shakePhase: phase + _rng.RandfRange(-0.8f, 0.8f),
                physicalPresentation: true,
                angularVelocity: _rng.RandfRange(-5f, 5f),
                onLaunch: OnRockLaunched);
            // 图拉开了，判定仍几乎接上，缝比魂窄。
            bullet.HitboxSize = new Vector2(
                RockExtentPx * DanmakuCeremonialBeastRubbleBullet.HitboxScale,
                RockPitchPx - ColumnHitboxGapPx);
            // 没生成出来的不算进列里，免得收尾一直等它。
            if (_field.Spawn(bullet, _enemy, "beast.stomp.rubble") == null)
                bullet.Consumed = true;
            return bullet;
        }

        private void TickColumns(float dt)
        {
            var soulX = SoulCenterX();
            for (var i = _columns.Count - 1; i >= 0; i--)
            {
                var column = _columns[i];
                if (!column.Alive)
                {
                    _columns.RemoveAt(i);
                    continue;
                }

                if (column.Launched)
                    continue;

                if (column.Falling)
                {
                    column.Telegraph -= dt;
                    if (column.Telegraph <= 0f)
                        Launch(column);
                    continue;
                }

                if (column.CenterX is float x && x - soulX <= RiseLeadPx)
                {
                    Launch(column);
                }
            }
        }

        private void Launch(Column column)
        {
            column.Launched = true;
            var bounds = _arena.BulletCoordinateBounds;
            var pitch = ColumnPitch(bounds, column.Rocks.Count);
            for (var i = 0; i < column.Rocks.Count; i++)
            {
                var rock = column.Rocks[i];
                if (rock.Consumed || rock.RubbleRuntime is not { } rt)
                    continue;

                var gravity = Gravity * _rng.RandfRange(0.88f, 1.12f);
                if (column.Falling)
                {
                    // 每块从顶边独立脱落。下层先落，上层稍后落到自己的位置。
                    var rank = column.Rocks.Count - 1 - i;
                    var landingTime = 0.58f + rank * 0.024f + _rng.RandfRange(0f, 0.025f);
                    DanmakuCeremonialBeastRubbleBullet.QueueDrop(rock, gravity,
                        _rng.RandfRange(100f, 210f), landingTime);
                }
                else
                {
                    // 高处需要更大的出土冲量；低处稍后弹起。顶点附近也继续积分，不整列悬停。
                    var apexY = bounds.Position.Y + RockExtentPx * 0.5f + pitch * i - _rng.RandfRange(20f, 32f);
                    var apexTime = 0.63f + i * 0.009f + _rng.RandfRange(-0.025f, 0.025f);
                    DanmakuCeremonialBeastRubbleBullet.QueueRise(rock, apexY, gravity, apexTime);
                }
            }
        }

        private void OnRockLaunched(DanmakuBullet rock)
        {
            var bounds = _arena.BulletCoordinateBounds;
            var ceiling = rock.RubbleRuntime?.RestY != null;
            _rubbleFx?.EdgeBurst(new Vector2(DanmakuCeremonialBeastRubbleBullet.Center(rock).X,
                ceiling ? bounds.Position.Y : bounds.End.Y), ceiling, strength: 0.3f);
        }

        /// <summary>各块独立落地；同一列只播放一次落地震动和声音。</summary>
        private void OnColumnLanded(DanmakuBullet rock)
        {
            var group = rock.RubbleRuntime?.Group ?? 0;
            foreach (var column in _columns)
            {
                if (!column.Falling || column.LandedFx || column.Rocks.Count == 0)
                    continue;

                if (column.Rocks[0].RubbleRuntime?.Group != group)
                    continue;

                column.LandedFx = true;
                if (column.CenterX is float x)
                    _rubbleFx?.EdgeBurst(new Vector2(x, _arena.BulletCoordinateBounds.End.Y), ceiling: false, strength: 0.8f);
                NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 90f);
                DanmakuOrangeSoulSounds.PlayCue("snd_impact", 0.6f, 1f);
                return;
            }
        }

        /// <summary>冲刺中碰到蓝石：击碎，魂接着穿过去，只顿两帧，不掉头。</summary>
        private void TryBreak()
        {
            if (!DanmakuOrangeSoulGameplay.IsDashing || !GodotObject.IsInstanceValid(_soul.Node))
                return;

            var heart = _soul.GetHitbox();
            var broken = _field.DestroyBulletsWhere(
                b => b.TypeId == DanmakuCeremonialBeastRubbleBullet.TypeId
                     && b.RubbleRuntime is { Breakable: true }
                     && b.GetHitbox().Intersects(heart),
                b =>
                {
                    _rubbleFx?.DashBurst(DanmakuCeremonialBeastRubbleBullet.Center(b),
                        Vector2.Right.Rotated(DanmakuOrangeSoulGameplay.FacingRadians));
                });
            if (broken <= 0)
                return;

            DanmakuOrangeSoulSounds.PlayCue("snd_knight_boxbreak", 0.8f, 1f);
            DanmakuOrangeSoulGameplay.BeginHitstop(BreakHitstopFrames);
        }

        /// <summary>还有列没滚过灵魂。</summary>
        private bool AnyAhead()
        {
            var soulX = SoulCenterX();
            foreach (var column in _columns)
            {
                if (column.CenterX is float x && x + RockExtentPx > soulX)
                    return true;
            }

            return false;
        }

        private float SoulCenterX() =>
            GodotObject.IsInstanceValid(_soul.Node)
                ? _soul.GetHitbox().GetCenter().X
                : _arena.BulletCoordinateBounds.GetCenter().X;
    }
}
