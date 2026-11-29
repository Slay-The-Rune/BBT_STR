using Godot;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace BBT_STR.Combat;

/// <summary>
/// 方柱构装体激光：原版特效绘制在战斗框前方。
/// 弹场内只做 AABB 判定，擦弹 5、不可消弹。
/// </summary>
internal static class DanmakuCubexLaserBullet
{
    internal const string TypeId = "cubex_laser";

    internal const float GrazePoints = 5f;

    // 战斗框底色为 Z=0，灵魂为 Z=2。
    private const int ForegroundZ = 1;

    /// <summary>弹场内激光厚度（与魂 16px 同级，略宽于描边）。</summary>
    internal const float ThicknessFieldPx = 28f;

    /// <summary>发射期间强制原版激光水平延伸（避免 Spine 局部 Y / 骨骼旋转把光束打斜）。</summary>
    internal static bool ForceHorizontalLaser { get; set; }

    /// <summary>排出开火期间忽略 Spine 的 <c>laser_end</c> 收回，避免 0.8s 束中途缩回。</summary>
    internal static bool HoldLaserExtended { get; set; }

    internal static DanmakuBullet Create(Rect2 playableBounds, Node2D laserBone, int damage)
    {
        SyncFromLaser(playableBounds, laserBone, out var position, out var hitboxSize);

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = hitboxSize,
            HitboxSize = hitboxSize,
            TexturePath = string.Empty,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            CubexLaserRuntime = new DanmakuCubexLaserRuntime
            {
                LaserBone = laserBone,
                PlayableBounds = playableBounds,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet)
    {
        var rt = bullet.CubexLaserRuntime;
        if (rt?.LaserBone == null || !GodotObject.IsInstanceValid(rt.LaserBone))
            return;

        SyncFromLaser(rt.PlayableBounds, rt.LaserBone, out var position, out var hitboxSize);
        bullet.Position = position;
        bullet.HitboxSize = hitboxSize;
        bullet.VisualSize = hitboxSize;
        FlattenLaser(rt.LaserBone);
    }

    internal static bool ShouldExpire(DanmakuBullet bullet)
    {
        var bone = bullet.CubexLaserRuntime?.LaserBone;
        return bone == null || !GodotObject.IsInstanceValid(bone);
    }

    private static void SyncFromLaser(
        Rect2 playableBounds,
        Node2D laserBone,
        out Vector2 position,
        out Vector2 hitboxSize)
    {
        var field = DanmakuCoordBridge.TryGlobalToBulletField(laserBone.GlobalPosition);
        var laserY = field?.Y ?? playableBounds.GetCenter().Y;
        var thickness = ThicknessFieldPx;
        var top = laserY - thickness * 0.5f;
        position = new Vector2(playableBounds.Position.X, top);
        hitboxSize = new Vector2(playableBounds.Size.X, thickness);
    }

    internal static void RetractNow(Node2D laserBone)
    {
        if (!GodotObject.IsInstanceValid(laserBone))
            return;

        var laser = laserBone.GetNodeOrNull<NLaserVfx>("Laser");
        if (laser != null && GodotObject.IsInstanceValid(laser))
            laser.RetractLaser();
    }

    /// <summary>世界水平：清掉 <c>laser_attach</c> 旋转；可选把瞄准骨钉在局部 X 轴上。</summary>
    internal static void FlattenLaser(Node2D laserBone, bool pinTargetingBone = true)
    {
        if (!GodotObject.IsInstanceValid(laserBone))
            return;

        var laser = laserBone.GetNodeOrNull<Node2D>("Laser");
        if (laser == null || !GodotObject.IsInstanceValid(laser))
            return;

        laser.GlobalRotation = 0f;
        if (!pinTargetingBone)
            return;

        var targeting = laser.GetNodeOrNull<Node2D>("SpineSprite/TargetingBone");
        if (targeting == null || !GodotObject.IsInstanceValid(targeting))
            return;

        var length = Mathf.Max(Mathf.Abs(targeting.Position.X), 400f);
        targeting.Position = new Vector2(-length, 0f);
        targeting.Rotation = 0f;
    }

    internal readonly struct ForegroundLayer : IDisposable
    {
        private readonly Node2D? _laser;
        private readonly int _originalZ;
        private readonly bool _wasRelative;

        internal ForegroundLayer(Node2D laserBone)
        {
            _laser = laserBone.GetNodeOrNull<Node2D>("Laser");
            if (_laser == null || !GodotObject.IsInstanceValid(_laser))
                return;

            _originalZ = _laser.ZIndex;
            _wasRelative = _laser.ZAsRelative;
            _laser.ZAsRelative = false;
            _laser.ZIndex = ForegroundZ;
        }

        public void Dispose()
        {
            if (_laser == null || !GodotObject.IsInstanceValid(_laser))
                return;

            _laser.ZIndex = _originalZ;
            _laser.ZAsRelative = _wasRelative;
        }
    }
}

internal sealed class DanmakuCubexLaserRuntime
{
    internal Node2D? LaserBone { get; init; }

    internal Rect2 PlayableBounds { get; init; }
}
