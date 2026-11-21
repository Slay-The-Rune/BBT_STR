using BBT_STR.Patches;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=46</c> <c>d=0</c> 甩动：大摆锤。
/// 蛇尾从战斗框上边框中点垂下来，来回甩（见 <see cref="DanmakuSlitheringStranglerBullets"/>）。
/// 有伙伴：伙伴先被拽出屏幕，缩小后掉到尾钩上（立绘上沿中点挂住），吊着在框里被甩来甩去，甩完跳回原来的父节点和位置。
/// 伙伴是闪光贾克斯果时，吊着的时候零散地朝随机灵魂射光球，不放它自己的能量球弹幕。
/// 血条、名字和受击盒留在原来的槽位，不跟着立绘走。
/// 没有伙伴：只有尾巴在甩，尾钩那一截伤人。
/// </summary>
internal static class DanmakuSlitheringStranglerLashPattern
{
    internal const int PatternId = 46;

    /// <summary>尾巴垂下来的最后这么久，伙伴从尾钩正上方掉下来挂住。</summary>
    private const float HookOntoSeconds = 0.45f;

    internal static async Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.BeginSimulation(enemy, arena.LocalSoul);

        PartnerRide? ride = null;
        try
        {
            DanmakuSlitheringStrangler.PlayAttack(enemy, "Attack");
            var damage = Math.Max(0, damagePerBullet);
            if (DanmakuSlitheringStrangler.HasLivingPartner(enemy))
            {
                var self = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
                var partner = DanmakuSlitheringStrangler.NearestLivingPartner(enemy, self);
                ride = partner == null ? null : PartnerRide.TryBind(partner);
                if (ride != null)
                    await ride.YankOffScreenAsync();
            }

            await RunSwingAsync(field, bounds, enemy, damage, ride);
        }
        finally
        {
            ride?.Restore();
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunSwingAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int damage,
        PartnerRide? ride)
    {
        var tail = DanmakuSlitheringStranglerBullets.CreateTail(bounds, damage);
        if (field.SpawnAt(tail, enemy, "strangler.lash.tail", 0) == null)
            return;

        var shots = ride == null ? null : JaxfruitHangShots.TryCreate(ride.Partner);
        var lower = DanmakuSlitheringStranglerBullets.LowerSeconds;
        var dropAt = Mathf.Max(0f, lower - HookOntoSeconds);
        var timeout = DanmakuSlitheringStranglerBullets.TotalSeconds + 0.4f;
        var elapsed = 0f;
        var dropping = false;
        Task? hop = null;
        while (elapsed < timeout)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field))
                break;

            if (!field.AnyUnconsumed(bullet => ReferenceEquals(bullet, tail)))
                break;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            if (ride == null || hop != null || !DanmakuSlitheringStranglerBullets.TryGetTip(tail, out var tip))
                continue;

            if (!ride.Alive())
            {
                DanmakuSlitheringStranglerBullets.SetRider(tail, null);
                continue;
            }

            if (DanmakuSlitheringStranglerBullets.IsRaising(tail))
            {
                DanmakuSlitheringStranglerBullets.SetRider(tail, null);
                hop = ride.HopHomeAsync();
                continue;
            }

            if (elapsed < dropAt)
                continue;

            if (!dropping)
            {
                dropping = true;
                ride.BeginDrop(tip);
            }

            if (elapsed < lower)
            {
                ride.Drop(tip, (elapsed - dropAt) / HookOntoSeconds);
                continue;
            }

            ride.Hang(tip, dt);
            DanmakuSlitheringStranglerBullets.SetRider(tail, ride.HitRectField());
            if (DanmakuSlitheringStranglerBullets.IsSwinging(tail) && ride.CenterField() is { } center)
                shots?.Tick(field, center, dt);
        }

        if (hop != null)
            await hop;
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }

    /// <summary>
    /// 吊着的贾克斯果零散地射光球：间隔随机，每颗挑一个随机灵魂，瞄它此刻的位置再随机偏一点。
    /// 只在这里出现，不走它自己的 <c>id=47</c>。
    /// </summary>
    private sealed class JaxfruitHangShots
    {
        private const float MinGapSeconds = 0.4f;

        private const float MaxGapSeconds = 0.95f;

        private const float MinSpeed = 160f;

        private const float MaxSpeed = 230f;

        private const float SpreadDegrees = 14f;

        /// <summary>挂稳以后再等一下才开第一枪。</summary>
        private const float FirstShotDelaySeconds = 0.5f;

        private readonly MonsterModel _owner;
        private readonly int _damage;
        private readonly Random _rng = DanmakuPatternRandom.Create("strangler.lash.orb");
        private uint _shotIndex;
        private float _wait = FirstShotDelaySeconds;

        private JaxfruitHangShots(MonsterModel owner, int damage)
        {
            _owner = owner;
            _damage = damage;
        }

        internal static JaxfruitHangShots? TryCreate(Creature partner) =>
            partner.Monster is SnappingJaxfruit jax
                ? new JaxfruitHangShots(jax, SnappingJaxfruitDanmakuMoves.GetEnergyDamage())
                : null;

        internal void Tick(DanmakuBulletField field, Vector2 from, float dt)
        {
            if (_owner.Creature.IsDead)
                return;

            _wait -= dt;
            if (_wait > 0f)
                return;

            _wait = Mathf.Lerp(MinGapSeconds, MaxGapSeconds, (float)_rng.NextDouble());
            var index = _shotIndex++;
            var spread = Mathf.DegToRad(((float)_rng.NextDouble() * 2f - 1f) * SpreadDegrees);
            var speed = Mathf.Lerp(MinSpeed, MaxSpeed, (float)_rng.NextDouble());
            var soul = DanmakuSlitheringStrangler.PickChaseSoul();
            if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
                return;

            var toward = soul.GetTrailSampleCenter() - from;
            if (toward.LengthSquared() < 1f)
                toward = Vector2.Down;

            var velocity = toward.Normalized().Rotated(spread) * speed;
            field.SpawnAt(DanmakuJaxEnergyBallBullet.CreateShot(from, velocity, _damage), _owner, "strangler.lash.orb", index);
        }
    }

    /// <summary>
    /// 甩动吊起伙伴之前，记住它还在自己槽位上的父节点、位置、缩放、意图牌和受击盒。
    /// 只记第一次。戳刺若已经把它搬到框上，后来的记法不会把被搬之后的坐标当成原位。
    /// </summary>
    internal static class DanmakuPartnerVisuals
    {
        internal readonly struct Rest
        {
            internal Node? Parent { get; init; }

            internal int Index { get; init; }

            internal Vector2 Position { get; init; }

            internal Vector2 Scale { get; init; }

            internal float Rotation { get; init; }

            internal int Z { get; init; }

            internal bool ZRelative { get; init; }

            internal bool HasSlot { get; init; }

            internal Vector2 HitboxSize { get; init; }

            internal Vector2 HitboxOffset { get; init; }

            internal Vector2 IntentPosition { get; init; }
        }

        private static readonly Dictionary<ulong, Rest> Rests = new();

        private static readonly HashSet<ulong> Ridden = new();

        /// <summary>已经挂在尾钩上并稳过一会儿。被拽出去、往下掉的时候还不算。</summary>
        private static readonly HashSet<ulong> Hooked = new();

        internal static void Remember(NCreatureVisuals visuals)
        {
            if (!GodotObject.IsInstanceValid(visuals))
                return;

            var id = visuals.GetInstanceId();
            if (Rests.ContainsKey(id) || visuals.GetParent() is not NCreature creature)
                return;

            var hasSlot = false;
            var hitSize = Vector2.Zero;
            var hitOffset = Vector2.Zero;
            var intentPos = Vector2.Zero;
            var hitbox = creature.Hitbox;
            if (hitbox != null && GodotObject.IsInstanceValid(hitbox))
            {
                hasSlot = true;
                hitSize = hitbox.Size;
                hitOffset = hitbox.GlobalPosition - creature.GlobalPosition;
            }

            var intent = creature.IntentContainer;
            if (intent != null && GodotObject.IsInstanceValid(intent))
            {
                hasSlot = true;
                intentPos = intent.Position;
            }

            Rests[id] = new Rest
            {
                Parent = creature,
                Index = visuals.GetIndex(),
                Position = visuals.Position,
                Scale = visuals.Scale,
                Rotation = visuals.Rotation,
                Z = visuals.ZIndex,
                ZRelative = visuals.ZAsRelative,
                HasSlot = hasSlot,
                HitboxSize = hitSize,
                HitboxOffset = hitOffset,
                IntentPosition = intentPos,
            };
        }

        internal static bool TryGet(NCreatureVisuals visuals, out Rest rest)
        {
            rest = default;
            return GodotObject.IsInstanceValid(visuals) && Rests.TryGetValue(visuals.GetInstanceId(), out rest);
        }

        internal static void Forget(NCreatureVisuals visuals)
        {
            if (!GodotObject.IsInstanceValid(visuals))
                return;

            var id = visuals.GetInstanceId();
            Rests.Remove(id);
            Hooked.Remove(id);
        }

        internal static void Claim(NCreatureVisuals visuals)
        {
            if (GodotObject.IsInstanceValid(visuals))
                Ridden.Add(visuals.GetInstanceId());
        }

        internal static void Release(NCreatureVisuals visuals)
        {
            if (!GodotObject.IsInstanceValid(visuals))
                return;

            var id = visuals.GetInstanceId();
            Ridden.Remove(id);
            Hooked.Remove(id);
        }

        internal static void MarkHooked(NCreatureVisuals visuals)
        {
            if (GodotObject.IsInstanceValid(visuals))
                Hooked.Add(visuals.GetInstanceId());
        }

        internal static bool IsRidden(NCreatureVisuals? visuals) =>
            visuals != null
            && GodotObject.IsInstanceValid(visuals)
            && Ridden.Contains(visuals.GetInstanceId());

        internal static bool IsHooked(NCreatureVisuals? visuals) =>
            visuals != null
            && GodotObject.IsInstanceValid(visuals)
            && Hooked.Contains(visuals.GetInstanceId());

        /// <summary>
        /// 立绘被拎走之后，把受击盒、血条、名字和选中框按记住的槽位摆回去。
        /// 游戏每次骨骼刷新都会按立绘的当前位置重算受击盒，所以要在那之后再盖一次。
        /// </summary>
        internal static void HoldHomeSlot(NCreature? creature)
        {
            if (creature == null || !GodotObject.IsInstanceValid(creature))
                return;

            var visuals = creature.Visuals;
            if (visuals == null || !IsRidden(visuals) || !TryGet(visuals, out var rest) || !rest.HasSlot)
                return;

            var hitbox = creature.Hitbox;
            if (hitbox == null || !GodotObject.IsInstanceValid(hitbox))
                return;

            hitbox.Size = rest.HitboxSize;
            hitbox.GlobalPosition = creature.GlobalPosition + rest.HitboxOffset;
            if (creature.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar") is { } display
                && GodotObject.IsInstanceValid(display))
                display.SetCreatureBounds(hitbox);

            if (creature.GetNodeOrNull<Control>("%SelectionReticle") is { } reticle
                && GodotObject.IsInstanceValid(reticle))
            {
                reticle.Size = hitbox.Size;
                reticle.GlobalPosition = hitbox.GlobalPosition;
                reticle.PivotOffset = reticle.Size * 0.5f;
            }
        }
    }

    /// <summary>
    /// 伙伴的整段演出：蹲、被拽出屏幕、缩小后掉到尾钩上、钟摆吊着、跳回原位。
    /// 吊点是立绘上沿中点，按当前缩放和旋转钉到尾钩的屏幕坐标上。
    /// </summary>
    private sealed class PartnerRide
    {
        private const float CrouchSeconds = 0.1f;

        private const float YankSeconds = 0.34f;

        /// <summary>身体原点要高过画面顶边这么多。立绘多半从原点往上画，留够整只离开屏幕。</summary>
        private const float ClearancePx = 480f;

        /// <summary>从尾钩正上方这么高的地方开始掉。</summary>
        private const float DropFromAbovePx = 420f;

        /// <summary>吊在框里时缩到这么高（屏幕像素），原本更小的不放大。</summary>
        private const float RideHeightPx = 84f;

        /// <summary>吊着时身体判定占立绘的比例。</summary>
        private const float HitFraction = 0.6f;

        private const float Gravity = 1900f;

        private const float SwingDamping = 2.4f;

        /// <summary>钩下那一节最多偏这么多。再大伙伴会甩到框外。</summary>
        private const float MaxSwingRadians = 0.8f;

        private const float HopSeconds = 0.6f;

        private const float HopRisePx = 90f;

        private readonly NCreature _creature;
        private readonly NCreatureVisuals _visuals;
        private readonly Node? _homeParent;
        private readonly int _homeIndex;
        private readonly Vector2 _homePosition;
        private readonly Vector2 _homeScale;
        private readonly float _homeRotation;
        private readonly int _homeVisualZ;
        private readonly bool _homeZRelative;
        private readonly int _homeZ;
        private readonly Vector2 _centerLocal;
        private readonly Vector2 _hookLocal;
        private readonly Rect2 _bodyLocal;
        private readonly bool _hasSlot;
        private readonly Vector2 _homeHitboxSize;
        private readonly Vector2 _homeHitboxOffset;
        private readonly Vector2 _homeIntentPosition;

        /// <summary>吊在框里时相对原来大小的缩放。</summary>
        private readonly float _rideScale;

        /// <summary>贾克斯果的骨骼不能挨非均匀缩放，压扁会把网格弄没。</summary>
        private readonly bool _keepUniformScale;

        /// <summary>挂上尾钩后再等这么久，枝条才开始戳。落地那一下的压扁先过去。</summary>
        private const float HookSettleSeconds = 0.2f;

        private float _scale = 1f;
        private Vector2 _dropFrom;
        private Vector2 _lastPivot;
        private Vector2 _lastPivotVelocity;
        private bool _hasPivot;
        private float _theta;
        private float _omega;
        private float _squash;
        private float _squashAge = 10f;
        private float _hungSeconds;
        private bool _hookLatched;
        private string? _forcedFrom;
        private bool _restored;
        private Callable _preDraw;
        private bool _preDrawOn;

        /// <summary>画在框内底上面、灵魂下面。灵魂在内底上是 2。</summary>
        private const int AboveFillZ = 1;

        private PartnerRide(
            Creature partner,
            NCreature creature,
            NCreatureVisuals visuals,
            DanmakuPartnerVisuals.Rest home,
            Vector2 centerLocal,
            Vector2 hookLocal,
            Rect2 bodyLocal,
            float rideScale)
        {
            Partner = partner;
            _creature = creature;
            _visuals = visuals;
            _homeParent = home.Parent ?? creature;
            _homeIndex = home.Index;
            _homePosition = home.Position;
            _homeScale = home.Scale;
            _homeRotation = home.Rotation;
            _homeVisualZ = home.Z;
            _homeZRelative = home.ZRelative;
            _homeZ = creature.ZIndex;
            _centerLocal = centerLocal;
            _hookLocal = hookLocal;
            _bodyLocal = bodyLocal;
            _hasSlot = home.HasSlot;
            _homeHitboxSize = home.HitboxSize;
            _homeHitboxOffset = home.HitboxOffset;
            _homeIntentPosition = home.IntentPosition;
            _rideScale = rideScale;
            _keepUniformScale = partner.Monster is SnappingJaxfruit;
        }

        internal Creature Partner { get; }

        internal static PartnerRide? TryBind(Creature partner)
        {
            if (partner.Monster == null)
                return null;

            var creature = NCombatRoom.Instance?.GetCreatureNode(partner);
            var visuals = creature?.Visuals;
            if (creature == null || visuals == null
                || !GodotObject.IsInstanceValid(creature)
                || !GodotObject.IsInstanceValid(visuals))
                return null;

            if (visuals.GetParent() == creature)
                DanmakuPartnerVisuals.Remember(visuals);

            var body = MeasureBody(visuals);
            var centerLocal = visuals.VfxSpawnPosition is { } marker && GodotObject.IsInstanceValid(marker)
                ? marker.Position
                : body.GetCenter();
            var hookLocal = new Vector2(body.GetCenter().X, body.Position.Y);
            var rideScale = RideScaleFor(visuals, body);
            DanmakuPartnerVisuals.Claim(visuals);
            if (!DanmakuPartnerVisuals.TryGet(visuals, out var home) || home.Parent is not NCreature)
            {
                home = new DanmakuPartnerVisuals.Rest
                {
                    Parent = creature,
                    Index = visuals.GetParent() == creature ? visuals.GetIndex() : 0,
                    Position = Vector2.Zero,
                    Scale = visuals.Scale,
                    Rotation = visuals.Rotation,
                    Z = visuals.ZIndex,
                    ZRelative = visuals.ZAsRelative,
                };
            }

            return new PartnerRide(partner, creature, visuals, home, centerLocal, hookLocal, body, rideScale);
        }

        /// <summary>先往下蹲一下（压扁），再被往上拽：越飞越快、身子拉长、带一点转。</summary>
        internal async Task YankOffScreenAsync()
        {
            if (!Alive())
                return;

            MountAboveFill();
            ArmSpineLayer();
            _creature.ZIndex = _homeZ + 1;
            var start = _visuals.GetGlobalTransformWithCanvas() * Vector2.Zero;
            var elapsed = 0f;
            while (elapsed < CrouchSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive())
                    return;

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                var u = Mathf.Clamp(elapsed / CrouchSeconds, 0f, 1f);
                var s = Mathf.Sin(u * Mathf.Pi * 0.5f) * 0.18f;
                ApplyScale(1f + s * 0.6f, 1f - s);
                FollowSlot();
            }

            var top = _visuals.GetViewportRect().Position.Y - ClearancePx;
            var spin = (Random.Shared.Next(2) == 0 ? -1f : 1f) * 0.35f;
            elapsed = 0f;
            while (elapsed < YankSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive())
                    return;

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                var u = Mathf.Clamp(elapsed / YankSeconds, 0f, 1f);
                var y = Mathf.Lerp(start.Y, top, u * u);
                var stretch = Mathf.Sin(Mathf.Min(1f, u * 1.6f) * Mathf.Pi * 0.5f) * 0.2f;
                ApplyScale(1f - stretch * 0.5f, 1f + stretch);
                _visuals.Rotation = _homeRotation + spin * u;
                PinLocal(Vector2.Zero, new Vector2(start.X, y));
            }
        }

        /// <summary>在画面外换成吊在框里的大小，再从尾钩正上方开始掉。掉的是立绘上沿，不是脚底。</summary>
        internal void BeginDrop(Vector2 tipField)
        {
            if (!Alive() || DanmakuCoordBridge.TryBulletFieldToGlobal(tipField) is not { } hook)
                return;

            _creature.ZIndex = _homeZ + 1;
            _scale = _rideScale;
            _dropFrom = hook + new Vector2(0f, -DropFromAbovePx);
            _visuals.Rotation = _homeRotation;
            ApplyScale(0.92f, 1.12f);
            PinLocal(_hookLocal, _dropFrom);
            KeepJaxfruitPose();
        }

        /// <summary>立绘上沿从尾钩正上方往下掉，越掉越快。挂上那一下的压扁交给 <see cref="Hang"/>。</summary>
        internal void Drop(Vector2 tipField, float t)
        {
            if (!Alive() || DanmakuCoordBridge.TryBulletFieldToGlobal(tipField) is not { } hook)
                return;

            t = Mathf.Clamp(t, 0f, 1f);
            _visuals.Rotation = _homeRotation;
            ApplyScale(0.94f, 1.08f);
            PinLocal(_hookLocal, _dropFrom.Lerp(hook, t * t));
            TrackPivot(hook, 0f, reset: true);
            KeepJaxfruitPose();
        }

        /// <summary>
        /// 钩下那一节也是个小钟摆：钩子在动时，挂着的身体在钩子的加速度里受「惯性力」，
        /// θ'' = (−aₓ·cosθ − (g − a_y)·sinθ) / L − 阻尼·θ'。θ = 0 是正下方。
        /// 大摆锤本身由尾巴带着走，这一节只是让身子跟着晃、跟着转。
        /// </summary>
        internal void Hang(Vector2 tipField, float dt)
        {
            if (!Alive() || DanmakuCoordBridge.TryBulletFieldToGlobal(tipField) is not { } hook)
                return;

            if (_squashAge > 9f)
                Land();

            ApplyScale(1f, 1f);
            _visuals.Rotation = _homeRotation - _theta;
            var hang = Mathf.Max(12f, HookToCenterScreen());
            var accel = TrackPivot(hook, dt, reset: false);
            if (dt > 0.0001f)
            {
                var alpha = (-accel.X * Mathf.Cos(_theta) - (Gravity - accel.Y) * Mathf.Sin(_theta)) / hang
                    - SwingDamping * _omega;
                _omega += alpha * dt;
                _theta = Mathf.Clamp(_theta + _omega * dt, -MaxSwingRadians, MaxSwingRadians);
                if (Mathf.Abs(_theta) >= MaxSwingRadians)
                    _omega *= 0.4f;
            }

            _squashAge += dt;
            var s = _squash * Mathf.Exp(-9f * _squashAge) * Mathf.Cos(_squashAge * 20f);
            ApplyScale(1f + s * 0.7f, 1f - s);
            _visuals.Rotation = _homeRotation - _theta;
            PinLocal(_hookLocal, hook);
            _hungSeconds += dt;
            if (!_hookLatched && _hungSeconds >= HookSettleSeconds)
            {
                _hookLatched = true;
                DanmakuPartnerVisuals.MarkHooked(_visuals);
            }

            KeepJaxfruitPose();
        }

        internal Vector2? CenterField()
        {
            if (!Alive())
                return null;

            var global = _visuals.GetGlobalTransformWithCanvas() * _centerLocal;
            return DanmakuCoordBridge.TryGlobalToBulletField(global);
        }

        /// <summary>吊着时的身体判定：立绘包围盒（跟着转）的外接矩形，再往中心缩一圈。</summary>
        internal Rect2? HitRectField()
        {
            if (!Alive() || !TryBodyFieldRect(out var full))
                return null;

            var hit = full.Size * HitFraction;
            return new Rect2(full.GetCenter() - hit * 0.5f, hit);
        }

        /// <summary>松钩后先回到原来的父节点，再沿本地坐标跳回原位。转正、变回原来大小，落地压扁一下。</summary>
        internal async Task HopHomeAsync()
        {
            if (!Alive())
                return;

            DisarmSpineLayer();
            ReparentHome();
            var startPos = _visuals.Position;
            var startRotation = _visuals.Rotation;
            var startScale = _visuals.Scale;
            var lift = Vector2.Zero;
            if (_visuals.GetParent() is CanvasItem parent && GodotObject.IsInstanceValid(parent))
                lift = parent.GetGlobalTransformWithCanvas().AffineInverse().BasisXform(new Vector2(0f, -HopRisePx));

            var mid = (startPos + _homePosition) * 0.5f + lift;
            var elapsed = 0f;
            while (elapsed < HopSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive())
                    return;

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                var u = Mathf.Clamp(elapsed / HopSeconds, 0f, 1f);
                var ease = Mathf.SmoothStep(0f, 1f, u);
                _visuals.Position = Quad(startPos, mid, _homePosition, u);
                _visuals.Rotation = Mathf.LerpAngle(startRotation, _homeRotation, ease);
                _visuals.Scale = startScale.Lerp(_homeScale, ease);
                FollowSlot();
            }

            if (!Alive())
                return;

            _scale = 1f;
            _visuals.Position = _homePosition;
            _visuals.Rotation = _homeRotation;
            _visuals.Scale = _homeScale;
            const float landSeconds = 0.16f;
            elapsed = 0f;
            while (elapsed < landSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!Alive())
                    return;

                elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
                var u = Mathf.Clamp(elapsed / landSeconds, 0f, 1f);
                var s = Mathf.Sin(u * Mathf.Pi) * 0.16f;
                _visuals.Scale = _keepUniformScale
                    ? _homeScale
                    : new Vector2(_homeScale.X * (1f + s * 0.7f), _homeScale.Y * (1f - s));
                FollowSlot();
            }

            _visuals.Scale = _homeScale;
            RestoreSlot();
        }

        internal void Restore()
        {
            if (_restored)
                return;

            _restored = true;
            DisarmSpineLayer();
            if (GodotObject.IsInstanceValid(_visuals))
            {
                ReparentHome();
                _visuals.Position = _homePosition;
                _visuals.Rotation = _homeRotation;
                _visuals.Scale = _homeScale;
                _visuals.ZIndex = _homeVisualZ;
                _visuals.ZAsRelative = _homeZRelative;
            }

            RestoreSlot();
            if (GodotObject.IsInstanceValid(_creature))
                _creature.ZIndex = _homeZ;

            DanmakuPartnerVisuals.Release(_visuals);
            DanmakuPartnerVisuals.Forget(_visuals);
        }

        internal bool Alive() =>
            GodotObject.IsInstanceValid(_creature)
            && GodotObject.IsInstanceValid(_visuals)
            && !Partner.IsDead;

        private float HookToCenterScreen()
        {
            var xf = _visuals.GetGlobalTransformWithCanvas();
            return (xf * _centerLocal - xf * _hookLocal).Length();
        }

        private void Land()
        {
            _squash = 0.2f;
            _squashAge = 0f;
            _theta = 0f;
            _omega = (Random.Shared.Next(2) == 0 ? -1f : 1f) * 1.4f;
        }

        /// <summary>返回钩子的加速度（屏幕像素/秒²）。前两帧没有速度可比，返回 0。</summary>
        private Vector2 TrackPivot(Vector2 pivot, float dt, bool reset)
        {
            if (reset || !_hasPivot || dt <= 0.0001f)
            {
                _lastPivot = pivot;
                _lastPivotVelocity = Vector2.Zero;
                _hasPivot = true;
                return Vector2.Zero;
            }

            var velocity = (pivot - _lastPivot) / dt;
            var accel = (velocity - _lastPivotVelocity) / dt;
            _lastPivot = pivot;
            _lastPivotVelocity = velocity;
            return accel.LimitLength(5000f);
        }

        /// <summary>
        /// 立绘留在生物槽上时，Spine 网格画在房间里，不透明的框底会盖住。
        /// 挂到内底上、层级压过底色，灵魂仍在更上面。
        /// </summary>
        private void MountAboveFill()
        {
            var interior = DanmakuArenaHost.Arena?.Interior;
            if (!Alive() || interior == null || !GodotObject.IsInstanceValid(interior))
                return;

            if (_visuals.GetParent() != interior)
            {
                var global = _visuals.GlobalPosition;
                var rotation = _visuals.Rotation;
                var scale = _visuals.Scale;
                _visuals.GetParent()?.RemoveChild(_visuals);
                interior.AddChild(_visuals);
                _visuals.Scale = scale;
                _visuals.Rotation = rotation;
                _visuals.GlobalPosition = global;
            }

            _visuals.ZAsRelative = true;
            _visuals.ZIndex = AboveFillZ;
            if (_visuals.GetNodeOrNull<CanvasItem>("%Visuals") is { } spine)
            {
                spine.ShowBehindParent = false;
                spine.ZAsRelative = true;
                if (spine.ZIndex < 0)
                    spine.ZIndex = 0;
            }
        }

        private void ArmSpineLayer()
        {
            if (_preDrawOn)
                return;

            _preDraw = Callable.From(MountAboveFill);
            var server = Engine.GetSingleton("RenderingServer");
            if (server == null)
                return;

            _preDrawOn = server.Connect("frame_pre_draw", _preDraw) == Error.Ok;
        }

        private void DisarmSpineLayer()
        {
            if (!_preDrawOn)
                return;

            _preDrawOn = false;
            var server = Engine.GetSingleton("RenderingServer");
            if (server != null && server.IsConnected("frame_pre_draw", _preDraw))
                server.Disconnect("frame_pre_draw", _preDraw);
        }

        private void ApplyScale(float sx, float sy)
        {
            if (_keepUniformScale)
            {
                var u = (Mathf.Abs(sx) + Mathf.Abs(sy)) * 0.5f;
                sx = sy = u;
            }

            _visuals.Scale = new Vector2(_homeScale.X * _scale * sx, _homeScale.Y * _scale * sy);
        }

        /// <summary>
        /// Cast 会把攻击骨骼拽到玩家身上，网格就被拉没了。吊着时拉回 idle，投射物骨头藏起来。
        /// 同一次攻击只改一次，避免每帧把 idle 从头播。
        /// </summary>
        private void KeepJaxfruitPose()
        {
            if (!_keepUniformScale || !Alive())
                return;

            if (_visuals.GetNodeOrNull<CanvasItem>("%Visuals") is { } spineNode)
            {
                spineNode.Visible = true;
                if (spineNode.GetNodeOrNull<CanvasItem>("ProjectileAttachBone") is { } bone)
                    bone.Visible = false;
            }

            var sprite = _visuals.SpineBody;
            var state = sprite?.TryGetAnimationState();
            if (sprite == null || state == null)
                return;

            string? name;
            try
            {
                if (!sprite.HasAnimation("idle_loop"))
                    return;

                name = state.GetCurrentAnimationName();
            }
            catch
            {
                return;
            }

            if (name is "idle_loop" or "idle")
            {
                _forcedFrom = null;
                return;
            }

            if (name == _forcedFrom)
                return;

            _forcedFrom = name;
            try
            {
                state.SetAnimation("idle_loop", loop: true);
            }
            catch
            {
                // 骨骼还没就绪就不打断这次甩动。
            }
        }

        /// <summary>把立绘上的一个点钉到屏幕坐标。缩放和旋转先设好，平移补上，挂点不会被非均匀缩放带偏。</summary>
        private void PinLocal(Vector2 local, Vector2 canvasTarget)
        {
            if (!Alive())
                return;

            var current = _visuals.GetGlobalTransformWithCanvas() * local;
            _visuals.GlobalPosition += canvasTarget - current;
            FollowSlot();
        }

        /// <summary>意图牌跟着立绘走。受击盒和血条留在槽位，结束时意图牌也盖回去。</summary>
        private void FollowSlot()
        {
            if (!GodotObject.IsInstanceValid(_creature))
                return;

            DanmakuPartnerVisuals.HoldHomeSlot(_creature);

            var intent = _creature.IntentContainer;
            var marker = _visuals.IntentPosition;
            if (intent != null && marker != null
                && GodotObject.IsInstanceValid(intent)
                && GodotObject.IsInstanceValid(marker))
            {
                intent.GlobalPosition = marker.GetGlobalTransformWithCanvas().Origin - intent.Size * 0.5f;
            }
        }

        private void RestoreSlot()
        {
            if (!_hasSlot || !GodotObject.IsInstanceValid(_creature))
                return;

            var hitbox = _creature.Hitbox;
            if (hitbox != null && GodotObject.IsInstanceValid(hitbox))
            {
                hitbox.Size = _homeHitboxSize;
                hitbox.GlobalPosition = _creature.GlobalPosition + _homeHitboxOffset;
            }

            var intent = _creature.IntentContainer;
            if (intent != null && GodotObject.IsInstanceValid(intent))
                intent.Position = _homeIntentPosition;
        }

        private void ReparentHome()
        {
            var parent = _homeParent;
            if (!GodotObject.IsInstanceValid(_visuals) || parent == null || !GodotObject.IsInstanceValid(parent))
                return;

            if (_visuals.GetParent() == parent)
            {
                _visuals.ZIndex = _homeVisualZ;
                _visuals.ZAsRelative = _homeZRelative;
                return;
            }

            var global = _visuals.GlobalPosition;
            var rotation = _visuals.Rotation;
            var scale = _visuals.Scale;
            _visuals.GetParent()?.RemoveChild(_visuals);
            parent.AddChild(_visuals);
            if (_homeIndex >= 0 && _homeIndex < parent.GetChildCount())
                parent.MoveChild(_visuals, _homeIndex);

            _visuals.ZIndex = _homeVisualZ;
            _visuals.ZAsRelative = _homeZRelative;
            _visuals.Scale = scale;
            _visuals.Rotation = rotation;
            _visuals.GlobalPosition = global;
        }

        private bool TryBodyFieldRect(out Rect2 fieldRect)
        {
            fieldRect = default;
            var xf = _visuals.GetGlobalTransformWithCanvas();
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            foreach (var corner in BodyCorners())
            {
                if (DanmakuCoordBridge.TryGlobalToBulletField(xf * corner) is not { } p)
                    return false;

                minX = Mathf.Min(minX, p.X);
                minY = Mathf.Min(minY, p.Y);
                maxX = Mathf.Max(maxX, p.X);
                maxY = Mathf.Max(maxY, p.Y);
            }

            fieldRect = new Rect2(minX, minY, maxX - minX, maxY - minY);
            return fieldRect.Size.X > 1f && fieldRect.Size.Y > 1f;
        }

        private bool TryBodyCanvasRect(out Rect2 canvasRect)
        {
            canvasRect = default;
            var xf = _visuals.GetGlobalTransformWithCanvas();
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            foreach (var corner in BodyCorners())
            {
                var p = xf * corner;
                minX = Mathf.Min(minX, p.X);
                minY = Mathf.Min(minY, p.Y);
                maxX = Mathf.Max(maxX, p.X);
                maxY = Mathf.Max(maxY, p.Y);
            }

            canvasRect = new Rect2(minX, minY, maxX - minX, maxY - minY);
            return canvasRect.Size.X > 1f && canvasRect.Size.Y > 1f;
        }

        private Vector2[] BodyCorners()
        {
            var rect = _bodyLocal;
            return
            [
                rect.Position,
                new Vector2(rect.End.X, rect.Position.Y),
                rect.End,
                new Vector2(rect.Position.X, rect.End.Y),
            ];
        }

        /// <summary>
        /// 立绘在 Visuals 本地的包围盒。Size 落在合理范围就用布局结果；
        /// 锚点把控件拉成整屏时改用场景里写的 offset（树枝史莱姆中是 212×166，顶在 -166）。
        /// </summary>
        private static Rect2 MeasureBody(NCreatureVisuals visuals)
        {
            var bounds = visuals.Bounds;
            if (bounds != null && GodotObject.IsInstanceValid(bounds))
            {
                var width = bounds.OffsetRight - bounds.OffsetLeft;
                var height = bounds.OffsetBottom - bounds.OffsetTop;
                if (width is >= 8f and <= 420f && height is >= 8f and <= 420f)
                    return new Rect2(bounds.OffsetLeft, bounds.OffsetTop, width, height);

                var size = bounds.Size;
                if (size.X is >= 8f and <= 420f && size.Y is >= 8f and <= 420f)
                    return new Rect2(bounds.Position, size);
            }

            var center = visuals.VfxSpawnPosition != null && GodotObject.IsInstanceValid(visuals.VfxSpawnPosition)
                ? visuals.VfxSpawnPosition.Position
                : new Vector2(0f, -60f);
            return new Rect2(center + new Vector2(-40f, -48f), new Vector2(80f, 96f));
        }

        private static float RideScaleFor(NCreatureVisuals visuals, Rect2 body)
        {
            var xf = visuals.GetGlobalTransformWithCanvas();
            var height = (xf * (body.Position + new Vector2(0f, body.Size.Y)) - xf * body.Position).Length();
            return height > 8f ? Mathf.Min(1f, RideHeightPx / height) : 1f;
        }

        private static Vector2 Quad(Vector2 a, Vector2 b, Vector2 c, float u)
        {
            var k = 1f - u;
            return k * k * a + 2f * k * u * b + u * u * c;
        }
    }
}

/// <summary>伙伴被吊起时，骨骼一刷新受击盒就会跟过去。刷新之后把血条按原槽位盖回去。</summary>
[HarmonyPatch(typeof(NCreature), "UpdateBounds", typeof(Node))]
internal static class DanmakuPartnerSlotUiPatch
{
    private static void Postfix(NCreature __instance) =>
        DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.HoldHomeSlot(__instance);
}
