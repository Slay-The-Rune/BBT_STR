using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 红宝石劫掠者弹：挥舞用 <c>spr_ruby_axe_handled</c>（<c>obj_axebullet</c> 初速、向右重力和三帧一转），
/// 显示按原像素放大 4 倍。大力挥舞用 <c>spr_whiteax2</c> 两帧。
/// 拳头用 <c>spr_ruby_fist</c>，同样放大到能看清拳形。弩箭仍是色块占位，命中不消失，可消可擦，并跨回合留在框上。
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
    /// 实测续锁的显示倍率。现装机是原像素 1 倍；先到 2 倍，再至少放大约一倍，
    /// 也就是相对原像素 4 倍（建议落在 3～4 倍）。判定用同一倍率，不另缩一圈。
    /// </summary>
    internal const float PlaytestDisplayScale = 4f;

    internal const float BoltSpeed = 1100f;

    private static readonly Color Steel = new("d7dde6");

    private static readonly Color Skin = new("f0c2a0");

    private static readonly Color SkinShade = new("c4846a");

    private static readonly Color Shaft = new("6b4428");

    private static readonly Color Fletch = new("c42838");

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
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = data.VisualSize,
                CustomMinimumSize = data.VisualSize,
            });
        }
        else if (data.TypeId == FistTypeId)
            AddFistArt(node);
        else if (data.TypeId == BoltTypeId)
            AddBoltArt(node);

        return node;
    }

    /// <summary>
    /// <c>obj_axebullet</c> Create：<c>hspeed = -7.6 - random(1.5)</c>，<c>vspeed = -2 + random(4)</c>，
    /// <c>gravity = 0.13</c>，<c>gravity_direction = 0</c>（加速度朝 +X）。
    /// 比例与骑士齿弹相同：像素/帧 × <see cref="SwingLogicFps"/> × <paramref name="spatialScale"/>。
    /// </summary>
    internal static DanmakuBullet CreateSwingAxe(Vector2 center, float spatialScale, float destroyX, int damage)
    {
        var visual = new Vector2(32f, 30f) * PlaytestDisplayScale;
        var bullet = Create(
            SwingAxeTypeId,
            visual,
            new Vector2(22f, 20f) * PlaytestDisplayScale,
            damage,
            graze: 2f,
            indestructible: false,
            DanmakuBulletAssets.RubyRaiderHandledAxe);
        var scale = spatialScale;
        var hDr = -7.6f - Random.Shared.NextSingle() * 1.5f;
        var vDr = -2f + Random.Shared.NextSingle() * 4f;
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.Velocity = new Vector2(hDr, vDr) * SwingLogicFps * scale;
        runtime.Gravity = 0.13f * SwingLogicFps * SwingLogicFps * scale;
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
        runtime.PhaseDuration = 0.42f;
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
        // 贴图 30×22，指节朝左。放大后长边约 120，拳形能看清；判定跟贴图一样大。
        var visual = new Vector2(30f, 22f) * PlaytestDisplayScale;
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
        // 指节沿贴图长边。整只拳先停在框外，再在大约 0.42 秒里穿过去。
        var lead = visual.X * 0.5f + 8f;
        runtime.FistSpeed = (box.Size.Y + lead + 10f) / 0.42f;
        var y = fromAbove ? box.Position.Y - lead : box.Position.Y + box.Size.Y + lead;
        SetPose(bullet, new Vector2(columnCenterX, y), FistRotation(runtime.Direction));
        return bullet;
    }

    /// <summary>
    /// 贴图指节朝左（-X）。Godot 正角度顺时针，和 <see cref="Vector2.Angle"/> 一致，
    /// 所以再加 π，指节才顺着击打方向。
    /// </summary>
    private static float FistRotation(Vector2 direction) => direction.Angle() + Mathf.Pi;

    internal static DanmakuBullet CreateBolt(Vector2 from, Vector2 stickPoint, int damage)
    {
        var visual = new Vector2(34f, 12f);
        var bullet = Create(BoltTypeId, visual, new Vector2(28f, 8f), damage, graze: 3f, indestructible: false);
        var runtime = bullet.RubyRaiderRuntime!;
        runtime.StickPoint = stickPoint;
        runtime.BoltSpeed = BoltSpeed;
        var delta = stickPoint - from;
        SetPose(bullet, from, delta.LengthSquared() > 1f ? delta.Angle() : 0f);
        return bullet;
    }

    internal static DanmakuBullet CreateStuckBolt(
        Vector2 center,
        float rotation,
        Vector2 visualSize,
        Vector2 hitboxSize,
        int damage,
        float graze,
        MonsterModel? source)
    {
        var bullet = Create(BoltTypeId, visualSize, hitboxSize, damage, graze, indestructible: false);
        bullet.DamageSource = source;
        bullet.RubyRaiderRuntime!.Stuck = true;
        SetPose(bullet, center, rotation);
        return bullet;
    }

    internal static DanmakuBullet CreateDash(Vector2 center, float rotation, int damage)
    {
        var bullet = Create(DashTypeId, new Vector2(64f, 22f), new Vector2(64f, 22f), damage, graze: 2f, indestructible: true);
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
        if (runtime.Phase >= 3)
            return true;

        runtime.PhaseTime += delta;
        var u = runtime.PhaseDuration <= 0f
            ? 1f
            : Mathf.Clamp(runtime.PhaseTime / runtime.PhaseDuration, 0f, 1f);
        var shaped = runtime.Phase == 2 ? u * u : Mathf.SmoothStep(0f, 1f, u);
        var pos = runtime.PhaseFrom.Lerp(runtime.PhaseTo, shaped);
        var rotFrom = runtime.Phase == 2 ? runtime.RotLift : runtime.RotEnter;
        var rotTo = runtime.Phase switch
        {
            0 => runtime.RotEnter,
            1 => runtime.RotLift,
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
            runtime.PhaseDuration = 0.36f;
        }
        else if (runtime.Phase == 2)
        {
            runtime.PhaseTo = runtime.SlamTo;
            runtime.PhaseDuration = 0.13f;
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
                    runtime.FromAbove ? 46f : -46f);
            }
        }

        return runtime.FromAbove ? next.Y > bottom + 10f : next.Y < top - 10f;
    }

    private static bool TickBolt(DanmakuBullet bullet, DanmakuRubyRaiderRuntime runtime, float delta)
    {
        if (runtime.Stuck)
            return false;

        var toTarget = runtime.StickPoint - runtime.Center;
        var distance = toTarget.Length();
        var step = runtime.BoltSpeed * delta;
        if (distance <= 6f || step >= distance)
        {
            runtime.Stuck = true;
            SetPose(bullet, runtime.StickPoint, bullet.RotationRadians);
            return false;
        }

        SetPose(bullet, runtime.Center + toTarget / distance * step, toTarget.Angle());
        return false;
    }

    private static void ShakeSlam(bool strong)
    {
        if (strong)
        {
            NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Normal, 90f);
            NGame.Instance?.DoHitStop(ShakeStrength.Weak, ShakeDuration.Short);
            return;
        }

        NGame.Instance?.ScreenShake(ShakeStrength.Medium, ShakeDuration.Short, 90f);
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

    /// <summary>贴图还没装上时，按子弹尺寸画一只朝右的拳，避免缩回左上角的小色块。</summary>
    private static void AddFistArt(Control root)
    {
        var size = root.Size;
        if (size.X < 1f || size.Y < 1f)
            size = new Vector2(30f, 22f) * PlaytestDisplayScale;

        Rect(root, new Vector2(size.X * 0.08f, size.Y * 0.22f), new Vector2(size.X * 0.78f, size.Y * 0.62f), Skin);
        Rect(root, new Vector2(size.X * 0.62f, size.Y * 0.12f), new Vector2(size.X * 0.28f, size.Y * 0.76f), SkinShade);
        Rect(root, new Vector2(size.X * 0.12f, size.Y * 0.08f), new Vector2(size.X * 0.12f, size.Y * 0.28f), SkinShade);
        Rect(root, new Vector2(size.X * 0.28f, size.Y * 0.02f), new Vector2(size.X * 0.12f, size.Y * 0.26f), SkinShade);
        Rect(root, new Vector2(size.X * 0.44f, size.Y * 0.06f), new Vector2(size.X * 0.12f, size.Y * 0.24f), SkinShade);
    }

    private static void AddBoltArt(Control root)
    {
        Rect(root, new Vector2(8f, 4f), new Vector2(18f, 4f), Shaft);
        Rect(root, new Vector2(24f, 2f), new Vector2(8f, 8f), Steel);
        Rect(root, new Vector2(2f, 2f), new Vector2(8f, 3f), Fletch);
        Rect(root, new Vector2(2f, 7f), new Vector2(8f, 3f), Fletch);
    }

    private static void Rect(Control parent, Vector2 position, Vector2 size, Color color) =>
        parent.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = position,
            Size = size,
            Color = color,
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
                record.Source);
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
            });
        });

        Records.Clear();
        Records.AddRange(next);
    }
}
