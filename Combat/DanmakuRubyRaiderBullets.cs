using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 红宝石劫掠者弹。挥舞用 <c>spr_ruby_axe_handled</c>：<c>obj_axebullet</c> 的向左初速、向右重力和每 3 帧 45°。
/// 贴图按原像素放大 4 倍画出（Susie Create 是 2 倍，那一档在这框里比心还小）。判定跟放大走。
/// 大力挥舞用 <c>spr_whiteax2</c> 两帧。拳头用 <c>spr_ruby_fist</c>（底已是透明，黑边是拳的描边），比斧再大一档，穿过框更慢。
/// 弩箭用提亮后的原版 <c>arrow</c>（<c>ruby_raider_bolt.png</c>），命中不消失，可消可擦，插在框上并跨回合留下。
/// </summary>
internal static class DanmakuRubyRaiderBullets
{
    internal const string SwingAxeTypeId = "ruby_raider_swing_axe";

    internal const string HeavyAxeTypeId = "ruby_raider_heavy_axe";

    internal const string FistTypeId = "ruby_raider_fist";

    internal const string BoltTypeId = "ruby_raider_bolt";

    internal const string DashTypeId = "ruby_raider_dash";

    /// <summary>Deltarune 房间速度。位移按帧值乘这个数，再乘框高比例，得到像素/秒。</summary>
    internal const float SwingLogicFps = 30f;

    /// <summary>
    /// 原像素 4 倍，落在 3～4 倍里，用来换掉 Susie Create 的 2 倍观感。
    /// 必须配 <see cref="TextureRect.StretchModeEnum.Scale"/>，否则贴图仍按 32×30 画在控件左上角。
    /// </summary>
    internal const float SpriteScale = 4f;

    internal const float BoltSpeed = 780f;

    /// <summary>
    /// 图集附件 48×38。按 2.5 倍最近邻画出（120×95，斜向箭身大约 150px），比 40px 的心长，插在框上能看清尖。
    /// 斧仍用 <see cref="SpriteScale"/>，拳用 <see cref="FistSpriteScale"/>。
    /// </summary>
    private const float BoltSpriteScale = 2.5f;

    private const float BoltNativeWidth = 48f;

    private const float BoltNativeHeight = 38f;

    /// <summary>
    /// 尖像素在左下 (0,37)，箭尾在右上 (47,1)。相对贴图中心 (24,19) 的本地偏移，未缩放。
    /// </summary>
    private static readonly Vector2 BoltTipLocal = new(-24f, 18f);

    /// <summary>插框时让尖落到瞄准点，箭身留在来路上。</summary>
    private static float BoltTipLead => BoltTipLocal.Length() * BoltSpriteScale;

    /// <summary>
    /// 拳比斧的 4 倍再大一档。30×22 乘 4.75 大约 142×104，判定跟贴图一起长。
    /// </summary>
    private const float FistSpriteScale = 4.75f;

    private static readonly Color Skin = new("f0c2a0");

    private static readonly Color SkinShade = new("c4846a");

    internal static bool IsRuby(string typeId) =>
        typeId is SwingAxeTypeId or HeavyAxeTypeId or FistTypeId or BoltTypeId or DashTypeId;

    internal static bool PersistsOnSoulHit(DanmakuBullet bullet) => bullet.TypeId == BoltTypeId;

    internal static void OnSoulHit(DanmakuBullet bullet, ulong playerNetId)
    {
        if (bullet.TypeId != FistTypeId || bullet.RubyRaiderRuntime is not { } runtime)
            return;

        DanmakuRubyRaiderSoulStun.Apply(playerNetId, runtime.Direction, runtime.Center);
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var center = bullet.RubyRaiderRuntime?.Center ?? bullet.Position + bullet.VisualSize * 0.5f;
        return DanmakuRotatedHitbox.GetEnclosingAabb(center, bullet.HitboxSize, bullet.RotationRadians);
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;

        var pivot = data.RubyRaiderRuntime?.Pivot ?? data.VisualSize * 0.5f;
        node.Position = data.Position;
        node.PivotOffset = pivot;
        node.Rotation = data.RotationRadians;
        node.Size = data.VisualSize;
        if (node.GetNodeOrNull<TextureRect>("Sprite") is { } sprite)
        {
            sprite.StretchMode = TextureRect.StretchModeEnum.Scale;
            sprite.Size = data.VisualSize;
        }
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        if (data.TypeId == DashTypeId)
        {
            return new Control
            {
                Name = "RubyDashHitbox",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
        }

        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = data.VisualSize,
            CustomMinimumSize = data.VisualSize,
            PivotOffset = data.RubyRaiderRuntime?.Pivot ?? data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

        if (!string.IsNullOrEmpty(data.TexturePath) && ResourceLoader.Exists(data.TexturePath))
        {
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = GD.Load<Texture2D>(data.TexturePath),
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = data.VisualSize,
                CustomMinimumSize = data.VisualSize,
            });
        }
        else if (data.TypeId == FistTypeId)
            AddFistArt(node);

        return node;
    }

    /// <summary>
    /// <c>obj_axebullet</c> Create：<c>hspeed = -7.6 - random(1.5)</c>，<c>vspeed = -2 + random(4)</c>，
    /// <c>gravity = 0.13</c>，<c>gravity_direction = 0</c>（加速度朝 +X）。
    /// 比例与骑士齿弹相同：像素/帧 × <see cref="SwingLogicFps"/> × <paramref name="spatialScale"/>。
    /// </summary>
    internal static DanmakuBullet CreateSwingAxe(Vector2 center, float spatialScale, float destroyX, int damage)
    {
        var visual = new Vector2(32f, 30f) * SpriteScale;
        // 不透明区域约 31×23，判定贴着斧刃，不把四周空像素算进去，也不缩成看不见的一小块。
        var bullet = Create(
            SwingAxeTypeId,
            visual,
            new Vector2(31f, 23f) * SpriteScale,
            damage,
            graze: 2f,
            indestructible: false,
            DanmakuBulletAssets.RubyRaiderHandledAxe);
        var scale = spatialScale;
        var time = DanmakuRubyRaiderPace.SwingTimeScale;
        var hDr = -7.6f - Random.Shared.NextSingle() * 1.5f;
        var vDr = -2f + Random.Shared.NextSingle() * 4f;
        var runtime = bullet.RubyRaiderRuntime!;
        // 速度 ×k、重力 ×k²：弧线形状不动，整段飞行按 1/k 变短。
        runtime.Velocity = new Vector2(hDr, vDr) * SwingLogicFps * scale * time;
        runtime.Gravity = 0.13f * SwingLogicFps * SwingLogicFps * scale * time * time;
        runtime.DestroyX = destroyX;
        SetPose(bullet, center, 0f);
        return bullet;
    }

    /// <param name="fromLeft">左边斧用 <c>spr_whiteax2</c> 第 0 帧（刃朝右），右边用第 1 帧。</param>
    internal static DanmakuBullet CreateHeavyAxe(
        Vector2 start,
        Vector2 enter,
        Vector2 lift,
        Vector2 slam,
        int damage,
        bool fromLeft,
        bool strongShake,
        bool shakes)
    {
        var visual = new Vector2(190f, 80f);
        var bullet = Create(
            HeavyAxeTypeId,
            visual,
            new Vector2(112f, 64f),
            damage,
            graze: 2f,
            indestructible: false,
            fromLeft
                ? DanmakuBulletAssets.RubyRaiderWhiteAx2Frame0
                : DanmakuBulletAssets.RubyRaiderWhiteAx2Frame1);
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.Pivot = fromLeft ? new Vector2(76.5f, 39.5f) : new Vector2(112.5f, 39.5f);
        runtime.Heavy = true;
        runtime.PhaseFrom = start;
        runtime.PhaseTo = enter;
        runtime.PhaseDuration = DanmakuRubyRaiderPace.HeavyEnterSeconds;
        runtime.PeakHoldSeconds = DanmakuRubyRaiderPace.HeavyPeakSeconds;
        runtime.LiftTo = lift;
        runtime.SlamTo = slam;
        runtime.StrongShake = strongShake;
        runtime.Shakes = shakes;
        // 贴图刃口朝下。进场转到朝内，抬起转到朝上，落下再转到朝下。
        runtime.RotEnter = fromLeft ? -Mathf.Pi * 0.5f : Mathf.Pi * 0.5f;
        runtime.RotLift = fromLeft ? -Mathf.Pi : Mathf.Pi;
        runtime.RotSlam = fromLeft ? -Mathf.Tau : Mathf.Tau;
        SetPose(bullet, start, runtime.RotEnter);
        return bullet;
    }

    internal static DanmakuBullet CreateFist(Rect2 box, float columnCenterX, bool fromAbove, int damage)
    {
        // 贴图 30×22，指节朝左。按 <see cref="FistSpriteScale"/> 放大，判定跟贴图一样大。
        var visual = new Vector2(30f, 22f) * FistSpriteScale;
        var bullet = Create(
            FistTypeId,
            visual,
            visual,
            damage,
            graze: 2f,
            indestructible: true,
            DanmakuBulletAssets.RubyRaiderFist);
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.Box = box;
        runtime.FromAbove = fromAbove;
        runtime.Direction = fromAbove ? Vector2.Down : Vector2.Up;
        // 先在框外露出来并往后收一截，再打穿。击打本身短于蓄力，能看清但不拖。
        var lead = visual.X * 0.5f + 8f;
        var y = fromAbove ? box.Position.Y - lead : box.Position.Y + box.Size.Y + lead;
        var origin = new Vector2(columnCenterX, y);
        runtime.WindupOrigin = origin;
        runtime.WindupSeconds = DanmakuRubyRaiderPace.BeatWindupSeconds;
        runtime.StrikeSeconds = DanmakuRubyRaiderPace.BeatStrikeSeconds;
        runtime.Pullback = 22f;
        var exitY = fromAbove ? box.Position.Y + box.Size.Y + 10f : box.Position.Y - 10f;
        var pulled = origin - runtime.Direction * runtime.Pullback;
        var travel = Mathf.Abs(exitY - pulled.Y);
        runtime.FistSpeed = travel / Mathf.Max(0.05f, runtime.StrikeSeconds);
        SetPose(bullet, origin, FistRotation(runtime.Direction));
        return bullet;
    }

    /// <summary>
    /// 贴图指节朝左（-X）。Godot 正角度顺时针，和 <see cref="Vector2.Angle"/> 一致，
    /// 所以再加 π，指节才顺着击打方向。
    /// </summary>
    private static float FistRotation(Vector2 direction) => direction.Angle() + Mathf.Pi;

    internal static DanmakuBullet CreateBolt(Vector2 from, Vector2 stickPoint, int damage)
    {
        var visual = new Vector2(BoltNativeWidth, BoltNativeHeight) * BoltSpriteScale;
        // 箭身斜跨整张图，尖在角上。判定跟贴图，飞和插上都能碰到尖。
        var hitbox = visual;
        var bullet = Create(
            BoltTypeId,
            visual,
            hitbox,
            damage,
            graze: 3f,
            indestructible: false,
            DanmakuBulletAssets.RubyRaiderBolt);
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.StickPoint = stickPoint;
        runtime.BoltSpeed = BoltSpeed;
        SetPose(bullet, from, BoltRotation(stickPoint - from));
        return bullet;
    }

    /// <summary>
    /// 贴图尖的本地角是 <see cref="BoltTipLocal"/> 的 <c>Angle</c>（左下，不是正左）。
    /// 减去这个角之后，尖才沿着飞行方向。Godot 正角度顺时针，和 <see cref="Vector2.Angle"/> 一致。
    /// </summary>
    private static float BoltRotation(Vector2 direction) =>
        (direction.LengthSquared() > 1f ? direction.Angle() : 0f) - BoltTipLocal.Angle();

    internal static DanmakuBullet CreateStuckBolt(
        Vector2 center,
        float rotation,
        Vector2 visualSize,
        Vector2 hitboxSize,
        int damage,
        float graze,
        MonsterModel? source,
        string? texturePath = null)
    {
        var bullet = Create(
            BoltTypeId,
            visualSize,
            hitboxSize,
            damage,
            graze,
            indestructible: false,
            BoltTexture(texturePath));
        bullet.DamageSource = source;
        bullet.RubyRaiderRuntime!.Stuck = true;
        SetPose(bullet, center, rotation);
        return bullet;
    }

    /// <summary>
    /// 插上和下一场嵌回都用发射时的 <c>ruby_raider_bolt</c>。空路径不能再靠手绘箭身，否则复原箭隐形。
    /// </summary>
    internal static string BoltTexture(string? texturePath) =>
        string.IsNullOrEmpty(texturePath) ? DanmakuBulletAssets.RubyRaiderBolt : texturePath;

    internal static DanmakuBullet CreateDash(Vector2 center, float rotation, int damage)
    {
        var bullet = Create(DashTypeId, new Vector2(140f, 56f), new Vector2(140f, 56f), damage, graze: 2f, indestructible: true);
        SetPose(bullet, center, rotation);
        return bullet;
    }

    /// <summary>返回 true 表示该弹本帧应离开弹场。</summary>
    internal static bool Tick(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.RubyRaiderRuntime;
        if (runtime == null)
            return true;

        if (bullet.TypeId == SwingAxeTypeId)
            return TickSwing(bullet, runtime, delta);

        if (bullet.TypeId == HeavyAxeTypeId)
            return TickHeavy(bullet, runtime, delta);

        if (bullet.TypeId == FistTypeId)
            return TickFist(bullet, runtime, delta);

        if (bullet.TypeId == BoltTypeId)
            return TickBolt(bullet, runtime, delta);

        return bullet.Consumed;
    }

    internal static void SetPose(DanmakuBullet bullet, Vector2 center, float rotation)
    {
        var pivot = bullet.RubyRaiderRuntime?.Pivot ?? Vector2.Zero;
        if (pivot == Vector2.Zero)
            pivot = bullet.VisualSize * 0.5f;

        bullet.Position = center - pivot;
        bullet.RotationRadians = rotation;
        if (bullet.RubyRaiderRuntime is { } runtime)
        {
            runtime.Center = center;
            runtime.Rotation = rotation;
        }
    }

    /// <summary>GameMaker <c>image_angle += 45</c> 是屏幕逆时针。Godot 正角度顺时针，所以这里减。</summary>
    private const float SwingSpinRadians = -Mathf.Pi * 0.25f;

    /// <summary><c>obj_axebullet</c> Step：未抓住时每 3 帧转一次。本弹幕没有抓住。</summary>
    private const float SwingSpinSeconds = 3f / SwingLogicFps;

    private static bool TickSwing(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (delta < 0f)
            delta = 0f;

        // 与 GM 末步相同：先把重力加进速度，再用新速度位移。重力只在 +X。
        runtime.Velocity += new Vector2(runtime.Gravity, 0f) * delta;
        var next = runtime.Center + runtime.Velocity * delta;
        runtime.SpinTime += delta;
        var rotation = runtime.Rotation;
        while (runtime.SpinTime >= SwingSpinSeconds)
        {
            runtime.SpinTime -= SwingSpinSeconds;
            rotation += SwingSpinRadians;
        }

        SetPose(bullet, next, rotation);
        return next.X >= runtime.DestroyX;
    }

    private static bool TickHeavy(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (runtime.Phase >= 4)
            return true;

        runtime.PhaseTime += delta;
        var u = runtime.PhaseDuration <= 0f
            ? 1f
            : Mathf.Clamp(runtime.PhaseTime / runtime.PhaseDuration, 0f, 1f);
        var shaped = runtime.Phase == 3 ? u * u : Mathf.SmoothStep(0f, 1f, u);
        var pos = runtime.PhaseFrom.Lerp(runtime.PhaseTo, shaped);
        if (runtime.StrongShake)
        {
            runtime.ShakeTime += delta;
            var amp = runtime.Phase == 3 ? 7f : 3f;
            pos += new Vector2(
                Mathf.Sin(runtime.ShakeTime * 22f) * amp,
                Mathf.Sin(runtime.ShakeTime * 31f + 1.2f) * amp * 0.55f);
        }
        var rotFrom = runtime.Phase is 0 or 1 ? runtime.RotEnter : runtime.RotLift;
        var rotTo = runtime.Phase switch
        {
            0 => runtime.RotEnter,
            1 or 2 => runtime.RotLift,
            _ => runtime.RotSlam,
        };
        SetPose(bullet, pos, Mathf.Lerp(rotFrom, rotTo, shaped));

        if (u < 1f)
            return false;

        runtime.Phase++;
        runtime.PhaseTime = 0f;
        runtime.PhaseFrom = runtime.PhaseTo;
        if (runtime.Phase == 1)
        {
            runtime.PhaseTo = runtime.LiftTo;
            runtime.PhaseDuration = DanmakuRubyRaiderPace.HeavyLiftSeconds;
        }
        else if (runtime.Phase == 2)
        {
            runtime.PhaseTo = runtime.LiftTo;
            runtime.PhaseDuration = runtime.PeakHoldSeconds;
        }
        else if (runtime.Phase == 3)
        {
            runtime.PhaseTo = runtime.SlamTo;
            runtime.PhaseDuration = DanmakuRubyRaiderPace.HeavySlamSeconds;
            if (runtime.Shakes)
                ShakeSlam(runtime.StrongShake);
        }
        else
        {
            return true;
        }

        return false;
    }

    private static bool TickFist(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (!runtime.WindupDone)
        {
            runtime.PhaseTime += delta;
            var wind = runtime.WindupSeconds <= 0f
                ? 1f
                : Mathf.Clamp(runtime.PhaseTime / runtime.WindupSeconds, 0f, 1f);
            var pulled = runtime.WindupOrigin - runtime.Direction * runtime.Pullback * Mathf.SmoothStep(0f, 1f, wind);
            SetPose(bullet, pulled, FistRotation(runtime.Direction));
            if (wind < 1f)
                return false;

            runtime.WindupDone = true;
            runtime.PhaseTime = 0f;
        }

        var previous = runtime.Center;
        var next = previous + runtime.Direction * runtime.FistSpeed * delta;
        SetPose(bullet, next, FistRotation(runtime.Direction));

        var box = runtime.Box;
        var top = box.Position.Y;
        var bottom = box.Position.Y + box.Size.Y;
        if (!runtime.Shifted)
        {
            var near = runtime.FromAbove ? top : bottom;
            var crossed = runtime.FromAbove
                ? previous.Y < near && next.Y >= near
                : previous.Y > near && next.Y <= near;
            if (crossed)
            {
                runtime.Shifted = true;
                DanmakuArenaShift.ApplyVerticalShift(
                    DanmakuArenaHost.Arena,
                    runtime.FromAbove ? 62f : -62f);
            }
        }

        return runtime.FromAbove ? next.Y > bottom + 10f : next.Y < top - 10f;
    }

    private static bool TickBolt(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (runtime.Stuck)
            return false;

        var toTip = runtime.StickPoint - runtime.Center;
        if (toTip.LengthSquared() < 1f)
        {
            runtime.Stuck = true;
            return false;
        }

        var dir = toTip / toTip.Length();
        var park = runtime.StickPoint - dir * BoltTipLead;
        var toPark = park - runtime.Center;
        var distance = toPark.Length();
        var step = runtime.BoltSpeed * delta;
        if (distance <= 6f || step >= distance)
        {
            runtime.Stuck = true;
            SetPose(bullet, park, BoltRotation(dir));
            return false;
        }

        SetPose(bullet, runtime.Center + toPark / distance * step, BoltRotation(dir));
        return false;
    }

    private static void ShakeSlam(bool strong)
    {
        if (!strong)
        {
            NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, 90f);
            return;
        }

        NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal, 90f);
        NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
    }

    private static DanmakuBullet Create(
        string typeId,
        Vector2 visualSize,
        Vector2 hitboxSize,
        int damage,
        float graze,
        bool indestructible,
        string texturePath = "") =>
        new()
        {
            TypeId = typeId,
            Position = Vector2.Zero,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = hitboxSize,
            TexturePath = texturePath,
            GrazePoints = graze,
            Indestructible = indestructible,
            Damage = damage,
            RubyRaiderRuntime = new DanmakuRubyRaiderRuntime
            {
                Pivot = visualSize * 0.5f,
            },
        };

    /// <summary>
    /// 贴图缺失时的拳。指节朝左，和 <c>spr_ruby_fist</c> 同向，描边、指节、掌分开，不是几块色块。
    /// </summary>
    private static void AddFistArt(Control root)
    {
        var size = root.Size;
        if (size.X < 1f || size.Y < 1f)
            size = new Vector2(30f, 22f) * FistSpriteScale;

        var x = size.X;
        var y = size.Y;
        var ink = new Color("1c1a22");
        Poly(root, ink, V(x * 0.02f, y * 0.28f), V(x * 0.22f, y * 0.08f), V(x * 0.22f, y * 0.42f));
        Poly(root, ink, V(x * 0.16f, y * 0.04f), V(x * 0.40f, y * 0.0f), V(x * 0.40f, y * 0.30f), V(x * 0.16f, y * 0.28f));
        Poly(root, ink, V(x * 0.34f, y * 0.0f), V(x * 0.56f, y * 0.02f), V(x * 0.56f, y * 0.28f), V(x * 0.34f, y * 0.26f));
        Poly(root, ink, V(x * 0.50f, y * 0.06f), V(x * 0.70f, y * 0.10f), V(x * 0.70f, y * 0.34f), V(x * 0.50f, y * 0.30f));
        Poly(root, SkinShade, V(x * 0.06f, y * 0.34f), V(x * 0.20f, y * 0.16f), V(x * 0.20f, y * 0.46f));
        Poly(root, Skin, V(x * 0.18f, y * 0.10f), V(x * 0.38f, y * 0.06f), V(x * 0.38f, y * 0.32f), V(x * 0.18f, y * 0.34f));
        Poly(root, Skin, V(x * 0.36f, y * 0.06f), V(x * 0.54f, y * 0.08f), V(x * 0.54f, y * 0.32f), V(x * 0.36f, y * 0.30f));
        Poly(root, SkinShade, V(x * 0.52f, y * 0.12f), V(x * 0.66f, y * 0.16f), V(x * 0.66f, y * 0.36f), V(x * 0.52f, y * 0.34f));
        Poly(root, ink, V(x * 0.14f, y * 0.30f), V(x * 0.92f, y * 0.22f), V(x * 0.96f, y * 0.78f), V(x * 0.18f, y * 0.86f));
        Poly(root, Skin, V(x * 0.20f, y * 0.36f), V(x * 0.86f, y * 0.30f), V(x * 0.88f, y * 0.72f), V(x * 0.24f, y * 0.78f));
        Poly(root, SkinShade, V(x * 0.48f, y * 0.34f), V(x * 0.84f, y * 0.32f), V(x * 0.86f, y * 0.70f), V(x * 0.52f, y * 0.66f));
    }

    private static Vector2 V(float x, float y) => new(x, y);

    private static void Poly(Control parent, Color color, params Vector2[] points) =>
        parent.AddChildSafely(new Polygon2D
        {
            Color = color,
            Polygon = points,
        });
}

internal sealed class DanmakuRubyRaiderRuntime
{
    internal Vector2 Center;

    internal Vector2 Pivot;

    internal float Rotation;

    internal float RotEnter;

    internal float RotLift;

    internal float RotSlam;

    /// <summary>挥舞斧的像素/秒速度。重力只改 X。</summary>
    internal Vector2 Velocity;

    /// <summary>向右的加速度（像素/秒²），对应 <c>gravity_direction = 0</c>。</summary>
    internal float Gravity;

    /// <summary>中心 X 达到这条线就销毁（可玩区右缘之外）。</summary>
    internal float DestroyX;

    /// <summary>累计到 <c>3/30</c> 秒转 45°。</summary>
    internal float SpinTime;

    internal bool Heavy;

    internal int Phase;

    internal float PhaseTime;

    internal Vector2 PhaseFrom;

    internal Vector2 PhaseTo;

    internal float PhaseDuration;

    internal Vector2 LiftTo;

    internal Vector2 SlamTo;

    internal bool StrongShake;

    internal bool Shakes;

    /// <summary>抬到顶之后停住，再落下。0 表示没有这一拍。</summary>
    internal float PeakHoldSeconds;

    /// <summary>d≥1 大力挥舞时斧身自己抖，和屏幕震动叠在一起。</summary>
    internal float ShakeTime;

    internal Vector2 WindupOrigin;

    internal float WindupSeconds;

    internal float StrikeSeconds;

    internal float Pullback;

    internal bool WindupDone;

    internal Vector2 Direction;

    internal float FistSpeed;

    internal bool FromAbove;

    internal bool Shifted;

    internal Rect2 Box;

    internal Vector2 StickPoint;

    internal bool Stuck;

    internal float BoltSpeed;
}

/// <summary>插在战斗框上的弩箭。弹场清掉后仍记住，下一场弹幕再嵌回去。</summary>
internal static class DanmakuRubyRaiderBolts
{
    private sealed class StuckBolt
    {
        internal Vector2 Center;

        internal float Rotation;

        internal Vector2 VisualSize;

        internal Vector2 HitboxSize;

        internal int Damage;

        internal float Graze;

        internal MonsterModel? Source;

        /// <summary>与发射时相同，指向 <c>ruby_raider_bolt.png</c>。</summary>
        internal string TexturePath = "";
    }

    private static readonly List<StuckBolt> Records = [];

    internal static void Register() =>
        MegaCrit.Sts2.Core.Combat.CombatManager.Instance!.CombatEnded += _ => Records.Clear();

    internal static void Restore(DanmakuBulletField field)
    {
        if (Records.Count == 0)
            return;

        foreach (var record in Records)
        {
            var bullet = DanmakuRubyRaiderBullets.CreateStuckBolt(
                record.Center,
                record.Rotation,
                record.VisualSize,
                record.HitboxSize,
                record.Damage,
                record.Graze,
                record.Source,
                record.TexturePath);
            field.Spawn(bullet, record.Source);
        }
    }

    /// <summary>这场弹幕结束时以场上还在的弩箭为准。取消掉的不再留下。</summary>
    internal static void Capture(DanmakuBulletField field)
    {
        var next = new List<StuckBolt>();
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId != DanmakuRubyRaiderBullets.BoltTypeId)
                return;

            var runtime = bullet.RubyRaiderRuntime;
            if (runtime == null)
                return;

            if (!runtime.Stuck && !field.PlayableBounds.HasPoint(runtime.Center))
                return;

            next.Add(new StuckBolt
            {
                Center = runtime.Center,
                Rotation = bullet.RotationRadians,
                VisualSize = bullet.VisualSize,
                HitboxSize = bullet.HitboxSize,
                Damage = bullet.Damage,
                Graze = bullet.GrazePoints,
                Source = bullet.DamageSource,
                TexturePath = DanmakuRubyRaiderBullets.BoltTexture(bullet.TexturePath),
            });
        });

        Records.Clear();
        Records.AddRange(next);
    }
}
