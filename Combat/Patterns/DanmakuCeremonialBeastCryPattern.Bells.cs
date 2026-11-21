using System.Threading.Tasks;
using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 仪式兽 id=62 难度 1：864×576 的封闭橙魂框（1080×720 的 80%），再下移一截，敲钟掉头。
/// 魂从框的几何中心出发，默认向右飞（<see cref="DanmakuOrangeSoulGameplay.FreeFlight"/>），不滚屏。
/// 两口钟贴左右内沿，上下匀速往返：左钟先向上，右钟先向下。
/// 蓄力冲撞敲到钟：播摆动帧和左右各自的钟声，走 <see cref="DanmakuOrangeSoulGameplay.ReverseFlight"/>
/// 翻转前进方向并顿 <see cref="BellHitstopFrames"/> 帧。钟是可冲撞物件，叠 DR 式蓝雾。
/// 内框边一圈固定四芒星。框中心每次随机抽一种运动模板（时钟、公转、传送带），方向也随机。
/// 星接触打 12，不可消。钟本身不伤人。开场给灵魂 <see cref="BellOpeningInvulnSeconds"/> 秒无敌。
/// 魂顶到左右框边也会掉头（不顿帧），只是那里有星。
/// </summary>
internal static partial class DanmakuCeremonialBeastCryPattern
{
    internal static readonly Vector2 BellOuterSize = new(864f, 576f);

    /// <summary>在默认居中位置上再下移。放不下手牌区时收到贴着手牌。</summary>
    private const float BellDownPx = 48f;

    /// <summary>开场无敌。比橙魂受击上限（24 逻辑帧，0.8 秒）短，不会被截掉。</summary>
    private const float BellOpeningInvulnSeconds = 0.5f;

    /// <summary>空闲飞行速度（DR/逻辑帧）。−16 在封闭框里两秒不到就撞墙，这里放慢。</summary>
    private const float BellFlightBaseDr = -5f;

    /// <summary>敲钟的顿帧，逻辑帧。</summary>
    internal const int BellHitstopFrames = 4;

    private const float BellRunSec = 14f;

    /// <summary>钟贴图 120×120，画成这个边长。</summary>
    private const float BellDisplayPx = 96f;

    /// <summary>判定只取钟身中间这一块，摆动帧的挂环和边缘透明处不算。</summary>
    private const float BellHitboxScale = 0.7f;

    private const float BellSlidePxPerSec = 110f;

    private const int BellFrameCount = 20;

    private const float BellSwingFps = 30f;

    private const string BellFrameDir = "res://BBT_STR/images/danmaku/bullet/ceremonial-beast/bell_frames";

    /// <summary>内框边星的显示边长。判定是 0.75 倍（30px），相邻判定之间留 10px，比魂窄，钻不过去。</summary>
    private const float RimStarExtentPx = 40f;

    private const float RimStarPitchPx = 40f;

    /// <summary>钟心离框边星内沿再留的空。两口钟贴左右，中间留给星阵。</summary>
    private const float BellSideClearPx = 36f;

    /// <summary>
    /// 中心时钟式的针长。四颗间距是它的三分之一，判定缝比魂窄。
    /// 扫过的圆停在两口钟之间，尖端碰不到钟。
    /// </summary>
    private const float CenterClockLengthPx = 176f;

    /// <summary>中心公转组的半径。三颗之间的空当比魂宽，钻得过去，也碰不到两边的钟。</summary>
    private const float CenterOrbitRadiusPx = 120f;

    private static readonly Texture2D?[] LeftBellFrames = new Texture2D?[BellFrameCount];

    private static readonly Texture2D?[] RightBellFrames = new Texture2D?[BellFrameCount];

    /// <summary>
    /// 开框前调用：打开自由飞行并请求 864×576 的封闭框，再下移。框的尺寸和魂的出生点在出场动画里就要对。
    /// </summary>
    internal static void PrepareBellOpening()
    {
        DanmakuOrangeSoulGameplay.BeginFreeFlight(BellFlightBaseDr);
        DanmakuArenaHost.RequestOuterSize(BellOuterSize, layoutOffset: new Vector2(0f, BellDownPx));
    }

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunBellsAsync(enemy, damagePerBullet > 0 ? damagePerBullet : StarContactDamage);

    private static async Task RunBellsAsync(MonsterModel enemy, int damage)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null)
            return;

        var field = arena.BulletField;
        var run = new BellRun(arena, field, soul, enemy, damage);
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

    private static Texture2D? BellFrame(bool left, int index)
    {
        index = Mathf.Clamp(index, 0, BellFrameCount - 1);
        var cache = left ? LeftBellFrames : RightBellFrames;
        if (cache[index] is { } cached && GodotObject.IsInstanceValid(cached))
            return cached;

        var side = left ? "bell_left" : "bell_right";
        var path = $"{BellFrameDir}/{side}/{side}_{index:00}.png";
        if (!ResourceLoader.Exists(path))
            return null;

        var texture = GD.Load<Texture2D>(path);
        cache[index] = texture;
        return texture;
    }

    private sealed class Bell
    {
        internal required bool Left { get; init; }

        internal required Sprite2D Sprite { get; init; }

        internal required float X { get; init; }

        internal float Y { get; set; }

        /// <summary>−1 向上，+1 向下。</summary>
        internal float Direction { get; set; }

        /// <summary>摆动播了多久。负数是静止在第 0 帧。</summary>
        internal float SwingTime { get; set; } = -1f;

        /// <summary>魂离开过这口钟才能再敲，免得同一次重叠连敲两下。</summary>
        internal bool Armed { get; set; } = true;

        internal Rect2 Hitbox
        {
            get
            {
                var size = Vector2.One * (BellDisplayPx * BellHitboxScale);
                return new Rect2(new Vector2(X, Y) - size * 0.5f, size);
            }
        }
    }

    private sealed class BellRun
    {
        private readonly DanmakuArena _arena;

        private readonly DanmakuBulletField _field;

        private readonly DanmakuSoul _soul;

        private readonly MonsterModel _enemy;

        private readonly int _damage;

        private readonly List<Bell> _bells = [];

        private Node2D? _root;

        private float _time;

        private float _minY;

        private float _maxY;

        internal BellRun(DanmakuArena arena, DanmakuBulletField field, DanmakuSoul soul, MonsterModel enemy, int damage)
        {
            _arena = arena;
            _field = field;
            _soul = soul;
            _enemy = enemy;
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

            // dm 从别的招式借跑时开框前没有预备，这里补成同一个封闭框。
            if (!DanmakuOrangeSoulGameplay.FreeFlight)
            {
                DanmakuOrangeSoulGameplay.BeginFreeFlight(BellFlightBaseDr);
                DanmakuArenaHost.SetClosedOrangeFrame(BellOuterSize, BellDownPx);
                _arena.SyncLayoutToViewport();
                DanmakuOrangeSoulGameplay.PlaceLogicPosition(_soul);
            }

            _soul.ScriptedMotion = false;
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            DanmakuOrangeSoulGameplay.CameraSpeedOverrideDr = null;
            DanmakuOrangeSoulGameplay.ChargeInputLocked = false;
            _arena.Node.Rotation = 0f;
        }

        internal void Spawn()
        {
            var bounds = _arena.BulletCoordinateBounds;
            DanmakuInvulnerability.GrantSouls(_arena.Souls, BellOpeningInvulnSeconds);
            SpawnRim(bounds);
            SpawnCenter(bounds);

            var interior = _arena.Interior;
            if (!GodotObject.IsInstanceValid(interior))
                return;

            _root = new Node2D { Name = "CryBells", ZAsRelative = true, ZIndex = 1 };
            interior.AddChildSafely(_root);
            var reach = RimStarExtentPx + BellDisplayPx * 0.5f;
            _minY = bounds.Position.Y + reach;
            _maxY = bounds.End.Y - reach;
            if (_maxY < _minY)
                _minY = _maxY = bounds.GetCenter().Y;

            var axisY = bounds.GetCenter().Y;
            var side = RimStarExtentPx + BellDisplayPx * 0.5f + BellSideClearPx;
            var leftX = bounds.Position.X + side;
            var rightX = bounds.End.X - side;
            if (rightX - leftX < BellDisplayPx)
            {
                leftX = bounds.Position.X + bounds.Size.X / 3f;
                rightX = bounds.Position.X + bounds.Size.X * 2f / 3f;
            }

            AddBell(left: true, leftX, axisY, -1f);
            AddBell(left: false, rightX, axisY, 1f);
        }

        internal async Task LoopAsync()
        {
            while (_time < BellRunSec)
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive())
                    return;

                _soul.ScriptedMotion = false;
                var frozen = DanmakuOrangeSoulGameplay.IsFrozen;
                if (!frozen)
                    _time += dt;

                foreach (var bell in _bells)
                    TickBell(bell, frozen ? 0f : dt);

                TryStrike();
            }

            await DanmakuFrameWait.WaitSecondsAsync(EndHoldSec);
        }

        internal void Cleanup()
        {
            if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.InterruptCharge();
            DanmakuOrangeSoulGameplay.WorldTimeScale = 1f;
            if (_root != null && GodotObject.IsInstanceValid(_root))
                _root.QueueFree();
            _root = null;
            _bells.Clear();
        }

        private void AddBell(bool left, float x, float y, float direction)
        {
            if (_root == null)
                return;

            var texture = BellFrame(left, 0);
            var native = texture == null ? BellDisplayPx : Mathf.Max(texture.GetSize().X, texture.GetSize().Y);
            var sprite = new Sprite2D
            {
                Name = left ? "BellLeft" : "BellRight",
                Texture = texture,
                Centered = true,
                Position = new Vector2(x, y),
                Scale = Vector2.One * (BellDisplayPx / Mathf.Max(1f, native)),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                Material = DanmakuCeremonialBeastRig.CreateDashableFogMaterial(),
            };
            _root.AddChildSafely(sprite);
            _bells.Add(new Bell { Left = left, Sprite = sprite, X = x, Y = y, Direction = direction });
        }

        private void TickBell(Bell bell, float dt)
        {
            if (dt > 0f && _maxY > _minY)
            {
                var y = bell.Y + bell.Direction * BellSlidePxPerSec * dt;
                if (y < _minY)
                {
                    y = _minY + (_minY - y);
                    bell.Direction = 1f;
                }
                else if (y > _maxY)
                {
                    y = _maxY - (y - _maxY);
                    bell.Direction = -1f;
                }

                bell.Y = Mathf.Clamp(y, _minY, _maxY);
            }

            var frame = 0;
            if (bell.SwingTime >= 0f)
            {
                bell.SwingTime += dt;
                frame = (int)(bell.SwingTime * BellSwingFps);
                if (frame >= BellFrameCount)
                {
                    bell.SwingTime = -1f;
                    frame = 0;
                }
            }

            if (!GodotObject.IsInstanceValid(bell.Sprite))
                return;

            bell.Sprite.Position = new Vector2(bell.X, bell.Y);
            if (BellFrame(bell.Left, frame) is { } texture && bell.Sprite.Texture != texture)
                bell.Sprite.Texture = texture;
        }

        /// <summary>冲撞中碰到钟才算敲。普通飞过去只是穿过。</summary>
        private void TryStrike()
        {
            if (!GodotObject.IsInstanceValid(_soul.Node))
                return;

            var heart = _soul.GetHitbox();
            foreach (var bell in _bells)
            {
                if (!bell.Hitbox.Intersects(heart))
                {
                    bell.Armed = true;
                    continue;
                }

                if (!bell.Armed || !DanmakuOrangeSoulGameplay.IsDashing)
                    continue;

                bell.Armed = false;
                bell.SwingTime = 0f;
                DanmakuOrangeSoulSounds.PlayCue(bell.Left ? "bell_left" : "bell_right", 1f, 1f);
                PlayStunWave(bell);
                DanmakuOrangeSoulGameplay.ReverseFlight(BellHitstopFrames);
                return;
            }
        }

        /// <summary>
        /// 和野兽咆哮同一套 <see cref="NScreamVfx"/>（<c>vfx/vfx_scream</c>）。
        /// 钉在敲中那一帧的钟心，钟接着滑走时波纹留在原地。
        /// </summary>
        private void PlayStunWave(Bell bell)
        {
            if (_root == null || !GodotObject.IsInstanceValid(_root))
                return;

            var wave = NScreamVfx.Create(Vector2.Zero);
            if (wave == null)
                return;

            wave.ZAsRelative = true;
            wave.ZIndex = 3;
            _root.AddChildSafely(wave);
            if (!GodotObject.IsInstanceValid(wave) || wave.GetParent() != _root)
                return;

            wave.Position = new Vector2(bell.X, bell.Y);
        }

        /// <summary>四条内框边排满。星心离框边半个显示边长，整颗画在框里，判定碰得到贴边的魂。</summary>
        private void SpawnRim(Rect2 bounds)
        {
            var inset = RimStarExtentPx * 0.5f;
            var left = bounds.Position.X + inset;
            var right = bounds.End.X - inset;
            var top = bounds.Position.Y + inset;
            var bottom = bounds.End.Y - inset;
            var serial = 0;
            foreach (var x in Spread(left, right))
            {
                SpawnRimStar(new Vector2(x, top), serial++);
                SpawnRimStar(new Vector2(x, bottom), serial++);
            }

            var column = Spread(top, bottom);
            for (var i = 1; i < column.Count - 1; i++)
            {
                SpawnRimStar(new Vector2(left, column[i]), serial++);
                SpawnRimStar(new Vector2(right, column[i]), serial++);
            }
        }

        private static List<float> Spread(float from, float to)
        {
            var list = new List<float>();
            var length = to - from;
            if (length <= 0f)
            {
                list.Add((from + to) * 0.5f);
                return list;
            }

            var steps = Math.Max(1, Mathf.CeilToInt(length / RimStarPitchPx));
            for (var i = 0; i <= steps; i++)
                list.Add(from + length * i / steps);
            return list;
        }

        private void SpawnRimStar(Vector2 center, int serial)
        {
            _field.SpawnAt(DanmakuCeremonialBeastCryStarBullet.Create(
                DanmakuCeremonialBeastCryStarKind.Fixed,
                center,
                0f,
                0f,
                (serial & 1) == 0 ? 1.2f : -1.2f,
                0f,
                0f,
                _damage,
                _enemy,
                followsWorld: false,
                extentPx: RimStarExtentPx), _enemy, "beast.bells.rim-star", (uint)serial);
        }

        /// <summary>
        /// 框心随机一种模板，方向也随机。星走 <see cref="DanmakuCeremonialBeastCryStarBullet.Create"/>，不可消。
        /// 1 号是一根针，枢轴在框心。2 号是一组公转。3 号是正中一列传送带，出生时缝对准灵魂。
        /// </summary>
        private void SpawnCenter(Rect2 bounds)
        {
            var rng = new RandomNumberGenerator();
            DanmakuPatternRandom.Initialize(rng, "beast.cry.bells-layout");
            var clockwise = rng.Randf() < 0.5f;
            switch (rng.RandiRange(0, 2))
            {
                case 0:
                    SpawnCenterClock(bounds.GetCenter(), clockwise);
                    break;
                case 1:
                    SpawnCenterOrbit(bounds.GetCenter(), clockwise);
                    break;
                default:
                    SpawnCenterConveyor(bounds, upward: clockwise);
                    break;
            }
        }

        /// <summary>1 号时钟式。四颗共用一个角度，枢轴那颗半径是 0，开场会压在灵魂上，靠开场无敌飞出去。</summary>
        private void SpawnCenterClock(Vector2 pivot, bool clockwise)
        {
            var kind = clockwise
                ? DanmakuCeremonialBeastCryStarKind.ClockwiseLine
                : DanmakuCeremonialBeastCryStarKind.CounterClockwiseLine;
            var spacing = CenterClockLengthPx / Math.Max(1, ClockStarCount - 1);
            var omega = (clockwise ? -1f : 1f) * LineOmega;
            var speed = CenterPathScale(kind);
            for (var i = 0; i < ClockStarCount; i++)
            {
                SpawnStar(
                    kind,
                    pivot,
                    (i & 1) == 0 ? LineSpin : -LineSpin,
                    orbitRadius: spacing * i,
                    orbitOmega: omega,
                    orbitPhase: LinePhase,
                    pathSpeedScale: speed);
            }
        }

        /// <summary>2 号公转式。三颗在等边三角形顶点上，绕框心转。圆心是空的，灵魂出生不挨着星。</summary>
        private void SpawnCenterOrbit(Vector2 center, bool clockwise)
        {
            var omega = (clockwise ? -1f : 1f) * OrbitOmega;
            var speed = CenterPathScale(DanmakuCeremonialBeastCryStarKind.Orbit);
            for (var i = 0; i < 3; i++)
            {
                SpawnStar(
                    DanmakuCeremonialBeastCryStarKind.Orbit,
                    center,
                    i == 1 ? -LineSpin : LineSpin,
                    orbitRadius: CenterOrbitRadiusPx,
                    orbitOmega: omega,
                    orbitPhase: LinePhase + i * Mathf.Tau / 3f,
                    pathSpeedScale: speed);
            }
        }

        /// <summary>3 号传送带式。一列竖着穿过框心，相邻星的中心距沿用中带空隙，缝比魂宽。</summary>
        private void SpawnCenterConveyor(Rect2 bounds, bool upward)
        {
            var gap = DanmakuCeremonialBeastCryStarBullet.ConveyorGapPx;
            var height = bounds.Size.Y;
            if (gap < 1f || height < 1f)
                return;

            var period = Mathf.Max(gap, Mathf.Ceil(height / gap) * gap);
            var count = Mathf.Max(1, Mathf.RoundToInt(period / gap));
            var belt = (upward ? -1f : 1f) * DanmakuCeremonialBeastCryStarBullet.ConveyorSpeedPx;
            var speed = CenterPathScale(DanmakuCeremonialBeastCryStarKind.Conveyor);
            var shift = bounds.GetCenter().Y + gap * 0.5f;
            var x = bounds.GetCenter().X;
            for (var i = 0; i < count; i++)
            {
                SpawnStar(
                    DanmakuCeremonialBeastCryStarKind.Conveyor,
                    new Vector2(x, 0f),
                    (i & 1) == 0 ? 1.5f : -1.5f,
                    belt: belt,
                    loopPeriod: period,
                    loopOffset: shift + i * gap,
                    pathSpeedScale: speed);
            }
        }

        /// <summary>
        /// 和中带同一套沿轨速率，只是公转不再按半径放大补偿：框心这一组半径是写死的。
        /// 时钟和公转是 0.85 × 0.88，传送带是 1.25。
        /// </summary>
        private static float CenterPathScale(DanmakuCeremonialBeastCryStarKind kind) =>
            kind == DanmakuCeremonialBeastCryStarKind.Conveyor
                ? DanmakuCeremonialBeastCryStarBullet.ConveyorSpeedScale
                : DanmakuCeremonialBeastCryStarBullet.NonConveyorMotionScale
                    * DanmakuCeremonialBeastCryStarBullet.MidBandPaceScale;

        /// <summary>封闭框里的星不跟镜头。创建时就标成不可消。</summary>
        private void SpawnStar(
            DanmakuCeremonialBeastCryStarKind kind,
            Vector2 center,
            float spinRate,
            float orbitRadius = 0f,
            float orbitOmega = 0f,
            float orbitPhase = 0f,
            float belt = 0f,
            float loopPeriod = 0f,
            float loopOffset = 0f,
            float pathSpeedScale = 1f,
            float extentPx = DanmakuCeremonialBeastCryStarBullet.MidBandExtentPx)
        {
            _field.Spawn(DanmakuCeremonialBeastCryStarBullet.Create(
                kind,
                center,
                0f,
                0f,
                spinRate,
                0f,
                0f,
                _damage,
                _enemy,
                orbitRadius: orbitRadius,
                orbitOmega: orbitOmega,
                orbitPhase: orbitPhase,
                beltSpeedPxPerSec: belt,
                loopPeriod: loopPeriod,
                loopOffset: loopOffset,
                pathSpeedScale: pathSpeedScale,
                followsWorld: false,
                extentPx: extentPx), _enemy, "beast.bells.path-star");
        }
    }
}
