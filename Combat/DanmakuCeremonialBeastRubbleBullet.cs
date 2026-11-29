using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 仪式兽 id=63/64 的碎石。贴图是原版 <c>vfx_rock_shatter_rock.png</c>（296×74，横排 4 块），按帧切一块。
/// 竖直方向自己积分（初速、重力、顶点停顿、落地停住），横向跟镜头或钉在框里。
/// <see cref="DanmakuCeremonialBeastRubbleRuntime.Breakable"/> 的碎石叠可冲撞蓝雾，冲刺中碰到不伤人，由招式击碎。
/// </summary>
internal sealed class DanmakuCeremonialBeastRubbleRuntime
{
    /// <summary>为真时 X 跟 <see cref="DanmakuOrangeSoulGameplay.VisualFakeCamXDr"/> 滚（id=63）。封闭框（id=64）为假。</summary>
    internal required bool FollowsWorld { get; init; }

    /// <summary>出生时的中心 X（框内坐标）。</summary>
    internal required float AnchorX { get; init; }

    internal float EntryCamXDr { get; init; }

    internal required float CenterY { get; set; }

    /// <summary>px/秒，正值向下。</summary>
    internal float VelocityY { get; set; }

    /// <summary>px/秒²。</summary>
    internal float Gravity { get; set; }

    internal bool Breakable { get; init; }

    internal int Frame { get; init; }

    /// <summary>等招式发令：原地抖着预告，不积分。</summary>
    internal bool Waiting { get; set; }

    internal bool LaunchQueued { get; set; }

    internal float LaunchDelaySec { get; set; }

    internal Action<DanmakuBullet>? OnLaunch { get; init; }

    /// <summary>上升到顶点后停这么久再自由落体。</summary>
    internal float HangSec { get; set; }

    internal bool Hanging { get; set; }

    /// <summary>中心落到这个 Y 就停住，不再下落。null 不停。</summary>
    internal float? RestY { get; init; }

    internal bool Landed { get; set; }

    /// <summary>碰到框底就删掉（id=64）。</summary>
    internal bool RemoveOnFloor { get; init; }

    /// <summary>碰到框底被删、或落到 <see cref="RestY"/> 停住时各调一次。</summary>
    internal Action<DanmakuBullet>? OnFloor { get; init; }

    /// <summary>同一列的编号，招式按它认列。</summary>
    internal int Group { get; init; }

    internal float Elapsed { get; set; }

    internal float ShakePhase { get; init; }

    /// <summary>踩踏列的出土、翻滚和落地余震；只作用于画面，不挪动判定。</summary>
    internal bool PhysicalPresentation { get; init; }

    internal float AngularVelocity { get; init; }

    internal float MotionAge { get; set; }

    internal float LandingAge { get; set; }
}

internal static class DanmakuCeremonialBeastRubbleBullet
{
    internal const string TypeId = "ceremonial_beast_rubble";

    internal const string TexturePath = "res://images/vfx/vfx_rock_shatter/vfx_rock_shatter_rock.png";

    private const int FrameCount = 4;

    private const float FrameWidthPx = 74f;

    internal const float HitboxScale = 0.7f;

    /// <summary>等待预告时的左右抖幅（px）。</summary>
    private const float ShakeAmpPx = 2.5f;

    private const float ShakeOmega = 55f;

    private const float LifetimeSec = 30f;

    private static readonly AtlasTexture?[] Frames = new AtlasTexture?[FrameCount];

    private static ShaderMaterial? _dashable;

    internal static DanmakuBullet Create(
        Vector2 center,
        float extentPx,
        int frame,
        bool breakable,
        bool followsWorld,
        float entryCamXDr,
        int damage,
        MonsterModel? damageSource,
        float rotation,
        int group,
        bool waiting = false,
        float velocityY = 0f,
        float gravity = 0f,
        float hangSec = 0f,
        float? restY = null,
        bool removeOnFloor = false,
        Action<DanmakuBullet>? onFloor = null,
        float shakePhase = 0f,
        bool physicalPresentation = false,
        float angularVelocity = 0f,
        Action<DanmakuBullet>? onLaunch = null)
    {
        var size = new Vector2(extentPx, extentPx);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size * HitboxScale,
            TexturePath = TexturePath,
            GrazePoints = 0f,
            Indestructible = true,
            Damage = damage,
            DamageSource = damageSource,
            OutOfBoundsFadeSeconds = null,
            RotationRadians = rotation,
            RubbleRuntime = new DanmakuCeremonialBeastRubbleRuntime
            {
                FollowsWorld = followsWorld,
                AnchorX = center.X,
                EntryCamXDr = entryCamXDr,
                CenterY = center.Y,
                VelocityY = velocityY,
                Gravity = gravity,
                Breakable = breakable,
                Frame = Mathf.Clamp(frame, 0, FrameCount - 1),
                Waiting = waiting,
                HangSec = hangSec,
                RestY = restY,
                RemoveOnFloor = removeOnFloor,
                OnFloor = onFloor,
                Group = group,
                ShakePhase = shakePhase,
                PhysicalPresentation = physicalPresentation,
                AngularVelocity = angularVelocity,
                OnLaunch = onLaunch,
            },
        };
    }

    internal static Vector2 Center(DanmakuBullet bullet) => bullet.Position + bullet.VisualSize * 0.5f;

    internal static void QueueRise(DanmakuBullet bullet, float apexY, float gravity, float apexTime)
    {
        if (bullet.RubbleRuntime is not { } rt)
            return;
        rt.Gravity = gravity;
        rt.VelocityY = -Mathf.Sqrt(2f * gravity * Mathf.Max(1f, rt.CenterY - apexY));
        rt.LaunchDelaySec = Mathf.Max(0f, apexTime + rt.VelocityY / gravity);
        rt.LaunchQueued = true;
    }

    /// <summary>从顶边真正向下脱落；高处的石头稍晚松动，不用向上的初速拖延到达时间。</summary>
    internal static void QueueDrop(DanmakuBullet bullet, float gravity, float initialSpeed, float landingTime)
    {
        if (bullet.RubbleRuntime is not { RestY: float rest } rt)
            return;
        var distance = Mathf.Max(0f, rest - rt.CenterY);
        rt.Gravity = gravity;
        rt.VelocityY = Mathf.Max(0f, initialSpeed);
        var flight = (Mathf.Sqrt(rt.VelocityY * rt.VelocityY + 2f * gravity * distance) - rt.VelocityY) / gravity;
        rt.LaunchDelaySec = Mathf.Max(0f, landingTime - flight);
        rt.LaunchQueued = true;
    }

    /// <summary>可击碎的碎石在冲刺中碰到不扣血，留给招式击碎。</summary>
    internal static bool CanDamage(DanmakuBullet bullet) =>
        bullet.Damage > 0
        && !(bullet.RubbleRuntime is { Breakable: true } && DanmakuOrangeSoulGameplay.IsDashing);

    /// <summary>返回 true 表示该删了。</summary>
    internal static bool TickMotion(DanmakuBullet bullet, float delta, Rect2 bounds)
    {
        var rt = bullet.RubbleRuntime;
        if (rt == null)
            return true;

        var frozen = DanmakuOrangeSoulGameplay.IsFrozen;
        var dt = frozen ? 0f : delta;
        rt.Elapsed += dt;
        if (rt.Elapsed > LifetimeSec)
            return true;

        var motionDt = dt;
        var launched = false;
        if (rt.Waiting && rt.LaunchQueued && dt > 0f)
        {
            rt.LaunchDelaySec -= dt;
            if (rt.LaunchDelaySec <= 0f)
            {
                motionDt = Mathf.Min(dt, -rt.LaunchDelaySec);
                rt.Waiting = false;
                rt.LaunchQueued = false;
                launched = true;
            }
        }

        if (!rt.Waiting && !rt.Landed && motionDt > 0f)
            Integrate(bullet, rt, motionDt);

        if (rt.PhysicalPresentation && !rt.Waiting)
        {
            rt.MotionAge += motionDt;
            if (rt.Landed)
                rt.LandingAge += motionDt;
            else
                bullet.RotationRadians += rt.AngularVelocity * motionDt * (rt.Hanging ? 0.25f : 1f);
        }

        var x = rt.AnchorX;
        if (rt.FollowsWorld)
            x += (DanmakuOrangeSoulGameplay.VisualFakeCamXDr - rt.EntryCamXDr) * DanmakuOrangeSoulAssets.PixelScale;
        if (rt.Waiting)
            x += Mathf.Sin(rt.Elapsed * ShakeOmega + rt.ShakePhase) * ShakeAmpPx;

        var half = bullet.VisualSize * 0.5f;
        bullet.Position = new Vector2(x, rt.CenterY) - half;
        if (launched)
            rt.OnLaunch?.Invoke(bullet);

        if (rt.RemoveOnFloor && rt.VelocityY > 0f && rt.CenterY + half.Y * HitboxScale >= bounds.End.Y)
        {
            rt.OnFloor?.Invoke(bullet);
            return true;
        }

        if (rt.FollowsWorld && x + half.X < bounds.Position.X - 80f)
            return true;

        return rt.VelocityY > 0f && !rt.Landed && rt.CenterY - half.Y > bounds.End.Y + 40f;
    }

    private static void Integrate(DanmakuBullet bullet, DanmakuCeremonialBeastRubbleRuntime rt, float dt)
    {
        if (rt.Hanging)
        {
            rt.HangSec -= dt;
            if (rt.HangSec > 0f)
                return;

            rt.Hanging = false;
            rt.HangSec = 0f;
        }

        var before = rt.VelocityY;
        rt.VelocityY += rt.Gravity * dt;
        if (rt.HangSec > 0f && before < 0f && rt.VelocityY >= 0f && rt.Gravity > 0f)
        {
            // 兼容需要顶点停顿的单块碎石；踩踏列现在使用各自连续的抛物线。
            rt.CenterY -= before * before / (2f * rt.Gravity);
            rt.VelocityY = 0f;
            rt.Hanging = true;
            return;
        }

        rt.CenterY += (before + rt.VelocityY) * 0.5f * dt;
        if (rt.RestY is float rest && rt.VelocityY > 0f && rt.CenterY >= rest)
        {
            rt.CenterY = rest;
            rt.VelocityY = 0f;
            rt.Landed = true;
            rt.OnFloor?.Invoke(bullet);
        }
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var center = Center(bullet);
        return new Rect2(center - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        // Control 原点会被吸到整像素，碎石落得快时一顿一顿。图挂在 Node2D 上保留小数位置。
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = Vector2.Zero,
            Position = Vector2.Zero,
            ZIndex = 1,
            ClipContents = false,
        };

        var motion = new Node2D { Name = "Motion", TextureFilter = CanvasItem.TextureFilterEnum.Linear };
        node.AddChildSafely(motion);
        var rt = data.RubbleRuntime;
        var texture = FrameTexture(rt?.Frame ?? 0);
        if (texture != null)
        {
            motion.AddChildSafely(new Sprite2D
            {
                Name = "Sprite",
                Texture = texture,
                Centered = true,
                TextureFilter = CanvasItem.TextureFilterEnum.Linear,
                Material = rt is { Breakable: true } ? DashableMaterial() : null,
            });
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = Vector2.Zero;
        if (node.GetNodeOrNull<Node2D>("Motion") is not { } motion)
            return;

        motion.Position = Center(data);
        motion.Rotation = data.RotationRadians;
        if (data.RubbleRuntime is { PhysicalPresentation: true } rt)
        {
            if (rt.Waiting)
            {
                // 从框外被震出来，迅速露头后回落到预告高度，避免整列凭空出现。
                var outward = rt.RestY.HasValue ? -1f : 1f;
                var entry = 14f * Mathf.Exp(-rt.Elapsed * 32f)
                            - 4f * Mathf.Sin(rt.Elapsed * 28f) * Mathf.Exp(-rt.Elapsed * 12f);
                motion.Position += new Vector2(0f, outward * entry);
                motion.Rotation += Mathf.Sin(rt.Elapsed * ShakeOmega + rt.ShakePhase) * 0.035f;
            }
            else if (rt.Landed)
            {
                var settle = Mathf.Exp(-rt.LandingAge * 14f);
                motion.Position += new Vector2(0f, -Mathf.Abs(Mathf.Sin(rt.LandingAge * 24f)) * 7f * settle);
                motion.Rotation += Mathf.Sin(rt.LandingAge * 30f + rt.ShakePhase) * 0.1f * settle;
            }
            else
            {
                // 每块有自己的轻微横向翻摆，主轨迹仍沿原来的抛物线走。
                var tumble = Mathf.Min(1f, rt.MotionAge * 12f);
                motion.Position += new Vector2(Mathf.Sin(rt.MotionAge * 13f + rt.ShakePhase) * 3f * tumble, 0f);
            }
        }
        if (motion.GetNodeOrNull<Sprite2D>("Sprite") is { } sprite && sprite.Texture != null)
        {
            var tex = sprite.Texture.GetSize();
            var side = Mathf.Max(1f, Mathf.Max(tex.X, tex.Y));
            sprite.Scale = Vector2.One * (data.VisualSize.X / side);
        }
    }

    internal static AtlasTexture? FrameTexture(int frame)
    {
        frame = Mathf.Clamp(frame, 0, FrameCount - 1);
        if (Frames[frame] is { } cached && GodotObject.IsInstanceValid(cached))
            return cached;

        if (!ResourceLoader.Exists(TexturePath))
            return null;

        var atlas = GD.Load<Texture2D>(TexturePath);
        if (atlas == null)
            return null;

        var height = atlas.GetSize().Y;
        var texture = new AtlasTexture
        {
            Atlas = atlas,
            Region = new Rect2(frame * FrameWidthPx, 0f, FrameWidthPx, height),
        };
        Frames[frame] = texture;
        return texture;
    }

    private static ShaderMaterial DashableMaterial()
    {
        if (_dashable == null || !GodotObject.IsInstanceValid(_dashable))
            _dashable = DanmakuCeremonialBeastRig.CreateDashableFogMaterial();
        return _dashable;
    }
}
