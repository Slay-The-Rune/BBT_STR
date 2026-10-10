using Godot;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat;

/// <summary>
/// 沉睡 Z：对齐 Undertale <c>zzz</c>（见 <c>docs/zsleep.md</c>）—
/// 上漂+摩擦、随机横速、sin 横摆、淡入淡出；三只一组错开生成。
/// </summary>
internal static class DanmakuEffigyZSleepBullet
{
    internal const string TypeId = "effigy_z_sleep";

    internal const float DefaultGrazePoints = 1f;

    internal const int GroupSize = 3;

    /// <summary>组内第 2、3 只相对首只的生成间隔（秒）。</summary>
    internal const float GroupStaggerSeconds = 0.35f;

    /// <summary>UT 房间较小；略放大位移以适配 360px 弹场。</summary>
    private const float MotionScale = 2.5f;

    /// <summary>Undertale 步进速率（stage / 秒）。</summary>
    private const float StagesPerSecond = 30f;

    private const float CreateAlpha = 0.2f;

    private const float AlphaStep = 0.05f;

    private const float FadeInUntilStage = 40f;

    private const float FadeOutAfterStage = 50f;

    private const float BaseVspeed = -1f;

    private const float BaseFriction = 0.01f;

    private const float ImageSpeed = 0.1f;

    private const float MaxImageIndex = 2f;

    /// <summary>无多帧贴图时，用缩放近似 image_index 0→2 变大。</summary>
    private const float ScaleAtFrame0 = 0.75f;

    private const float ScaleAtFrame2 = 1.35f;

    private static readonly Vector2 FallbackVisualSize = new(26f, 29f);

    /// <summary>单只从现身到销毁的大约时长（秒）。</summary>
    internal static float ActiveLifeSeconds => 72f / StagesPerSecond;

    /// <summary>一组三只全部结束所需时长（含末只延迟）。</summary>
    internal static float GroupDurationSeconds =>
        ActiveLifeSeconds + GroupStaggerSeconds * (GroupSize - 1);

    internal static DanmakuBullet Create(Vector2 origin, int indexInGroup, Rng rng)
    {
        var clampedIndex = Math.Clamp(indexInGroup, 0, GroupSize - 1);
        var visualSize = TryGetTextureSize(DanmakuBulletAssets.EffigyZSleep) ?? FallbackVisualSize;
        var spawnDelay = clampedIndex * GroupStaggerSeconds;

        // GM: hspeed = random(1) - 0.5  → [-0.5, 0.5)
        var hspeed = (rng.NextFloat() - 0.5f) * MotionScale;
        var vspeed = BaseVspeed * MotionScale;

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = origin - visualSize * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = DanmakuBulletAssets.EffigyZSleep,
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = true,
            Damage = 0,
            EffigyZSleepRuntime = new DanmakuEffigyZSleepRuntime
            {
                Origin = origin,
                AnchorCenter = origin,
                BaseVisualSize = visualSize,
                SpawnDelay = spawnDelay,
                HSpeed = hspeed,
                VSpeed = vspeed,
                Friction = BaseFriction * MotionScale,
                Alpha = 0f,
                Scale = ScaleAtFrame0,
            },
        };
    }

    /// <summary>小像右上角锚点（Z 生成点）。</summary>
    internal static Vector2 GetAnchorAboveMini(DanmakuBullet mini)
    {
        var topRight = mini.Position + new Vector2(mini.VisualSize.X, 0f);
        var zSize = TryGetTextureSize(DanmakuBulletAssets.EffigyZSleep) ?? FallbackVisualSize;
        return topRight + new Vector2(-zSize.X * 0.15f, -zSize.Y * 0.35f);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var runtime = bullet.EffigyZSleepRuntime;
        if (runtime == null || runtime.Alpha <= 0.01f)
            return new Rect2(bullet.Position, Vector2.Zero);

        var size = runtime.BaseVisualSize * runtime.Scale;
        return new Rect2(runtime.AnchorCenter - size * 0.5f, size);
    }

    /// <summary>推进 UT 式步进；返回 true 表示应移除。</summary>
    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        if (bullet.EffigyZSleepRuntime is not { } runtime)
            return true;

        runtime.Elapsed += delta;

        if (runtime.Elapsed < runtime.SpawnDelay)
        {
            runtime.Alpha = 0f;
            runtime.AnchorCenter = runtime.Origin;
            bullet.Position = runtime.Origin - runtime.BaseVisualSize * 0.5f;
            return false;
        }

        if (!runtime.Started)
        {
            runtime.Started = true;
            runtime.Alpha = CreateAlpha;
            runtime.AnchorCenter = runtime.Origin;
            runtime.ImageSpeed = ImageSpeed;
            runtime.ImageIndex = 0f;
        }

        runtime.StageAccumulator += delta * StagesPerSecond;
        while (runtime.StageAccumulator >= 1f)
        {
            runtime.StageAccumulator -= 1f;
            if (TickUndertaleStage(runtime))
            {
                runtime.Alpha = 0f;
                return true;
            }
        }

        bullet.Position = runtime.AnchorCenter - runtime.BaseVisualSize * 0.5f;
        return false;
    }

    /// <summary>等价于 Undertale <c>zz_Step_0</c> 一帧。</summary>
    private static bool TickUndertaleStage(DanmakuEffigyZSleepRuntime runtime)
    {
        runtime.Stage += 1f;

        // 淡入：stage &lt; 40 时每帧 +0.05 直到 1
        if (runtime.Stage < FadeInUntilStage && runtime.Alpha < 1f)
            runtime.Alpha = Math.Min(1f, runtime.Alpha + AlphaStep);

        // 淡出：stage &gt; 50 时每帧 -0.05，≤0 销毁
        if (runtime.Stage > FadeOutAfterStage)
        {
            runtime.Alpha -= AlphaStep;
            if (runtime.Alpha <= 0f)
                return true;
        }

        // GM 运动：先应用速度，再摩擦；额外 x += sin(stage/8)*0.5
        runtime.AnchorCenter += new Vector2(runtime.HSpeed, runtime.VSpeed);
        runtime.AnchorCenter += new Vector2(Mathf.Sin(runtime.Stage / 8f) * 0.5f * MotionScale, 0f);
        ApplyFriction(runtime);

        // image_speed / image_index：到 2 停住；无条带时映射为缩放
        if (runtime.ImageSpeed > 0f)
        {
            runtime.ImageIndex += runtime.ImageSpeed;
            if (runtime.ImageIndex >= MaxImageIndex)
            {
                runtime.ImageIndex = MaxImageIndex;
                runtime.ImageSpeed = 0f;
            }
        }

        var frameT = runtime.ImageIndex / MaxImageIndex;
        runtime.Scale = Mathf.Lerp(ScaleAtFrame0, ScaleAtFrame2, frameT);
        return false;
    }

    private static void ApplyFriction(DanmakuEffigyZSleepRuntime runtime)
    {
        var friction = runtime.Friction;
        runtime.HSpeed = ApproachZero(runtime.HSpeed, friction);
        runtime.VSpeed = ApproachZero(runtime.VSpeed, friction);
    }

    private static float ApproachZero(float value, float friction)
    {
        if (Math.Abs(value) <= friction)
            return 0f;

        return value - Math.Sign(value) * friction;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var runtime = data.EffigyZSleepRuntime;
        var baseSize = runtime?.BaseVisualSize ?? data.VisualSize;
        var scale = runtime?.Scale ?? 1f;
        var alpha = runtime?.Alpha ?? 1f;
        var anchor = runtime?.AnchorCenter ?? (data.Position + baseSize * 0.5f);
        var pivot = baseSize * 0.5f;

        node.CustomMinimumSize = baseSize;
        node.Size = baseSize;
        node.PivotOffset = pivot;
        node.Scale = new Vector2(scale, scale);
        node.Position = anchor - pivot;
        node.Modulate = new Color(1f, 1f, 1f, alpha);
        node.Visible = alpha > 0.01f;

        if (node.GetChildCount() > 0 && node.GetChild(0) is TextureRect sprite)
        {
            sprite.Size = baseSize;
            sprite.Modulate = Colors.White;
        }
    }

    private static Vector2? TryGetTextureSize(string texturePath)
    {
        if (!ResourceLoader.Exists(texturePath))
            return null;

        return GD.Load<Texture2D>(texturePath)?.GetSize();
    }
}

internal sealed class DanmakuEffigyZSleepRuntime
{
    internal Vector2 Origin { get; init; }

    internal Vector2 AnchorCenter { get; set; }

    internal Vector2 BaseVisualSize { get; init; }

    internal float SpawnDelay { get; init; }

    internal float Elapsed { get; set; }

    internal bool Started { get; set; }

    internal float Stage { get; set; }

    internal float StageAccumulator { get; set; }

    internal float HSpeed { get; set; }

    internal float VSpeed { get; set; }

    internal float Friction { get; init; }

    internal float ImageIndex { get; set; }

    internal float ImageSpeed { get; set; }

    internal float Scale { get; set; } = 0.75f;

    internal float Alpha { get; set; }
}
