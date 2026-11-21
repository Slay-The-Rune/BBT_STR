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
/// 仪式兽 id=64 碾碎。封闭橙魂框。鹿站在框顶正中，间隔极短地连着踩，把框顶往下压（d≥1 多压 20%），再掉碎石。
/// 框顶内沿的四芒星跟着框顶下来。框底边是蓝色的：灵魂往下冲撞底边，把底边往下踹、把框撑高，免得被压死。
/// 可玩区矮到一个灵魂高（40 像素）时鹿不再碾。灵魂高度锁在框底上方，左右横移，尖头朝下。
/// 四芒星、碎石接触都打碾碎伤害。结束后照原版加力量（在补丁里）。
/// </summary>
internal static class DanmakuCeremonialBeastCrushPattern
{
    internal const int PatternId = 64;

    private const int FallbackDamage = 11;

    internal static readonly Vector2 CrushOuterSize = new(720f, 456f);

    /// <summary>开场底边停在手牌区上方这么远，留给灵魂把底边往下踹。</summary>
    private const float BottomKickRoomPx = 160f;

    /// <summary>心画出的底边离框底的距离。最轻的一下冲刺约 60px，够得着。</summary>
    internal const float DiveGapPx = 48f;

    private const float RunSec = 7f;

    private const float StompTempo = 1.2f;

    private const float FirstStompSec = 0.5f / StompTempo;

    private const float StompIntervalSec = 0.45f / StompTempo;

    /// <summary>踩踏动画加速播，触发到落脚这么久。</summary>
    private const float StompImpactSec = 0.25f / StompTempo;

    private const float StompAnimScale = 1.8f * StompTempo;

    /// <summary>每一脚把框顶压下这么多。开场可玩区大约 430 像素，不撞底的话六七脚就压到人。</summary>
    private const float SquashEasyPx = 46f;

    /// <summary>d≥1 每一脚多压 20%。</summary>
    private const float SquashHardScale = 1.2f;

    private const float SquashPxPerSec = 420f;

    private const float MinRestorePx = 16f;

    private const float MaxRestorePx = 64f;

    internal static float FloorKickDistance(float charge01) =>
        Mathf.Lerp(MinRestorePx, MaxRestorePx, Mathf.Clamp(charge01, 0f, 1f));

    private const float RestorePxPerSec = 420f;

    /// <summary>可玩区只剩一个灵魂那么高（画出的心是 40 像素）时，鹿不再碾。</summary>
    private static float StopInteriorPx =>
        DanmakuOrangeSoulAssets.HeartSourceSize * DanmakuOrangeSoulAssets.PixelScale;

    private const int RubbleEasy = 1;

    private const int RubbleHard = 2;

    /// <summary>每一脚再多掉一块的机会。</summary>
    private const float ExtraRubbleChance = 0.35f;

    private const float RubbleExtentPx = 40f;

    private const float RubbleGravity = 1500f;

    private const float RubbleStartSpeed = 80f;

    /// <summary>蓝底边。DR 可冲撞蓝雾的颜色提亮，画在框边上看得清。</summary>
    private static readonly Color FloorBlue = new(0.1f, 0.5f, 1f, 1f);

    private const float EndHoldSec = 0.35f;

    private const string AttackSfx = "event:/sfx/enemy/enemy_attacks/ceremonial_beast/ceremonial_beast_attack";

    /// <summary>开框前调用：打开俯冲锁高并请求封闭框。底边下方留空，灵魂才踹得动。框的尺寸和魂的出生点在出场动画里就要对。</summary>
    internal static void PrepareOpening()
    {
        DanmakuOrangeSoulGameplay.BeginDive(DiveGapPx);
        var viewport = NGame.Instance?.GetViewportRect().Size ?? new Vector2(1920f, 1080f);
        var offset = DanmakuArena.ComputeOffsetLeavingBottomGap(viewport, CrushOuterSize, BottomKickRoomPx);
        DanmakuArenaHost.RequestOuterSize(CrushOuterSize, layoutOffset: offset);
    }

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
        var run = new CrushRun(arena, field, soul, enemy, rig, damage, hard);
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

    private sealed class CrushRun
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

        private readonly List<float> _impacts = [];

        private Node2D? _root;

        private DanmakuCeremonialBeastRubbleFx? _rubbleFx;

        private ColorRect? _floor;

        private float _time;

        private float _openHeight;

        private float _minHeight;

        private float _targetHeight;

        private float _height;

        internal CrushRun(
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
            DanmakuPatternRandom.Initialize(_rng, "beast.crush.rubble");
            if (rig != null)
                _perch = new DanmakuCeremonialBeastPerch(rig, arena);
        }

        private float SquashPx => SquashEasyPx * (_hard ? SquashHardScale : 1f);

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

            // dm 从别的招式借跑时开框前没有预备，这里补成同一个封闭框。
            if (!DanmakuOrangeSoulGameplay.Dive)
            {
                DanmakuOrangeSoulGameplay.EndFreeFlight();
                DanmakuOrangeSoulGameplay.BeginDive(DiveGapPx);
                var viewport = _arena.Node.GetViewportRect().Size;
                var offset = DanmakuArena.ComputeOffsetLeavingBottomGap(viewport, CrushOuterSize, BottomKickRoomPx);
                DanmakuArenaHost.SetClosedOrangeFrame(CrushOuterSize, offset.Y);
                _arena.SyncLayoutToViewport();
                DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            }

            _soul.ScriptedMotion = false;
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            _arena.Node.Rotation = 0f;
            // 碎石从框顶上方掉进来，框外那一截不画。
            _arena.SetInteriorClip(true);

            _openHeight = _arena.OuterSize.Y;
            var thickness = _arena.CurrentFrameThickness;
            _minHeight = Mathf.Min(_openHeight, StopInteriorPx + thickness * 2f);
            _targetHeight = _openHeight;
            _height = _openHeight;

            if (_rig != null && _rig.IsValid)
            {
                _rig.Lift(DanmakuCeremonialBeastCryPattern.BeastDrawZ);
                _rig.SustainAboveBox();
                _rig.SuppressNearSoulFog();
                _rig.PlayStand();
                _rig.SetSpineTimeScale(StompAnimScale);
            }

            _floor = new ColorRect
            {
                Name = "CrushFloor",
                Color = FloorBlue,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                AnchorLeft = 0f,
                AnchorRight = 1f,
                AnchorTop = 1f,
                AnchorBottom = 1f,
                OffsetLeft = 0f,
                OffsetRight = 0f,
                OffsetTop = -thickness,
                OffsetBottom = 0f,
                ZAsRelative = true,
                ZIndex = 1,
            };
            _arena.Node.AddChildSafely(_floor);

            var interior = _arena.Interior;
            if (GodotObject.IsInstanceValid(interior))
            {
                _root = new Node2D { Name = "CrushFx", ZAsRelative = true, ZIndex = 2 };
                interior.AddChildSafely(_root);
                _rubbleFx = new DanmakuCeremonialBeastRubbleFx(_root, followsWorld: false);
            }
        }

        /// <summary>共用附着星设计，只贴顶边；蓝色底边留给俯冲冲撞。</summary>
        internal void Spawn() =>
            DanmakuCryBorderStars.Spawn(_field, _arena.BulletCoordinateBounds, _enemy, _damage,
                includeBottom: false, followsWorld: false);

        internal async Task LoopAsync()
        {
            var nextStomp = FirstStompSec;
            while (true)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive())
                    return;

                _soul.ScriptedMotion = false;
                var frozen = DanmakuOrangeSoulGameplay.IsFrozen;
                if (!frozen)
                    _time += dt;

                if (_time < RunSec && _time >= nextStomp)
                {
                    nextStomp += StompIntervalSec;
                    // 已经只剩一个灵魂高就不再起脚。底边被踹开、框又变高之后继续碾。
                    if (_targetHeight > _minHeight + 0.5f)
                        Stomp();
                }

                for (var i = _impacts.Count - 1; i >= 0; i--)
                {
                    if (_time < _impacts[i])
                        continue;

                    _impacts.RemoveAt(i);
                    Impact();
                }

                _rubbleFx?.Tick(frozen ? 0f : dt);
                TakeFloorHits();
                TickHeight(frozen ? 0f : dt);
                _perch?.Tick();

                if (_time >= RunSec && _impacts.Count == 0 && !AnyRubble())
                    break;

                if (_time >= RunSec + 2f)
                    break;
            }

            await DanmakuFrameWait.WaitSecondsAsync(EndHoldSec);
        }

        internal void Cleanup()
        {
            if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.InterruptCharge();
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.SetInteriorClip(false);
            _field.RemoveByTypeId(DanmakuCeremonialBeastRubbleBullet.TypeId);
            _field.DestroyBulletsWhere(b => b.CryStarRuntime is { Kind: DanmakuCeremonialBeastCryStarKind.Border });
            if (_floor != null && GodotObject.IsInstanceValid(_floor))
                _floor.QueueFree();
            _floor = null;
            if (_root != null && GodotObject.IsInstanceValid(_root))
                _root.QueueFree();
            _root = null;
            _rubbleFx = null;
            _rig?.SetSpineTimeScale(1f);
            _rig?.Restore();
        }

        private void Stomp()
        {
            _rig?.PlayStomp();
            SfxCmd.Play(AttackSfx);
            _impacts.Add(_time + StompImpactSec);
        }

        private void Impact()
        {
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 90f);
            _targetHeight = Mathf.Max(_minHeight, _targetHeight - SquashPx);
            var count = _hard ? RubbleHard : RubbleEasy;
            if (_rng.Randf() < ExtraRubbleChance)
                count++;
            for (var i = 0; i < count; i++)
                SpawnRubble();
        }

        private void SpawnRubble()
        {
            var bounds = _arena.BulletCoordinateBounds;
            var half = RubbleExtentPx * 0.5f;
            var x = _rng.RandfRange(bounds.Position.X + half + 8f, bounds.End.X - half - 8f);
            var bullet = DanmakuCeremonialBeastRubbleBullet.Create(
                new Vector2(x, bounds.Position.Y - half),
                RubbleExtentPx,
                _rng.RandiRange(1, 3),
                breakable: false,
                followsWorld: false,
                0f,
                _damage,
                _enemy,
                _rng.RandfRange(-Mathf.Pi, Mathf.Pi),
                group: 0,
                velocityY: RubbleStartSpeed * _rng.RandfRange(0.8f, 1.2f),
                gravity: RubbleGravity,
                removeOnFloor: true,
                onFloor: OnRubbleFloor,
                physicalPresentation: true,
                angularVelocity: _rng.RandfRange(-6f, 6f));
            _field.Spawn(bullet, _enemy, "beast.crush.rubble");
            _rubbleFx?.EdgeBurst(new Vector2(x, bounds.Position.Y), ceiling: true, strength: 0.4f);
        }

        private void OnRubbleFloor(DanmakuBullet rock)
        {
            _rubbleFx?.EdgeBurst(new Vector2(DanmakuCeremonialBeastRubbleBullet.Center(rock).X,
                _arena.BulletCoordinateBounds.End.Y - 2f), ceiling: false, strength: 0.75f);
        }

        /// <summary>冲到框底一次，底边往下移一截，把框撑高。不超过开场高度。</summary>
        private void TakeFloorHits()
        {
            var hits = 0;
            var distance = 0f;
            var strongest = 0f;
            while (DanmakuOrangeSoulGameplay.TryTakeDiveFloorHit(out var charge01))
            {
                hits++;
                distance += FloorKickDistance(charge01);
                strongest = Mathf.Max(strongest, charge01);
            }
            if (hits == 0)
                return;

            _targetHeight = Mathf.Min(_openHeight, _targetHeight + distance);
            DanmakuOrangeSoulSounds.PlayCue("snd_impact", 0.7f, 1f);
            NGame.Instance?.ScreenShake(ShakeStrength.VeryWeak, ShakeDuration.Short, 90f);
            if (_root != null && GodotObject.IsInstanceValid(_soul.Node))
            {
                var heart = _soul.GetHitbox();
                var bottom = _arena.BulletCoordinateBounds.End.Y;
                // 向上反喷，碎屑留在可玩区；强蓄力喷得更远。
                _rubbleFx?.DashBurst(new Vector2(heart.GetCenter().X, bottom - 3f), Vector2.Up,
                    Mathf.Lerp(0.65f, 1.2f, strongest));
            }
        }

        /// <summary>
        /// 变矮时底边不动、框顶下移（鹿往下压）。变高时框顶不动、底边下移（灵魂把框踹宽）。
        /// 只有框顶动了，框内坐标原点才跟着动，魂和碎石要反着挪回来。星留在框顶内沿上。
        /// </summary>
        private void TickHeight(float dt)
        {
            if (dt <= 0f || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            var shrinking = _targetHeight < _height;
            var rate = shrinking ? SquashPxPerSec : RestorePxPerSec;
            _height = Mathf.MoveToward(_height, _targetHeight, rate * dt);
            if (Mathf.Abs(_height - _arena.OuterSize.Y) < 0.25f)
                return;

            if (shrinking)
            {
                var down = _arena.SetOuterHeightKeepBottom(_height);
                _height = _arena.OuterSize.Y;
                if (Mathf.IsZeroApprox(down))
                    return;

                DanmakuOrangeSoulGameplay.ShiftLogicY(_soul, -down);
                _rubbleFx?.ShiftY(-down);
                _field.ForEachUnconsumed(b =>
                {
                    if (b.RubbleRuntime is { } rt)
                    {
                        rt.CenterY -= down;
                        b.Position -= new Vector2(0f, down);
                    }
                });
                return;
            }

            _arena.SetOuterHeightKeepTop(_height);
            _height = _arena.OuterSize.Y;
        }

        private bool AnyRubble() =>
            _field.AnyUnconsumed(b => b.TypeId == DanmakuCeremonialBeastRubbleBullet.TypeId);
    }
}
