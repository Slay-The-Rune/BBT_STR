using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 单颗弹幕运行时数据。
/// </summary>
internal sealed class DanmakuBullet
{
    internal required string TypeId { get; init; }
    internal Patterns.KnowledgeWord? Knowledge { get; init; }

    internal required Vector2 Position { get; set; }

    internal required Vector2 Velocity { get; set; }

    internal Vector2 Acceleration { get; init; }

    /// <summary>离屏清除的额外边距。框外起跳、会冲出框顶的抛物线用它，避免进框前被删掉。</summary>
    internal float CullMargin { get; init; }

    internal required Vector2 VisualSize { get; set; }

    internal required Vector2 HitboxSize { get; set; }

    internal required string TexturePath { get; set; }

    internal Texture2D? TextureOverride { get; init; }
    internal Color TextureTint { get; init; } = Colors.White;

    internal bool EllipticalHitbox { get; init; }

    internal DanmakuSpinyToadSpike? SpinyToadSpike { get; init; }

    internal bool FlipHorizontal { get; init; }

    /// <summary>擦弹 TP 常量（内部 0～250 刻度；首次进入 + 持续每帧 1/30，不耗尽）。</summary>
    internal float GrazePoints { get; set; }

    internal bool Indestructible { get; set; }

    internal int Damage { get; set; }

    /// <summary>命中伤害归属；多怪同框并行时按弹区分攻击者。</summary>
    internal MonsterModel? DamageSource { get; set; }

    internal DanmakuBulletKey? NetworkKey { get; set; }

    internal bool Consumed { get; set; }

    // The chain owns motion and removal until impact. No more contact or graze.
    internal bool CyanReserved { get; set; }

    // Some scripted shots move their anchor without updating Velocity.
    internal Vector2 CyanTangent { get; set; }
    internal Vector2? CyanPreviousPosition { get; set; }

    /// <summary>仅雾菇冲撞使用的独立碰撞寿命；已接受命中由会话账本保留。</summary>
    internal DanmakuFogmogHitSession.Contact? FogmogContact { get; init; }

    /// <summary>已触发碰撞的玩家（一弹一判；不可消弹时保留）。</summary>
    internal HashSet<ulong> HitPlayerNetIds { get; } = [];

    /// <summary>Optional hit budget shared by several projectiles in one cast.</summary>
    internal HashSet<ulong>? SharedHitPlayers { get; init; }

    /// <summary>该弹是否曾进入 grazemask（首次进入后才开始计擦弹）。</summary>
    internal bool HasEnteredGrazeMask { get; set; }

    /// <summary>刀扇弹：柄锚点朝向（弧度，0 = 刀刃朝左）。</summary>
    internal float RotationRadians { get; set; }

    /// <summary>灰色蒙版（发散前保持；刀扇弹可调用 <see cref="DanmakuKnifeFanBullet.ClearGrayMask"/> 移除）。</summary>
    internal bool GrayMasked { get; set; }

    /// <summary>完全离开可玩区后的渐隐时长（秒）；<c>null</c> 表示立即移除。</summary>
    internal float? OutOfBoundsFadeSeconds { get; init; }

    /// <summary>框外渐隐已进行秒数；<c>null</c> 表示未开始渐隐。</summary>
    internal float? FadeOutElapsed { get; set; }

    /// <summary>刀扇弹：二次贝塞尔曲轨；<c>null</c> 时走匀速 <see cref="Velocity"/>。</summary>
    internal DanmakuKnifeFanCurvedMotion? CurvedMotion { get; set; }

    /// <summary>绽放 pattern 专用运行时；<c>null</c> 时按简单匀速 / 曲轨处理。</summary>
    internal DanmakuKnifeFanRuntime? KnifeFanRuntime { get; set; }

    /// <summary>缩小甲虫光波专用运行时。</summary>
    internal DanmakuShrinkWaveRuntime? ShrinkWaveRuntime { get; init; }

    /// <summary>酸液黏球专用运行时（框外飞入）。</summary>
    internal DanmakuAcidGoopRuntime? AcidGoopRuntime { get; init; }

    /// <summary>小啃兽抓痕横带专用运行时。</summary>
    internal DanmakuNibbitScratchRuntime? NibbitScratchRuntime { get; init; }

    /// <summary>旧日雕像沉睡 Z 专用运行时。</summary>
    internal DanmakuEffigyZSleepRuntime? EffigyZSleepRuntime { get; init; }

    /// <summary>旋转斩刀光专用运行时。</summary>
    internal DanmakuRotatingSlashRuntime? RotatingSlashRuntime { get; init; }

    /// <summary>方柱构装体激光判定专用运行时。</summary>
    internal DanmakuCubexLaserRuntime? CubexLaserRuntime { get; init; }

    /// <summary>异蛙蛆虫自由落体专用运行时。</summary>
    internal DanmakuMaggotRuntime? MaggotRuntime { get; init; }

    /// <summary>甩动涌起蛆虫专用运行时。</summary>
    internal DanmakuMaggotSurgeRuntime? MaggotSurgeRuntime { get; init; }

    /// <summary>甩动蛆虫 X 吸附专用运行时。</summary>
    internal DanmakuMaggotXRuntime? MaggotXRuntime { get; init; }

    /// <summary>闪光贾克斯果能量球公转专用运行时。</summary>
    internal DanmakuJaxEnergyBallRuntime? JaxEnergyBallRuntime { get; init; }

    /// <summary>飞蝇菌子孢子专用运行时。</summary>
    internal DanmakuFlyconidSporeRuntime? FlyconidSporeRuntime { get; init; }

    /// <summary>污秽啃咬缩小扭动虫专用运行时。</summary>
    internal DanmakuWrigglerWalkerRuntime? WrigglerWalkerRuntime { get; init; }

    /// <summary>蛮兽撕扯爪痕专用运行时。</summary>
    internal DanmakuMawlerStrikeRuntime? MawlerStrikeRuntime { get; init; }

    /// <summary>墨影幻灵悬停墨点专用运行时。</summary>
    internal DanmakuVantomInkDotRuntime? VantomInkDotRuntime { get; init; }

    /// <summary>墨影幻灵墨水长枪专用运行时。</summary>
    internal DanmakuVantomLanceRuntime? VantomLanceRuntime { get; init; }

    internal DanmakuVantomLanceZone? VantomLanceZone { get; init; }

    /// <summary>骑士竖切齿弹专用运行时。</summary>
    internal DanmakuKnightToothRuntime? KnightToothRuntime { get; init; }

    /// <summary>小史莱姆冲撞判定专用运行时。</summary>
    internal DanmakuSlimeTackleRuntime? SlimeTackleRuntime { get; init; }

    /// <summary>叶史莱姆黏液团 / 痕迹专用运行时。</summary>
    internal DanmakuSlimeGoopRuntime? SlimeGoopRuntime { get; init; }

    /// <summary>枝中史莱姆戳刺枝条判定。</summary>
    internal DanmakuSlimeTwigRuntime? SlimeTwigRuntime { get; init; }

    /// <summary>藤蔓蹒跚者紧绕藤蔓专用运行时。</summary>
    internal DanmakuVineShamblerGraspingVinesRuntime? GraspingVinesRuntime { get; init; }

    /// <summary>墨宝墨滴 / 台球 / 俯冲判定专用运行时。</summary>
    internal DanmakuInkletRuntime? InkletRuntime { get; init; }

    /// <summary>仪式兽 d≥4 假动作身后星运行时。</summary>
    internal DanmakuCeremonialBeastDeathStarRuntime? DeathStarRuntime { get; init; }

    /// <summary>仪式兽四角星：中带运动模板，以及沿当前框边循环滚动的伤害星。</summary>
    internal DanmakuCeremonialBeastCryStarRuntime? CryStarRuntime { get; init; }

    /// <summary>仪式兽 id=63/64 碎石。</summary>
    internal DanmakuCeremonialBeastRubbleRuntime? RubbleRuntime { get; init; }

    /// <summary>红宝石劫掠者斧、拳、弩箭、突进判定。</summary>
    internal DanmakuRubyRaiderRuntime? RubyRaiderRuntime { get; init; }

    /// <summary>追踪手准星。无伤害，爆炸重叠时给脆弱。</summary>
    internal DanmakuRubyRaiderAimRuntime? AimRuntime { get; init; }

    /// <summary>放狗的红爪：跟随无伤，锁死后斩击。</summary>
    internal DanmakuRubyRaiderHoundRuntime? HoundRuntime { get; init; }

    /// <summary>蛇行扼杀者甩动尾巴。</summary>
    internal DanmakuSlitheringStranglerRuntime? SlitheringStranglerRuntime { get; init; }

    /// <summary>蛇行扼杀者重击的活塞藤。</summary>
    internal DanmakuStranglerPistonRuntime? StranglerPistonRuntime { get; init; }

    /// <summary>盛碗虫（丝）毒性喷吐黏液。</summary>
    internal Patterns.DanmakuBowlbugSpitRuntime? BowlbugSpitRuntime { get; init; }
    internal Patterns.DanmakuBowlbugHoneyFlight? BowlbugHoney { get; init; }

    internal Rect2 GetHitbox() =>
        TypeId switch
        {
            DanmakuBulletResolveNetAction.WeakSpitTypeId when BowlbugSpitRuntime != null => Patterns.DanmakuBowlbugSpitPattern.GetHitbox(this),
            DanmakuSpinyToadSpike.TypeId => SpinyToadSpike!.GetHitbox(this),
            DanmakuKnifeFanBullet.TypeId => DanmakuKnifeFanBullet.GetHitbox(this),
            DanmakuSlimeTackleBullet.TypeId => DanmakuSlimeTackleBullet.GetHitbox(this),
            DanmakuSlimeGoopBullet.TypeId => DanmakuSlimeGoopBullet.GetHitbox(this),
            DanmakuSlimeTwigBullet.TypeId => DanmakuSlimeTwigBullet.GetHitbox(this),
            DanmakuShrinkWaveBullet.TypeId => DanmakuShrinkWaveBullet.GetHitbox(this),
            DanmakuAcidGoopBullet.TypeId => DanmakuAcidGoopBullet.GetHitbox(this),
            DanmakuEffigyZSleepBullet.TypeId => DanmakuEffigyZSleepBullet.GetHitbox(this),
            DanmakuRotatingSlashBeamBullet.TypeId => DanmakuRotatingSlashBeamBullet.GetHitbox(this),
            DanmakuMaggotSurgeBullet.VolumeTypeId => DanmakuMaggotSurgeBullet.GetHitbox(this),
            DanmakuJaxEnergyBallBullet.TypeId => DanmakuJaxEnergyBallBullet.GetHitbox(this),
            DanmakuFlyconidSporeBullet.TypeId => DanmakuFlyconidSporeBullet.GetHitbox(this),
            DanmakuCeremonialBeastDeathStarBullet.TypeId => DanmakuCeremonialBeastDeathStarBullet.GetHitbox(this),
            DanmakuCeremonialBeastCryStarBullet.TypeId => DanmakuCeremonialBeastCryStarBullet.GetHitbox(this),
            DanmakuCeremonialBeastRubbleBullet.TypeId => DanmakuCeremonialBeastRubbleBullet.GetHitbox(this),
            DanmakuRubyRaiderBullets.SwingAxeTypeId
                or DanmakuRubyRaiderBullets.HeavyAxeTypeId
                or DanmakuRubyRaiderBullets.FistTypeId
                or DanmakuRubyRaiderBullets.BoltTypeId
                or DanmakuRubyRaiderBullets.DashTypeId => DanmakuRubyRaiderBullets.GetHitbox(this),
            DanmakuWrigglerWalkerBullet.TypeId => DanmakuWrigglerWalkerBullet.GetHitbox(this),
            DanmakuMawlerStrikeBullet.TypeId => DanmakuMawlerStrikeBullet.GetHitbox(this),
            DanmakuRubyRaiderHoundBullet.TypeId => DanmakuRubyRaiderHoundBullet.GetHitbox(this),
            DanmakuVantomInkDotBullet.TypeId => DanmakuVantomInkDotBullet.GetHitbox(this),
            DanmakuVantomLanceBullet.TypeId => DanmakuVantomLanceBullet.GetHitbox(this),
            DanmakuKnightToothBullet.TypeId => DanmakuKnightToothBullet.GetHitbox(this),
            DanmakuGreenSpearBullet.TypeId => DanmakuGreenSpearBullet.GetHitbox(this),
            DanmakuVineShamblerGraspingVinesBullet.TypeId => DanmakuVineShamblerGraspingVinesBullet.GetHitbox(this),
            _ => new Rect2(Position, HitboxSize),
        };

    internal void CollectDebugHitboxes(Action<Rect2> add)
    {
        // 安全圈已经绘出精确边界；外接矩形会把圈内也标成危险区。
        if (VantomLanceZone != null || EllipticalHitbox)
            return;

        if (TypeId == DanmakuVineShamblerGraspingVinesBullet.TypeId)
        {
            DanmakuVineShamblerGraspingVinesBullet.CollectDebugHitboxes(this, add);
            return;
        }

        if (TypeId == DanmakuShrinkWaveBullet.TypeId)
        {
            DanmakuShrinkWaveBullet.CollectDebugHitboxes(this, add);
            return;
        }

        if (TypeId == DanmakuMaggotSurgeBullet.VolumeTypeId)
        {
            DanmakuMaggotSurgeBullet.CollectDebugHitboxes(this, add);
            return;
        }

        if (TypeId == DanmakuMawlerStrikeBullet.TypeId && !DanmakuMawlerStrikeBullet.IsHitActive(this))
            return;

        if (TypeId == DanmakuSlimeTackleBullet.TypeId && !DanmakuSlimeTackleBullet.IsHitActive(this))
            return;

        add(GetHitbox());
    }
}
