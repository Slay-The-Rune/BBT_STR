using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=128</c> <c>d=0</c> 棘刺蟾蜍吐舌。方框收成窄高竖条，蟾蜍贴在右绿边连吐四舌。
/// 直舌、斜舌、末舌刮扫收回，收回时甩落无伤口水。碰到的灵魂被拽到右壁，扯三下再挤一段伤害。
/// </summary>
internal static partial class DanmakuSpinyToadLickPattern
{
    internal const int PatternId = 128;

    internal const string SpitTypeId = "spiny_toad_spit";

    private const float TallWidth = 150f;
    private const float TallHeight = 400f;
    private const float ShrinkSeconds = 0.35f;
    private const float RestoreSeconds = 0.30f;
    private const float TrackSeconds = 0.35f;
    private const float WarnSeconds = 0.45f;
    private const float FinalWarnSeconds = 0.38f;
    private const float HoldSeconds = 0.08f;
    private const float ExtendSpeed = 1480f;
    private const float RetractSpeed = 1760f;
    private const float SweepAmplitude = 52f;
    private const float YankSeconds = 0.28f;
    private const int YankCount = 3;
    private const float PopPixels = 45f;
    private const float ReleaseInvulnSeconds = 0.55f;
    private const float SlowSeconds = 0.8f;
    private const float SlowFactor = 0.6f;
    private const float SpitGravity = 460f;
    private const int SampleCount = 18;
    private const float BodyRatio = 0.64f;
    private const float LipClearance = 81f;
    private const string LickSfx = "event:/sfx/enemy/enemy_attacks/spiny_toad/spiny_toad_lick";
    private const string AtlasPath = "res://animations/monsters/spiny_toad/spinytoad.png";

    private static readonly Vector2 StickyStretch = new(1.14f, 0.86f);
    private static readonly Vector2 CaughtStretch = new(0.82f, 1.18f);

    private static Texture2D? _spitTexture;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuArenaHost.Arena is { } arena
            ? new LickHost(arena, enemy, Math.Max(1, damagePerBullet)).RunAsync()
            : Task.CompletedTask;

    internal static void SyncSpit(Control node, DanmakuBullet data)
    {
        node.Position = data.Position + (data.HitboxSize - data.VisualSize) * 0.5f;
        node.Size = data.VisualSize;
        node.PivotOffset = data.VisualSize * 0.5f;
        var tall = data.VisualSize.Y >= data.VisualSize.X;
        var speed = data.Velocity.Length();
        if (speed > 6f)
            node.Rotation = data.Velocity.Angle() - (tall ? Mathf.Pi * 0.5f : 0f);

        var stretch = Mathf.Clamp(speed / 320f, 0f, 0.42f);
        node.Scale = tall
            ? new Vector2(1f - stretch * 0.4f, 1f + stretch)
            : new Vector2(1f + stretch, 1f - stretch * 0.4f);
        node.Modulate = new Color(0.53f, 0.95f, 1f);

        if (node.GetNodeOrNull("Sprite") is Control sprite)
        {
            sprite.Size = data.VisualSize;
            sprite.Position = Vector2.Zero;
        }
    }

    private static Texture2D SpitTexture()
    {
        if (_spitTexture != null)
            return _spitTexture;

        _spitTexture = TryLoadSpit() ?? FallbackDrop();
        return _spitTexture;
    }

    private static Texture2D? TryLoadSpit()
    {
        if (!ResourceLoader.Exists(AtlasPath))
            return null;

        var atlas = GD.Load<Texture2D>(AtlasPath);
        using var image = atlas.GetImage();
        if (image == null || image.IsEmpty())
            return null;

        // Spine 存的是逆时针旋转的 25×52 切片，未旋转的宽高会越出图集右边。
        if (image.IsCompressed() && image.Decompress() != Error.Ok)
            return null;
        using var chunk = image.GetRegion(new Rect2I(1973, 169, 25, 52));
        chunk.Rotate90(ClockDirection.Clockwise);
        return ImageTexture.CreateFromImage(chunk);
    }

    private static Texture2D FallbackDrop()
    {
        using var image = Image.CreateEmpty(22, 12, false, Image.Format.Rgba8);
        for (var x = 0; x < 22; x++)
        {
            var radius = x < 15 ? (1f + x / 3f) : 6f * Mathf.Sqrt(1f - Mathf.Pow((x - 15f) / 7f, 2f));
            var height = (int)radius;
            image.FillRect(new Rect2I(x, 6 - height, 1, 2 * height), Colors.White);
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static float SnapOut(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        var eased = 1f - Mathf.Pow(1f - t, 2.7f);
        return Mathf.Clamp(eased + Mathf.Sin(t * Mathf.Pi) * (1f - t) * 0.16f, 0f, 1.07f);
    }

    private static float SnapIn(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return 1f - Mathf.Pow(1f - t, 2.15f);
    }

    private static Vector2 SideOf(Vector2 direction)
    {
        if (direction.LengthSquared() < 0.001f)
            return Vector2.Up;

        var side = new Vector2(-direction.Y, direction.X).Normalized();
        return side;
    }

    private readonly struct LickPlan(int ordinal, bool high, bool sweepUp, int spitCount, bool diagonal, bool sweep)
    {
        internal int Ordinal { get; } = ordinal;
        internal bool High { get; } = high;
        internal bool SweepUp { get; } = sweepUp;
        internal int SpitCount { get; } = spitCount;
        internal bool Diagonal { get; } = diagonal;
        internal bool Sweep { get; } = sweep;
    }

    private sealed class Caught
    {
        internal required DanmakuSoul Soul { get; init; }
        internal required Creature Creature { get; init; }
        internal bool ReleaseMotion { get; init; }
        internal bool RestoreInput { get; init; }
    }

    private sealed class LickLook
    {
        internal Vector2 Mouth;
        internal Vector2 Lip;
        internal float Lock;
        internal float Release;
        internal readonly List<Vector2> Sticky = [];
        internal Vector2 Tip;
        internal Vector2 Far;
        internal Vector2 Bow;
        internal bool Tongue;
        internal float Travel;
        internal float WidthPulse = 1f;
        internal float WarnAlpha;
        internal bool SweepHint;
        internal bool SweepUp;
        internal float ArrowPulse = 1f;
        internal float WallFlash;
        internal float EdgeFlash;
        internal float MouthGlow;
        internal Rect2 Bounds;
    }

    private sealed class LickHost
    {
        private readonly MonsterModel _enemy;
        private readonly int _damage;
        private readonly Random _random;
        private readonly DanmakuArena _arena;
        private readonly DanmakuBulletField _field;
        private readonly LickPlan[] _plans;
        private readonly List<Caught> _caught = [];
        private readonly List<Caught> _pending = [];
        private readonly Dictionary<DanmakuSoul, float> _slows = [];
        private readonly Vector2[] _samples = new Vector2[SampleCount];
        private readonly DanmakuGrazeTarget _graze;
        private readonly LickLook _look = new();

        private ToadRig? _rig;
        private LickPresentation? _presentation;
        private int _strike;
        private Vector2 _originalSize;
        private Vector2 _originalOffset;
        private Vector2 _lockedCenter;
        private Vector2 _homeMouthGlobal;
        private bool _hasHomeMouth;
        private bool _driveRig;
        private bool _simulating;
        private int _generation;
        private int _sampleCount;
        private float _time;
        private float _toadY;
        private float _aimY;
        private float _recoil;
        private float _squeezeX = 1f;
        private float _squeezeY = 1f;
        private float _widthPulse = 1f;
        private float _edgeFlash;
        private float _wallFlash;
        private float _mouthGlow;
        private float _out;
        private float _sweep;
        private float _sweepSign = 1f;
        private bool _hot;
        private bool _showTongue;
        private bool _warning;
        private bool _sweepHint;
        private bool _grazeArmed;
        private bool _yanking;
        private Vector2 _far;
        private Vector2? _tipOverride;
        private Vector2? _arenaRest;

        internal LickHost(DanmakuArena arena, MonsterModel enemy, int damage)
        {
            _enemy = enemy;
            _damage = damage;
            var run = RunManager.Instance?.DebugOnlyGetState();
            var seed = (run?.Rng.Seed ?? 1UL)
                ^ (ulong)(run?.TotalFloor ?? 0) * 7919UL
                ^ (ulong)(enemy.CombatState?.RoundNumber ?? 0) * 104729UL
                ^ (enemy.Creature.CombatId ?? 0u) ^ 0x4C49434BUL;
            _random = new Random(unchecked((int)(seed ^ (seed >> 32))));
            _arena = arena;
            _field = _arena.BulletField;
            _plans = RollPlans();
            _graze = new DanmakuGrazeTarget { GrazePoints = 3f, GetHitbox = TongueGrazeBox };
        }

        internal async Task RunAsync()
        {
            if (DanmakuArenaHost.Arena == null || !GodotObject.IsInstanceValid(_arena.Node))
                return;

            try
            {
                _field.BeginSimulation(_enemy, _arena.LocalSoul);
                _simulating = true;
                _generation = _field.SimulationGeneration;
                _field.RegisterGrazeTarget(_graze);
                _originalSize = _arena.OuterSize;
                _originalOffset = _arena.LayoutOffset;
                _lockedCenter = _arena.Node.Position + _arena.OuterSize * 0.5f;
                _rig = ToadRig.TryCreate(_enemy, _arena.Interior);
                _presentation = new LickPresentation(_arena.Interior, _look);
                if (_rig?.ReadMouthGlobal() is { } home)
                {
                    _homeMouthGlobal = home;
                    _hasHomeMouth = true;
                }

                _rig?.PlayIdle();
                if (Alive())
                {
                    await DanmakuFrameWait.NextClampedDeltaAsync();
                    if (Alive() && _rig?.ReadMouthGlobal() is { } settled)
                    {
                        _homeMouthGlobal = settled;
                        _hasHomeMouth = true;
                    }

                    _rig?.PlayIdle();
                }

                await EntranceAsync();
                if (Alive())
                {
                    _driveRig = true;
                    var centerY = _arena.BulletCoordinateBounds.GetCenter().Y;
                    _toadY = centerY;
                    _aimY = centerY;
                }

                for (_strike = 0; _strike < _plans.Length && Alive(); _strike++)
                    await LickAsync(_plans[_strike]);

                if (Alive())
                    await ExitAsync();
                if (Alive())
                    await TailAsync();
            }
            finally
            {
                Cleanup();
            }
        }

        private LickPlan[] RollPlans()
        {
            var plans = new LickPlan[4];
            for (var i = 0; i < plans.Length; i++)
            {
                plans[i] = new LickPlan(
                    _random.Next(8),
                    _random.Next(2) == 0,
                    _random.Next(2) == 0,
                    2 + _random.Next(2),
                    diagonal: i == 2,
                    sweep: i == 3);
            }

            return plans;
        }

        private async Task EntranceAsync()
        {
            var home = _homeMouthGlobal;
            await Play(ShrinkSeconds, (t, _) =>
            {
                var k = Smooth(t);
                ApplyOuter(_originalSize.Lerp(new Vector2(TallWidth, TallHeight), k), exact: false);
                if (_rig == null)
                    return;

                var bounds = _arena.BulletCoordinateBounds;
                var edge = FieldToGlobal(new Vector2(bounds.End.X + LipClearance, bounds.GetCenter().Y));
                if (edge == null)
                    return;

                var goal = _hasHomeMouth ? home.Lerp(edge.Value, k) : edge.Value;
                _rig.SetSqueeze(1f, 1f, k);
                _rig.PlaceMouthGlobal(goal);
            });
        }

        private async Task ExitAsync()
        {
            _driveRig = false;
            _showTongue = false;
            _hot = false;
            _warning = false;
            ReleaseArenaShake();
            var from = _arena.OuterSize;
            await Play(RestoreSeconds, (t, _) =>
            {
                var k = Smooth(t);
                _recoil = Mathf.Lerp(_recoil, 0f, k);
                _squeezeX = Mathf.Lerp(_squeezeX, 1f, k);
                _squeezeY = Mathf.Lerp(_squeezeY, 1f, k);
                if (t >= 1f)
                    ApplyOuter(_originalSize, exact: true);
                else
                    ApplyOuter(from.Lerp(_originalSize, k), exact: false);

                if (_rig == null || !_hasHomeMouth)
                    return;

                var bounds = _arena.BulletCoordinateBounds;
                var edge = FieldToGlobal(new Vector2(bounds.End.X + LipClearance, _toadY));
                if (edge == null)
                    return;

                _rig.SetSqueeze(_squeezeX, _squeezeY, 1f - k);
                _rig.PlaceMouthGlobal(edge.Value.Lerp(_homeMouthGlobal, k));
            });
            _rig?.Dispose();
            _rig = null;
        }

        private async Task TailAsync()
        {
            var elapsed = 0f;
            while (elapsed < 0.75f && Alive() && SpitAlive())
            {
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive())
                    return;

                elapsed += dt;
                TickWorld(dt);
                Present();
            }
        }

        private async Task LickAsync(LickPlan plan)
        {
            _caught.Clear();
            _pending.Clear();
            _showTongue = false;
            _hot = false;
            _out = 0f;
            _sweep = 0f;
            _tipOverride = null;
            _yanking = false;
            _sweepSign = plan.SweepUp ? 1f : -1f;
            await TrackAsync(plan);
            if (!Alive())
                return;

            await WarnAsync(plan);
            if (!Alive())
                return;

            SfxCmd.Play(LickSfx);
            _showTongue = true;
            _hot = true;
            _warning = false;
            _mouthGlow = 1f;
            var length = Mathf.Max(1f, _far.DistanceTo(MouthField()));
            var extendSeconds = Mathf.Clamp(length / ExtendSpeed, 0.08f, 0.2f);
            var impacted = false;
            await Play(extendSeconds, (t, _) =>
            {
                _rig?.PoseLick(Mathf.Lerp(0.34f, 0.48f, t));
                _out = SnapOut(t);
                _recoil = Mathf.Lerp(16f, -8f, Mathf.Clamp(t * 3.2f, 0f, 1f));
                var lunge = Mathf.Sin(Mathf.Clamp(t, 0f, 1f) * Mathf.Pi);
                _squeezeX = Mathf.Lerp(1.12f, 0.9f, lunge);
                _squeezeY = Mathf.Lerp(0.88f, 1.12f, lunge);
                if (!impacted && t >= 0.9f)
                {
                    impacted = true;
                    _edgeFlash = 1f;
                    _widthPulse = 1.32f;
                    NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
                }
            });
            if (!Alive())
                return;

            _out = 1f;
            _recoil = 0f;
            _squeezeX = 1f;
            _squeezeY = 1f;
            await Play(HoldSeconds, (t, _) => _rig?.PoseLick(Mathf.Lerp(0.48f, 0.58f, t)));
            if (!Alive())
                return;

            var retractSeconds = plan.Sweep ? 0.18f : Mathf.Clamp(length / RetractSpeed, 0.11f, 0.18f);
            var spitMarks = plan.SpitCount >= 3 ? new[] { 0.24f, 0.5f, 0.76f } : new[] { 0.36f, 0.68f };
            var spitFired = new bool[spitMarks.Length];
            var previous = 0f;
            await Play(retractSeconds, (t, _) =>
            {
                _rig?.PoseLick(Mathf.Lerp(0.58f, 0.72f, t));
                var u = plan.Sweep ? Smooth(t) : SnapIn(t);
                _out = 1f - u;
                _sweep = plan.Sweep ? Mathf.Sin(u * Mathf.Pi) : 0f;
                _recoil = 4f * u;
                for (var i = 0; i < spitMarks.Length; i++)
                {
                    if (spitFired[i] || previous >= spitMarks[i] || u < spitMarks[i])
                        continue;

                    spitFired[i] = true;
                    var tip = ReturnTip(spitMarks[i], plan.Sweep);
                    var side = SideOf(tip - MouthField());
                    var flip = i % 2 == 0 ? 1f : -1f;
                    SpawnSpit(tip + side * flip * 9f + Vector2.Down * 8f);
                }

                previous = u;
            });
            _showTongue = false;
            _hot = false;
            _out = 0f;
            _sweep = 0f;
            if (!Alive())
                return;

            if (_caught.Count > 0)
            {
                await YankAsync();
                if (Alive())
                    await Play(0.12f, Recover);
            }
            else
            {
                await Play(0.18f, Recover);
            }

            _rig?.PlayIdle();
        }

        private void Recover(float t, float dt)
        {
            _rig?.PoseLick(Mathf.Lerp(0.76f, 1.06f, t));
            _recoil = -9f * Mathf.Sin(t * Mathf.Pi);
            _squeezeX = 1f - 0.08f * Mathf.Sin(t * Mathf.Pi);
            _squeezeY = 1f + 0.08f * Mathf.Sin(t * Mathf.Pi);
        }

        private async Task TrackAsync(LickPlan plan)
        {
            _warning = false;
            _sweepHint = false;
            await Play(TrackSeconds, (t, _) =>
            {
                _aimY = DesiredY(plan, lockIn: t >= 1f);
                var wind = Mathf.Clamp((t - 0.72f) / 0.28f, 0f, 1f);
                _recoil = 10f * wind;
                _squeezeX = Mathf.Lerp(1f, 1.08f, wind);
                _squeezeY = Mathf.Lerp(1f, 0.92f, wind);
            });
            if (!Alive())
                return;

            var bounds = _arena.BulletCoordinateBounds;
            var target = await DanmakuTunnelerAimSync.LockAsync(_enemy, bounds, FarPoint(plan), PatternId, _strike);
            _far = target;
            DiagonalEnds(plan.High, bounds, out var mouthY, out _);
            _toadY = _aimY = plan.Diagonal ? mouthY : target.Y;
            if (plan.Sweep)
            {
                // 靠近上下边时将末舌向框内刮，预警箭头和回扫弧线始终能看全。
                if (_aimY < bounds.Position.Y + SweepAmplitude + 30f)
                    _sweepSign = -1f;
                else if (_aimY > bounds.End.Y - SweepAmplitude - 30f)
                    _sweepSign = 1f;
            }
        }

        private async Task WarnAsync(LickPlan plan)
        {
            _rig?.PlayLick();
            _warning = true;
            _sweepHint = plan.Sweep;
            DanmakuCombatSounds.PlayAlert();
            var seconds = plan.Sweep ? FinalWarnSeconds : WarnSeconds;
            await Play(seconds, (t, _) =>
            {
                _look.Lock = t;
                _rig?.PoseLick(0.34f * t);
                var pulse = 0.55f + 0.45f * Mathf.Sin(_time * 28f);
                _mouthGlow = 0.35f + 0.65f * pulse;
                _recoil = 12f + 6f * pulse;
                var wind = Smooth(Mathf.Clamp(t / 0.35f, 0f, 1f));
                _squeezeX = Mathf.Lerp(1.04f, 1.16f, wind);
                _squeezeY = Mathf.Lerp(0.96f, 0.84f, wind);
            });
        }

        private async Task YankAsync()
        {
            _yanking = true;
            _showTongue = true;
            _hot = false;
            _warning = false;
            for (var yank = 0; yank < YankCount && Alive() && _caught.Count > 0; yank++)
            {
                await Play(YankSeconds * 0.5f, (t, _) => PoseYank(Smooth(t)));
                if (!Alive() || _caught.Count == 0)
                    break;

                PoseYank(1f);
                var last = yank == YankCount - 1;
                NGame.Instance?.ScreenShake(last ? ShakeStrength.Medium : ShakeStrength.Weak, ShakeDuration.Short);
                if (last)
                {
                    NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
                    await SqueezeAsync();
                }

                if (!Alive())
                    break;

                await Play(YankSeconds * 0.5f, (t, _) => PoseYank(1f - Smooth(t)));
            }

            _tipOverride = null;
            _showTongue = false;
            _yanking = false;
            _recoil = 0f;
            _squeezeX = 1f;
            _squeezeY = 1f;
            _wallFlash = 0f;
            ReleaseArenaShake();
            _look.Release = 1f;
            ReleaseAll(pop: true);
        }

        private void PoseYank(float peak)
        {
            peak = Mathf.Clamp(peak, 0f, 1f);
            _rig?.PoseLick(0.73f - 0.11f * peak);
            _wallFlash = peak;
            _recoil = 6f + 26f * peak;
            _squeezeX = Mathf.Lerp(1.02f, 1.16f, peak);
            _squeezeY = Mathf.Lerp(0.98f, 0.84f, peak);
            _widthPulse = 1.05f + 0.5f * peak;
            _tipOverride = YankTip(peak);
            _showTongue = true;
            PlaceYanked(peak);
        }

        private async Task SqueezeAsync()
        {
            foreach (var caught in _caught.ToArray())
            {
                if (caught.Creature.IsDead || !GodotObject.IsInstanceValid(caught.Soul.Node))
                {
                    FreeMotion(caught);
                    _caught.Remove(caught);
                    continue;
                }

                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive() || caught.Creature.IsDead || !GodotObject.IsInstanceValid(caught.Soul.Node))
                {
                    FreeMotion(caught);
                    _caught.Remove(caught);
                    continue;
                }

                await DanmakuBulletResolveAction.ResolveContactAsync(
                    caught.Creature, _enemy, _damage, "spiny.lick.squeeze", (uint)_strike, ignoreInvulnerability: true);
                if (caught.Creature.IsDead)
                {
                    FreeMotion(caught);
                    _caught.Remove(caught);
                }
            }
        }

        private async Task ResolveCatchesAsync()
        {
            if (_pending.Count == 0)
                return;

            var batch = _pending.ToArray();
            _pending.Clear();
            NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short);
            foreach (var caught in batch)
            {
                if (caught.Creature.IsDead || !GodotObject.IsInstanceValid(caught.Soul.Node))
                {
                    Drop(caught);
                    continue;
                }

                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive() || caught.Creature.IsDead || !GodotObject.IsInstanceValid(caught.Soul.Node))
                {
                    Drop(caught);
                    continue;
                }

                await DanmakuBulletResolveAction.ResolveContactAsync(
                    caught.Creature, _enemy, _damage, "spiny.lick.catch", (uint)_strike);
                if (caught.Creature.IsDead)
                    Drop(caught);
            }
        }

        private void SenseTongue()
        {
            if (!_hot || _sampleCount < 2)
                return;

            foreach (var soul in Living())
            {
                if (_caught.Exists(caught => ReferenceEquals(caught.Soul, soul)))
                    continue;

                var creature = CreatureOf(soul);
                if (creature == null || DanmakuInvulnerability.IsInvulnerable(creature))
                    continue;

                var box = soul.GetHitbox();
                if (!TongueHits(box))
                    continue;

                var owned = !soul.ScriptedMotion;
                var restoreInput = false;
                soul.ScriptedMotion = true;
                if (owned && soul.IsBoundToLocalPlayer())
                {
                    soul.SetInputEnabled(false);
                    restoreInput = true;
                }

                soul.SetScriptedStretch(CaughtStretch);
                var caught = new Caught
                {
                    Soul = soul,
                    Creature = creature,
                    ReleaseMotion = owned,
                    RestoreInput = restoreInput,
                };
                _caught.Add(caught);
                _pending.Add(caught);
            }
        }

        private bool TongueHits(Rect2 box)
        {
            for (var i = 0; i < _sampleCount - 1; i++)
            {
                var t = i / (float)(_sampleCount - 1);
                var thick = Mathf.Lerp(22f, 13f, t);
                var a = _samples[i];
                var b = _samples[i + 1];
                if (DanmakuGreenSoulGameplay.ShieldCovers(SegmentAabb(a, b, thick + 6f)))
                    continue;

                if (SegmentHits(a, b, thick, box))
                    return true;
            }

            return false;
        }

        private void StickToTip()
        {
            if (_caught.Count == 0)
                return;

            var tip = CurrentTip();
            var direction = tip - MouthField();
            var side = SideOf(direction);
            var count = _caught.Count;
            for (var i = 0; i < count; i++)
            {
                var caught = _caught[i];
                if (caught.Creature.IsDead || !GodotObject.IsInstanceValid(caught.Soul.Node))
                    continue;

                var spread = (i - (count - 1) * 0.5f) * 9f;
                MoveSoul(caught.Soul, tip + side * spread);
                ClampSoul(caught.Soul);
                caught.Soul.SetScriptedStretch(CaughtStretch);
            }
        }

        private void PlaceYanked(float peak)
        {
            var bounds = _arena.BulletCoordinateBounds;
            var count = _caught.Count;
            for (var i = 0; i < count; i++)
            {
                var caught = _caught[i];
                if (caught.Creature.IsDead || !GodotObject.IsInstanceValid(caught.Soul.Node))
                    continue;

                var half = caught.Soul.GetHitbox().Size * 0.5f;
                var spread = (i - (count - 1) * 0.5f) * 6f;
                var y = Mathf.Clamp(_toadY + spread, bounds.Position.Y + half.Y, bounds.End.Y - half.Y);
                var x = bounds.End.X - half.X;
                var jitter = peak * new Vector2(
                    Mathf.Sin(_time * 72f + i * 1.7f) * 2.4f,
                    Mathf.Cos(_time * 86f + i) * 1.3f);
                MoveSoul(caught.Soul, new Vector2(x, y) + jitter);
                ClampSoul(caught.Soul);
                var flat = Mathf.Lerp(0.86f, 0.5f, peak);
                var tall = Mathf.Lerp(1.08f, 1.46f, peak);
                var wobble = 1f + Mathf.Sin(_time * 64f + i) * 0.05f * peak;
                caught.Soul.SetScriptedStretch(new Vector2(flat * wobble, tall / wobble));
            }
        }

        private Vector2 YankTip(float peak)
        {
            var bounds = _arena.BulletCoordinateBounds;
            var slack = Mathf.Lerp(34f, 8f, peak);
            return new Vector2(bounds.End.X - slack, _toadY);
        }

        private async Task Play(float seconds, Action<float, float> step)
        {
            step(0f, 0f);
            Present();
            SenseTongue();
            if (_hot)
                StickToTip();
            if (_pending.Count > 0)
                await ResolveCatchesAsync();

            var elapsed = 0f;
            while (elapsed < seconds)
            {
                if (!Alive())
                    return;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Alive())
                    return;

                elapsed += dt;
                TickWorld(dt);
                step(Mathf.Min(1f, elapsed / seconds), dt);
                Present();
                SenseTongue();
                if (_hot)
                    StickToTip();
                if (_pending.Count > 0)
                    await ResolveCatchesAsync();
            }
        }

        private void TickWorld(float dt)
        {
            _time += dt;
            _look.Release = Mathf.Max(0f, _look.Release - dt * 5f);
            var blend = 1f - Mathf.Exp(-14f * dt);
            _toadY = Mathf.Lerp(_toadY, _aimY, blend);
            _widthPulse = Mathf.Lerp(_widthPulse, 1f, 1f - Mathf.Exp(-9f * dt));
            _edgeFlash = Mathf.Max(0f, _edgeFlash - dt * 7f);
            _wallFlash = Mathf.Max(0f, _wallFlash - dt * 8f);
            _mouthGlow = Mathf.Max(0f, _mouthGlow - dt * 3.5f);
            TickSlows(dt);
            TouchSpit();
        }

        private void Present()
        {
            var bounds = _arena.BulletCoordinateBounds;
            if (_driveRig && _rig != null)
            {
                _rig.SetSqueeze(_squeezeX, _squeezeY);
                _rig.SetGlow(_mouthGlow);
                _rig.PlaceMouth(new Vector2(bounds.End.X + LipClearance + _recoil, _toadY));
            }

            var mouth = MouthField();
            var tip = _tipOverride ?? CurrentTip();
            var bow = Vector2.Zero;
            if (_tipOverride == null && _showTongue && Mathf.Abs(_sweep) > 0.001f)
            {
                var side = SideOf(_far - mouth);
                if (_sweepSign < 0f)
                    side = -side;
                bow = side * SweepAmplitude * _sweep * 0.55f;
            }
            else if (_yanking)
            {
                bow = new Vector2(0f, Mathf.Sin(_time * 54f) * 4f * _wallFlash);
            }

            if (_showTongue && mouth.DistanceSquaredTo(tip) > 4f)
            {
                Sample(mouth, tip, bow, _samples);
                _sampleCount = _samples.Length;
            }
            else
            {
                _sampleCount = 0;
            }

            _look.Mouth = mouth;
            _look.Lip = new Vector2(bounds.End.X + LipClearance + _recoil, _toadY);
            _look.Sticky.Clear();
            foreach (var soul in _slows.Keys)
                if (GodotObject.IsInstanceValid(soul.Node) && !soul.ScriptedMotion)
                    _look.Sticky.Add(soul.GetHitbox().GetCenter());
            _look.Tip = tip;
            _look.Far = _far;
            _look.Bow = bow;
            _look.Tongue = _showTongue && _sampleCount > 1;
            _look.WidthPulse = _widthPulse;
            _look.WarnAlpha = _warning ? 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(_time * 22f)) : 0f;
            _look.SweepHint = _warning && _sweepHint;
            _look.SweepUp = _sweepSign > 0f;
            _look.ArrowPulse = 0.88f + 0.2f * Mathf.Sin(_time * 16f);
            _look.WallFlash = _wallFlash;
            _look.EdgeFlash = _edgeFlash;
            _look.MouthGlow = _mouthGlow;
            _look.Bounds = bounds;
            _look.Travel = _time;
            if (_hot && !_grazeArmed)
            {
                _graze.HasEnteredGrazeMask = false;
                _grazeArmed = true;
            }

            if (!_hot)
                _grazeArmed = false;

            if (_yanking)
                ShakeArena(3.4f * _wallFlash);

            _presentation?.Redraw();
        }

        private Vector2 MouthField()
        {
            var bounds = _arena.BulletCoordinateBounds;
            return new Vector2(bounds.End.X - 1f, _toadY);
        }

        private Vector2 ReturnTip(float progress, bool sweep) =>
            _far.Lerp(MouthField(), progress) + (sweep
                ? Vector2.Up * (_sweepSign * SweepAmplitude * Mathf.Sin(progress * Mathf.Pi))
                : Vector2.Zero);

        private Vector2 CurrentTip()
        {
            if (_tipOverride is { } over)
                return over;

            var mouth = MouthField();
            var along = Mathf.Clamp(_out, 0f, 1.06f);
            var tip = mouth.Lerp(_far, along);
            if (Mathf.Abs(_sweep) < 0.001f)
                return tip;

            var side = SideOf(_far - mouth);
            if (_sweepSign < 0f)
                side = -side;
            return tip + side * SweepAmplitude * _sweep;
        }

        private float DesiredY(LickPlan plan, bool lockIn)
        {
            var bounds = _arena.BulletCoordinateBounds;
            if (plan.Diagonal)
            {
                DiagonalEnds(plan.High, bounds, out var mouthY, out _);
                return mouthY;
            }

            var soul = SoulByOrdinal(plan.Ordinal);
            var y = soul != null && GodotObject.IsInstanceValid(soul.Node)
                ? soul.GetHitbox().GetCenter().Y
                : bounds.GetCenter().Y;
            y = Mathf.Clamp(y, bounds.Position.Y + 18f, bounds.End.Y - 18f);
            if (!lockIn)
                return y;

            _aimY = y;
            return y;
        }

        private Vector2 FarPoint(LickPlan plan)
        {
            var bounds = _arena.BulletCoordinateBounds;
            var left = bounds.Position.X + 1f;
            if (!plan.Diagonal)
                return new Vector2(left, Mathf.Clamp(_aimY, bounds.Position.Y + 18f, bounds.End.Y - 18f));

            DiagonalEnds(plan.High, bounds, out _, out var farY);
            return new Vector2(left, farY);
        }

        private static void DiagonalEnds(bool highOnScreen, Rect2 bounds, out float mouthY, out float farY)
        {
            var top = bounds.Position.Y + bounds.Size.Y * 0.16f;
            var bottom = bounds.End.Y - bounds.Size.Y * 0.16f;
            mouthY = highOnScreen ? top : bottom;
            farY = highOnScreen ? bottom : top;
        }

        private DanmakuSoul? SoulByOrdinal(int ordinal)
        {
            var living = Living();
            return living.Count == 0 ? null : living[ordinal % living.Count];
        }

        private List<DanmakuSoul> Living()
        {
            var list = new List<DanmakuSoul>();
            foreach (var soul in _arena.Souls)
            {
                if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                    continue;

                if (CreatureOf(soul) is not { IsDead: false })
                    continue;

                list.Add(soul);
            }

            list.Sort((a, b) => (a.BoundPlayerNetId ?? ulong.MaxValue).CompareTo(b.BoundPlayerNetId ?? ulong.MaxValue));
            return list;
        }

        private void SpawnSpit(Vector2 at)
        {
            var texture = SpitTexture();
            var size = new Vector2(22f, 12f);
            var hit = new Vector2(12f, 12f);
            var vx = Mathf.Lerp(-80f, 80f, (float)_random.NextDouble());
            var vy = Mathf.Lerp(-36f, 80f, (float)_random.NextDouble());
            _field.Spawn(new DanmakuBullet
            {
                TypeId = SpitTypeId,
                Position = at - hit * 0.5f,
                Velocity = new Vector2(vx, vy),
                Acceleration = new Vector2(0f, SpitGravity),
                CullMargin = 48f,
                VisualSize = size,
                HitboxSize = hit,
                TexturePath = string.Empty,
                TextureOverride = texture,
                Damage = 0,
                GrazePoints = 1f,
                Indestructible = false,
            }, _enemy, "spiny.lick.spit");
        }

        private void TouchSpit()
        {
            _field.ForEachUnconsumed(bullet =>
            {
                if (bullet.TypeId != SpitTypeId || bullet.Consumed)
                    return;

                var hit = bullet.GetHitbox();
                foreach (var soul in Living())
                {
                    if (!hit.Intersects(soul.GetHitbox(), includeBorders: true))
                        continue;

                    bullet.Consumed = true;
                    DanmakuCombatSounds.PlaySlimeSplat(0.35f, 1.45f);
                    ApplySlow(soul);
                    break;
                }
            });
        }

        private void ApplySlow(DanmakuSoul soul)
        {
            if (_slows.ContainsKey(soul))
            {
                _slows[soul] = SlowSeconds;
                return;
            }

            soul.ApplyStackedSpeedMultiplier(SlowFactor);
            _slows[soul] = SlowSeconds;
            if (!_caught.Exists(caught => ReferenceEquals(caught.Soul, soul)))
                soul.SetScriptedStretch(StickyStretch);
        }

        private void TickSlows(float dt)
        {
            if (_slows.Count == 0)
                return;

            var expired = new List<DanmakuSoul>();
            foreach (var pair in _slows)
            {
                var left = pair.Value - dt;
                if (left > 0f)
                {
                    _slows[pair.Key] = left;
                    continue;
                }

                expired.Add(pair.Key);
            }

            foreach (var soul in expired)
            {
                _slows.Remove(soul);
                if (!GodotObject.IsInstanceValid(soul.Node))
                    continue;

                soul.ApplyStackedSpeedMultiplier(1f / SlowFactor);
                if (!_caught.Exists(caught => ReferenceEquals(caught.Soul, soul)))
                    soul.ClearScriptedStretch();
            }
        }

        private bool SpitAlive() => _field.AnyUnconsumed(bullet => bullet.TypeId == SpitTypeId);

        private void ReleaseAll(bool pop)
        {
            foreach (var caught in _caught)
                ReleaseOne(caught, pop);
            _caught.Clear();
            _pending.Clear();
        }

        private void ReleaseOne(Caught caught, bool pop)
        {
            if (!GodotObject.IsInstanceValid(caught.Soul.Node))
                return;

            if (pop && !caught.Creature.IsDead)
            {
                MoveSoul(caught.Soul, caught.Soul.GetHitbox().GetCenter() + Vector2.Left * PopPixels);
                ClampSoul(caught.Soul);
            }

            FreeMotion(caught);
            if (caught.Creature.IsDead || caught.Soul.BoundPlayerNetId is not ulong netId)
                return;

            DanmakuInvulnerability.GrantForSeconds(netId, ReleaseInvulnSeconds);
            if (_slows.ContainsKey(caught.Soul))
                caught.Soul.SetScriptedStretch(StickyStretch);
        }

        private void Drop(Caught caught)
        {
            FreeMotion(caught);
            _caught.Remove(caught);
        }

        private static void FreeMotion(Caught caught)
        {
            if (!GodotObject.IsInstanceValid(caught.Soul.Node))
                return;

            if (caught.ReleaseMotion)
                caught.Soul.ScriptedMotion = false;
            if (caught.RestoreInput)
                caught.Soul.SetInputEnabled(true);
            caught.Soul.ClearScriptedStretch();
        }

        private void MoveSoul(DanmakuSoul soul, Vector2 center)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                return;

            var current = soul.GetHitbox().GetCenter();
            soul.ShiftPlayableBy(center - current);
        }

        private void ClampSoul(DanmakuSoul soul)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                return;

            var bounds = _arena.BulletCoordinateBounds;
            var rect = soul.GetHitbox();
            var half = rect.Size * 0.5f;
            var min = bounds.Position + half;
            var max = bounds.End - half;
            if (min.X > max.X)
            {
                var mid = (bounds.Position.X + bounds.End.X) * 0.5f;
                min.X = max.X = mid;
            }

            if (min.Y > max.Y)
            {
                var mid = (bounds.Position.Y + bounds.End.Y) * 0.5f;
                min.Y = max.Y = mid;
            }

            var center = rect.GetCenter();
            var clamped = new Vector2(Mathf.Clamp(center.X, min.X, max.X), Mathf.Clamp(center.Y, min.Y, max.Y));
            MoveSoul(soul, clamped);
        }

        private void ApplyOuter(Vector2 size, bool exact)
        {
            if (!GodotObject.IsInstanceValid(_arena.Node) || !GodotObject.IsInstanceValid(_arena.Interior))
                return;

            _arena.SetOuterSizeAroundCenter(size, _lockedCenter);
            if (exact)
                _arena.ApplyLayoutOffset(_originalOffset);
        }

        private void ShakeArena(float amplitude)
        {
            if (!GodotObject.IsInstanceValid(_arena.Node) || amplitude < 0.05f)
                return;

            _arenaRest ??= _arena.Node.Position;
            var kick = Mathf.Sin(_time * 82f) * amplitude;
            _arena.Node.Position = _arenaRest.Value + new Vector2(kick, kick * 0.22f);
        }

        private void ReleaseArenaShake()
        {
            if (_arenaRest is { } rest && GodotObject.IsInstanceValid(_arena.Node))
                _arena.Node.Position = rest;
            _arenaRest = null;
        }

        private Rect2 TongueGrazeBox()
        {
            if (!_hot || _sampleCount < 2 || _arena.LocalSoul is not { } soul || !GodotObject.IsInstanceValid(soul.Node))
                return new Rect2(-8000f, -8000f, 1f, 1f);

            var point = soul.GetHitbox().GetCenter();
            var closest = ClosestOnTongue(point);
            const float size = 26f;
            return new Rect2(closest - Vector2.One * (size * 0.5f), Vector2.One * size);
        }

        private Vector2 ClosestOnTongue(Vector2 point)
        {
            var best = _samples[0];
            var bestDistance = float.MaxValue;
            for (var i = 0; i < _sampleCount - 1; i++)
            {
                var candidate = Closest(_samples[i], _samples[i + 1], point);
                var distance = candidate.DistanceSquaredTo(point);
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                best = candidate;
            }

            return best;
        }

        private void Cleanup()
        {
            _hot = false;
            _showTongue = false;
            _driveRig = false;
            ReleaseArenaShake();
            ReleaseAll(pop: false);
            foreach (var pair in _slows)
            {
                if (!GodotObject.IsInstanceValid(pair.Key.Node))
                    continue;

                pair.Key.ApplyStackedSpeedMultiplier(1f / SlowFactor);
                pair.Key.ClearScriptedStretch();
            }

            _slows.Clear();
            if (_simulating && _field.SimulationGeneration == _generation && DanmakuArenaHost.IsAttachedArena(_arena)
                && (!_arena.OuterSize.IsEqualApprox(_originalSize) || _arena.LayoutOffset != _originalOffset))
            {
                try
                {
                    ApplyOuter(_originalSize, exact: true);
                }
                catch (Exception ex)
                {
                    GD.PrintErr($"[SpinyLick] frame restore failed: {ex.Message}");
                }
            }

            _rig?.Dispose();
            _rig = null;
            _presentation?.Dispose();
            _presentation = null;
            if (_simulating && _field.SimulationGeneration == _generation)
            {
                _field.UnregisterGrazeTarget(_graze);
                _field.RemoveByTypeId(SpitTypeId);
                _field.EndSimulation();
            }
        }

        private bool Alive() =>
            _enemy.Creature.IsAlive && DanmakuArenaHost.IsCurrentArena(_arena) && _field.IsSimulationLive(_generation)
            && _enemy.CombatState?.Players.Any(player => player.Creature.IsAlive) == true;

        private static Creature? CreatureOf(DanmakuSoul soul)
        {
            if (soul.BoundPlayerNetId is not ulong netId)
                return null;

            var players = CombatManager.Instance?.DebugOnlyGetState()?.Players;
            return players?.FirstOrDefault(player => player.NetId == netId)?.Creature;
        }

        private static Vector2? FieldToGlobal(Vector2 field) =>
            DanmakuCoordBridge.TryBulletFieldToGlobal(field);

        private static void Sample(Vector2 mouth, Vector2 tip, Vector2 bow, Vector2[] into)
        {
            var control = (mouth + tip) * 0.5f + bow;
            var last = into.Length - 1;
            for (var i = 0; i < into.Length; i++)
            {
                var t = i / (float)last;
                var u = 1f - t;
                into[i] = u * u * mouth + 2f * u * t * control + t * t * tip;
            }
        }

        private static Vector2 Closest(Vector2 a, Vector2 b, Vector2 point)
        {
            var delta = b - a;
            var length = delta.LengthSquared();
            if (length < 0.001f)
                return a;

            var t = Mathf.Clamp((point - a).Dot(delta) / length, 0f, 1f);
            return a + delta * t;
        }

        private static Rect2 SegmentAabb(Vector2 a, Vector2 b, float thickness)
        {
            var delta = b - a;
            var length = Mathf.Max(delta.Length(), 0.4f);
            var center = (a + b) * 0.5f;
            var angle = Mathf.Atan2(delta.Y, delta.X);
            return DanmakuRotatedHitbox.GetEnclosingAabb(center, new Vector2(length, thickness), angle);
        }

        private static bool SegmentHits(Vector2 a, Vector2 b, float thickness, Rect2 target)
        {
            var delta = b - a;
            var length = delta.Length();
            if (length < 0.4f)
                return new Rect2(a - Vector2.One * thickness * 0.5f, Vector2.One * thickness).Intersects(target);

            var center = (a + b) * 0.5f;
            var angle = Mathf.Atan2(delta.Y, delta.X);
            return DanmakuRotatedHitbox.IntersectsAabb(center, new Vector2(length, thickness), angle, target);
        }
    }

    private sealed class ToadRig : IDisposable
    {
        private readonly Callable _suppress;
        private readonly Callable _align;
        private readonly List<MegaSlot> _hiddenSlots = [];
        private Vector2? _goal;
        private float _lipDrop;
        private MegaTrackEntry? _lick;

        private readonly Node2D _original;
        private readonly Node2D _actor;
        private readonly MegaSprite _spine;
        private readonly bool _wasVisible;
        private readonly Vector2 _baseScale;
        private bool _stashed;
        private string _animation = string.Empty;
        private bool _logged;

        private ToadRig(Node2D original, Node2D actor, MegaSprite spine, bool wasVisible)
        {
            _original = original;
            _actor = actor;
            _spine = spine;
            _wasVisible = wasVisible;
            _baseScale = actor.Scale;
            using var skeleton = spine.GetSkeleton();
            foreach (var name in new[] { "toungue", "toungue_long", "spit", "spit2", "shadow" })
                if (skeleton?.FindSlot(name) is { } slot)
                    _hiddenSlots.Add(slot);

            // 动画时间轴会逐帧重挂原版舌头。只关掉这几个附件，不缩放参与 IK 的骨骼。
            _suppress = Callable.From<GodotObject>(_ =>
            {
                foreach (var slot in _hiddenSlots)
                    slot.BoundObject.Call("set_color", Colors.Transparent).Dispose();
            });
            _align = Callable.From<GodotObject>(_ => Align());
            spine.ConnectBeforeWorldTransformsChange(_suppress);
            spine.ConnectWorldTransformsChanged(_align);
        }

        internal static ToadRig? TryCreate(MonsterModel enemy, Control parent)
        {
            var body = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody();
            if (body == null || !GodotObject.IsInstanceValid(body) || !parent.IsInsideTree()
                || !body.IsClass(MegaSprite.spineClassName)
                || enemy is not MegaCrit.Sts2.Core.Models.Monsters.SpinyToad)
                return null;

            Node2D? actor = null;
            var wasVisible = body.Visible;
            try
            {
                if (ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D copy)
                    return null;

                actor = copy;
                actor.Name = "SpinyToadLickBody";
                actor.Visible = false;
                parent.AddChild(actor);
                using var resource = body.Call("get_skeleton_data_res");
                actor.Call("set_skeleton_data_res", resource).Dispose();
                var relative = parent.GetGlobalTransformWithCanvas().AffineInverse() * body.GetGlobalTransformWithCanvas();
                actor.Position = relative.Origin;
                actor.Rotation = relative.Rotation;
                actor.Scale = relative.Scale;
                actor.ZIndex = 0;
                actor.ZAsRelative = true;
                actor.Visible = true;
                body.Visible = false;
                var spine = new MegaSprite(actor);
                return new ToadRig(body, actor, spine, wasVisible) { _stashed = true };
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[SpinyLick] toad visual failed: {ex.Message}");
                if (GodotObject.IsInstanceValid(body))
                    body.Visible = wasVisible;
                if (actor != null && GodotObject.IsInstanceValid(actor))
                    actor.QueueFree();
                return null;
            }
        }

        // mouth 是位于原点的控制器。lower_lip 跟随下颌，开口时向上补到两排牙齿之间。
        internal Vector2? ReadMouthGlobal()
        {
            if (!GodotObject.IsInstanceValid(_actor))
                return null;
            var lip = _spine.GetGlobalBoneTransform("lower_lip")?.Origin
                ?? _actor.ToGlobal(new Vector2(-495f, -717f));
            return lip - Vector2.Down * _lipDrop;
        }

        private void Align()
        {
            if (_goal is { } target && ReadMouthGlobal() is { } mouth)
                _actor.GlobalPosition += target - mouth;
        }

        internal void PlaceMouth(Vector2 fieldPoint)
        {
            if (DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint) is not { } global)
                return;

            PlaceMouthGlobal(global);
        }

        internal void PlaceMouthGlobal(Vector2 global)
        {
            if (!GodotObject.IsInstanceValid(_actor))
                return;

            _goal = global;
            Align();
            _actor.Visible = true;
        }

        internal void SetSqueeze(float x, float y, float progress = 1f) =>
            _actor.Scale = _baseScale * new Vector2(x, y) * Mathf.Lerp(1f, BodyRatio, progress);

        internal void SetGlow(float amount) =>
            _actor.Modulate = new Color(1f, 1f - 0.18f * amount, 1f - 0.28f * amount);

        internal void PlayIdle()
        {
            _lick?.Dispose();
            _lick = null;
            _lipDrop = 0f;
            Play("idle_naked_loop", loop: true, mix: 0.1f);
        }

        internal void PlayLick() => Play("lick", loop: false, mix: 0.05f);

        internal void PoseLick(float time)
        {
            _lipDrop = 20f * Mathf.SmoothStep(0.28f, 0.41f, time) * (1f - Mathf.SmoothStep(0.76f, 0.9f, time));
            _lick?.SetTrackTime(time);
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_actor))
            {
                _spine.DisconnectBeforeWorldTransformsChange(_suppress);
                _spine.DisconnectWorldTransformsChanged(_align);
            }
            _lick?.Dispose();
            _lick = null;
            foreach (var slot in _hiddenSlots)
                slot.Dispose();
            _hiddenSlots.Clear();
            if (_stashed && GodotObject.IsInstanceValid(_original))
                _original.Visible = _wasVisible;
            if (GodotObject.IsInstanceValid(_actor))
            {
                _actor.Hide();
                _actor.QueueFree();
            }
        }

        private void Play(string name, bool loop, float mix)
        {
            if (_animation == name)
                return;

            if (!GodotObject.IsInstanceValid(_actor))
                return;

            try
            {
                using var state = _spine.TryGetAnimationState();
                if (state == null)
                    return;
                state.SetAnimation(name, loop);
                var entry = state.GetCurrent(0);
                if (entry == null)
                    return;
                entry.SetMixDuration(mix);
                if (loop)
                    entry.Dispose();
                else
                {
                    entry.SetTimeScale(0f);
                    _lick = entry;
                }
                _animation = name;
            }
            catch (Exception ex)
            {
                if (!_logged)
                {
                    _logged = true;
                    GD.PrintErr($"[SpinyLick] animation {name} failed: {ex.Message}");
                }
            }
        }
    }

    private sealed class LickPresentation : IDisposable
    {
        private const int Neck = 6;
        private readonly Node2D _node = new()
        {
            Name = "SpinyLick",
            ZIndex = 1,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
        };
        private readonly LickLook _look;
        private readonly Vector2[] _points = new Vector2[Neck + SampleCount];
        private readonly Vector2[] _normals = new Vector2[Neck + SampleCount];
        private readonly Vector2[] _vertices = new Vector2[2 * (Neck + SampleCount)];
        private readonly Vector2[] _uv = new Vector2[2 * (Neck + SampleCount)];
        private readonly int[] _indices = new int[6 * (Neck + SampleCount - 1)];
        private readonly Color[] _tint = [new Color(1.15f, 1.08f, 1.04f)];
        private static Texture2D? _shaft;
        private static Texture2D? _tip;

        internal LickPresentation(Control parent, LickLook look)
        {
            _look = look;
            LoadTextures();
            // 在舌身被压成很短的急弯时，相邻法线会相交。固定三角拓扑可避免逐片三角化失败。
            for (var i = 0; i < _points.Length; i++)
            {
                var v = i * 2;
                var u = i / (float)(_points.Length - 1);
                _uv[v] = new Vector2(u, 0f);
                _uv[v + 1] = new Vector2(u, 1f);
                if (i == _points.Length - 1)
                    break;
                var j = i * 6;
                _indices[j] = v;
                _indices[j + 1] = _indices[j + 4] = v + 2;
                _indices[j + 2] = _indices[j + 3] = v + 1;
                _indices[j + 5] = v + 3;
            }
            _node.Draw += Draw;
            parent.AddChild(_node);
        }

        private static void LoadTextures()
        {
            if (_shaft != null || !ResourceLoader.Exists(AtlasPath))
                return;

            using var image = GD.Load<Texture2D>(AtlasPath)?.GetImage();
            if (image == null || image.IsEmpty() || (image.IsCompressed() && image.Decompress() != Error.Ok))
                return;

            // DrawPolygon 的 UV 是底层整张纹理的坐标，不能直接传 AtlasTexture。
            // 长舌打开帧的中段做弹性舌身，闭合帧左端的圆头始终留在最前方。
            using var strip = image.GetRegion(new Rect2I(744, 529, 278, 21));
            using var cap = image.GetRegion(new Rect2I(679, 476, 52, 47));
            _shaft = ImageTexture.CreateFromImage(strip);
            _tip = ImageTexture.CreateFromImage(cap);
        }

        internal void Redraw() => _node.QueueRedraw();

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_node))
            {
                _node.Hide();
                _node.QueueFree();
            }
        }

        private void Draw()
        {
            if (_look.Bounds.Size == Vector2.Zero)
                return;
            if (_look.WarnAlpha > 0f)
                DrawWarning();
            if (_look.Tongue)
                DrawTongue();
            if (_look.EdgeFlash > 0f)
                DrawImpact(_look.Far, 1f, _look.EdgeFlash, new Color(1f, 0.8f, 0.55f));
            if (_look.WallFlash > 0f)
                DrawImpact(_look.Mouth, -1f, _look.WallFlash, new Color(0.65f, 1f, 0.46f));

            if (_look.Release > 0f)
            {
                var fade = _look.Release;
                var origin = _look.Mouth - Vector2.Right * 8f;
                for (var i = -1; i <= 1; i++)
                {
                    var p = origin + new Vector2(-64f, i * 22f) * (1f - fade);
                    _node.DrawLine(p, p + Vector2.Right * (fade * 32f), new Color(0.7f, 1f, 1f, fade), 3f, true);
                }
            }

            foreach (var point in _look.Sticky)
            {
                var aqua = new Color(0.45f, 0.91f, 1f, 0.85f);
                _node.DrawArc(point, 17f, 0.25f, Mathf.Pi - 0.25f, 22, aqua, 2.5f, true);
                for (var i = -1; i <= 1; i++)
                {
                    var p = point + new Vector2(i * 11f, 16f - Mathf.Abs(i) * 4f);
                    var drip = p + Vector2.Down * (3f + 2.5f * Mathf.Sin(_look.Travel * 11f + i * 4f));
                    _node.DrawLine(p, drip, aqua, 2f, true);
                    _node.DrawCircle(drip, 1.8f, aqua);
                }
            }
        }

        private void DrawTongue()
        {
            // 嘴和右壁之间只做视觉延长。框内部分和碰撞共用一条贝塞尔曲线。
            var mouth = _look.Mouth;
            var gradient = (_look.Tip - mouth + 2f * _look.Bow).Normalized();
            var control = mouth - gradient * 28f;
            for (var i = 0; i < Neck; i++)
            {
                var t = i / (float)Neck;
                _points[i] = _look.Lip.Lerp(control, t).Lerp(control.Lerp(mouth, t), t);
            }

            var bend = (mouth + _look.Tip) * 0.5f + _look.Bow;
            for (var i = 0; i < SampleCount; i++)
            {
                var t = i / (float)(SampleCount - 1);
                _points[Neck + i] = mouth.Lerp(bend, t).Lerp(bend.Lerp(_look.Tip, t), t);
            }

            var last = _points.Length - 1;
            var pulse = Mathf.Sqrt(_look.WidthPulse);
            for (var i = 0; i <= last; i++)
            {
                var axis = (_points[Math.Min(i + 1, last)] - _points[Math.Max(i - 1, 0)]).Normalized();
                _normals[i] = new Vector2(-axis.Y, axis.X) * Mathf.Lerp(13f, 9f, i / (float)last) * pulse;
                _vertices[2 * i] = _points[i] + _normals[i];
                _vertices[2 * i + 1] = _points[i] - _normals[i];
            }

            // 短舌和急弯也保留舌尖的圆头。底色封住贴图的细缝，亮面沿着同一法线走。
            _node.DrawPolyline(_points, new Color(0.49f, 0.15f, 0.12f), 16f * pulse, true);
            _node.DrawCircle(_points[0], 12.5f * pulse, new Color(0.52f, 0.18f, 0.13f), antialiased: true);
            if (_shaft != null)
                RenderingServer.CanvasItemAddTriangleArray(
                    _node.GetCanvasItem(), _indices, _vertices, _tint, _uv, texture: _shaft.GetRid());
            else
                _node.DrawPolyline(_points, new Color(0.85f, 0.38f, 0.24f), 14f * pulse, true);
            for (var i = 0; i < last; i++)
            {
                if (i % 7 < 5)
                    _node.DrawLine(_points[i] + _normals[i] * 0.48f, _points[i + 1] + _normals[i + 1] * 0.48f,
                        new Color(1f, 0.83f, 0.65f, 0.6f), 1.65f, true);
            }

            var angle = (_points[last - 1] - _points[last]).Angle();
            _node.DrawSetTransform(_look.Tip, angle, Vector2.One * pulse);
            if (_tip != null)
                _node.DrawTextureRect(_tip, new Rect2(-6f, -12f, 27f, 24f), false);
            else
                _node.DrawCircle(Vector2.Right * 6f, 11f, new Color(1f, 0.56f, 0.41f));
            _node.DrawSetTransform(Vector2.Zero);
        }

        private void DrawImpact(Vector2 center, float sign, float intensity, Color color)
        {
            var tint = new Color(color, intensity);
            var top = center.Y - 48f * intensity;
            _node.DrawLine(new Vector2(center.X, top), new Vector2(center.X, center.Y * 2f - top),
                tint, 6f * intensity, true);
            for (var i = -3; i <= 3; i++)
            {
                var axis = new Vector2(sign, 0f).Rotated(i * 0.43f);
                var p = center + axis * 11f;
                _node.DrawLine(p, p + axis * (intensity * (18f + 9f * (i & 1))), tint, 2.2f, true);
            }
        }

        private void DrawWarning()
        {
            var from = _look.Mouth;
            var to = _look.Far;
            var alpha = _look.WarnAlpha;
            var power = _look.MouthGlow;
            var lip = _look.Lip;
            var axis = (to - from).Normalized();
            var side = axis.Orthogonal();
            var red = new Color(1f, 0.2f, 0.14f, alpha);
            _node.DrawLine(lip, from, new Color(red, 0.48f), 2f, true);
            _node.DrawLine(from, to, new Color(red, 0.20f * alpha), 17f, true);
            _node.DrawLine(from, to, red, 3f, true);
            _node.DrawLine(from, to, new Color(1f, 0.81f, 0.61f, alpha), 1f, true);
            _node.DrawCircle(lip, 19f, new Color(1f, 0.3f, 0.14f, 0.35f * power));
            _node.DrawCircle(lip, 7f * power, Colors.White);
            for (var i = 0; i < 4; i++)
            {
                var ray = Vector2.FromAngle(i * Mathf.Pi * 0.5f + _look.Lock);
                _node.DrawLine(lip, lip + ray * (9f + 13f * power), new Color(1f, 0.88f, 0.68f, alpha), 2.7f, true);
            }
            var glint = from.Lerp(to, _look.Lock);
            _node.DrawLine(glint, glint - axis * 19f, new Color(1f, 0.95f, 0.85f, alpha), 3f, true);
            _node.DrawCircle(glint, 3.2f, Colors.White);
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var anchor = to + side * (9f + 15f * (1f - _look.Lock)) * sign;
                _node.DrawLine(anchor, anchor - axis * 8f, red, 3f, true);
            }

            if (!_look.SweepHint)
                return;
            var up = _look.SweepUp ? Vector2.Up : Vector2.Down;
            for (var i = 0; i < 16; i += 2)
            {
                var a = i / 16f;
                var b = (i + 1) / 16f;
                var start = to.Lerp(from, a) + up * (SweepAmplitude * Mathf.Sin(a * Mathf.Pi));
                var end = to.Lerp(from, b) + up * (SweepAmplitude * Mathf.Sin(b * Mathf.Pi));
                _node.DrawLine(start, end, new Color(1f, 0.86f, 0.28f, alpha), 3f, true);
            }

            var mid = to.Lerp(from, 0.5f) + up * (SweepAmplitude + 7f + 4f * _look.ArrowPulse);
            for (var i = 0; i < 2; i++)
            {
                var point = mid + up * (i * 9f);
                var orange = new Color(1f, 0.85f, 0.33f, alpha);
                _node.DrawLine(point, point + new Vector2(7f, 0f) - up * 6f, orange, 3f, true);
                _node.DrawLine(point, point - new Vector2(7f, 0f) - up * 6f, orange, 3f, true);
            }
        }
    }
}
