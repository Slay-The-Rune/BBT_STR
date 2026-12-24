namespace BBT_STR.Combat;

/// <summary>弹幕与判定点交互能力（伤害 / 擦弹 / 缩小）。</summary>
internal static class DanmakuBulletParticipation
{
    // Explicit opt-in: an invisible contact, warning, laser or new boss mechanic must
    // never become a relay just because its implementation uses a destructible hitbox.
    internal static bool CanCut(DanmakuBullet b) =>
        !b.Consumed && !b.Indestructible && !b.GrayMasked && b.FogmogContact == null &&
        b.FadeOutElapsed == null && !b.CyanReserved && (b.TypeId == Patterns.KnowledgeSeal.Kind ||
        CanDealDamage(b) && b.TypeId switch
        {
            CyanTargets.Pearl or DanmakuKnifeFanBullet.TypeId or DanmakuAcidGoopBullet.TypeId
                or DanmakuFlyconidSporeBullet.TypeId or DanmakuMaggotBullet.TypeId
                or DanmakuVantomInkDotBullet.TypeId or DanmakuInkletBallBullet.TypeId
                or DanmakuCeremonialBeastDeathStarBullet.TypeId or DanmakuCeremonialBeastCryStarBullet.TypeId
                or DanmakuBulletResolveNetAction.WeakSpitTypeId or Patterns.DanmakuBowlbugHoneyPattern.BulletType
                or Patterns.DanmakuSpinyToadLickPattern.SpitTypeId or DanmakuSpinyToadSpike.TypeId
                or Patterns.DanmakuTunnelerBitePattern.DirtType or Patterns.DanmakuMyteProjectiles.DebrisTypeId
                or Patterns.DanmakuMyteProjectiles.DropTypeId or "purple_track_shot" => true,
            DanmakuSlimeGoopBullet.TypeId => b.SlimeGoopRuntime is { Landed: false },
            _ => false,
        });

    internal static bool CanDealDamage(DanmakuBullet bullet) =>
        !bullet.CyanReserved && bullet.TypeId switch
        {
            DanmakuKnifeFanBullet.TypeId => DanmakuKnifeFanBullet.CanDamage(bullet),
            DanmakuShrinkWaveBullet.TypeId => false,
            DanmakuRotatingSlashBeamBullet.TypeId => DanmakuRotatingSlashBeamBullet.CanDamage(bullet),
            DanmakuMaggotBullet.TypeId => true,
            DanmakuMaggotSurgeBullet.TypeId => false,
            DanmakuMaggotSurgeBullet.VolumeTypeId => DanmakuMaggotSurgeBullet.CanDamage(bullet),
            DanmakuMaggotXBullet.TypeId => false,
            DanmakuFlyconidSporeBullet.TypeId => true,
            DanmakuBulletResolveNetAction.WeakSpitTypeId => true,
            DanmakuSlimeTackleBullet.TypeId => DanmakuSlimeTackleBullet.IsHitActive(bullet),
            DanmakuSlimeGoopBullet.TypeId => DanmakuSlimeGoopBullet.CanTouch(bullet),
            DanmakuSlimeTwigBullet.TypeId => DanmakuSlimeTwigBullet.IsActive(bullet),
            DanmakuVantomLanceBullet.TypeId => DanmakuVantomLanceBullet.CanDamage(bullet),
            DanmakuVantomLanceZone.TypeId => bullet.VantomLanceZone?.CanHit == true && bullet.Damage > 0,
            DanmakuKnightToothBullet.TypeId => DanmakuKnightToothBullet.CanDamage(bullet),
            DanmakuVineShamblerGraspingVinesBullet.TypeId => DanmakuVineShamblerGraspingVinesBullet.CanDamage(bullet),
            DanmakuSlitheringStranglerBullets.TailTypeId => DanmakuSlitheringStranglerBullets.CanDamage(bullet),
            DanmakuSlitheringStranglerPiston.TypeId => DanmakuSlitheringStranglerPiston.CanDamage(bullet),
            DanmakuInkletBallBullet.TypeId => DanmakuInkletBallBullet.CanDamage(bullet),
            Patterns.DanmakuMyteProjectiles.BubbleTypeId
                or Patterns.DanmakuMyteProjectiles.DropTypeId
                or Patterns.DanmakuMyteProjectiles.PuddleTypeId => true,
            DanmakuCeremonialBeastRubbleBullet.TypeId => DanmakuCeremonialBeastRubbleBullet.CanDamage(bullet),
            _ => bullet.Damage > 0,
        };

    internal static bool CanGraze(DanmakuBullet bullet)
    {
        if (bullet.GrazePoints <= 0f || bullet.Consumed || bullet.CyanReserved)
            return false;

        return bullet.TypeId switch
        {
            DanmakuKnifeFanBullet.TypeId => DanmakuKnifeFanBullet.CanDamage(bullet),
            DanmakuRotatingSlashBeamBullet.TypeId => DanmakuRotatingSlashBeamBullet.CanGraze(bullet),
            DanmakuMaggotSurgeBullet.VolumeTypeId => DanmakuMaggotSurgeBullet.CanGraze(bullet),
            DanmakuMaggotXBullet.TypeId => DanmakuMaggotXBullet.CanGraze(bullet),
            DanmakuSlimeTackleBullet.TypeId => DanmakuSlimeTackleBullet.IsHitActive(bullet),
            DanmakuSlimeGoopBullet.TypeId => DanmakuSlimeGoopBullet.CanTouch(bullet),
            DanmakuSlimeTwigBullet.TypeId => DanmakuSlimeTwigBullet.IsActive(bullet),
            DanmakuVantomLanceBullet.TypeId => DanmakuVantomLanceBullet.CanDamage(bullet),
            DanmakuVantomLanceZone.TypeId => bullet.VantomLanceZone?.CanHit == true,
            DanmakuKnightToothBullet.TypeId => DanmakuKnightToothBullet.CanGraze(bullet),
            DanmakuVineShamblerGraspingVinesBullet.TypeId => DanmakuVineShamblerGraspingVinesBullet.CanGraze(bullet),
            DanmakuSlitheringStranglerPiston.TypeId => DanmakuSlitheringStranglerPiston.IsHot(bullet),
            DanmakuInkletBallBullet.TypeId => DanmakuInkletBallBullet.CanGraze(bullet),
            // 允许 0 伤害擦弹体（缩小光波、旧日雕像小像 / Z 等）。
            _ => true,
        };
    }

    internal static bool CanShrinkSoul(DanmakuBullet bullet) =>
        bullet.TypeId == DanmakuShrinkWaveBullet.TypeId && DanmakuShrinkWaveBullet.CanApplyShrink(bullet);
}
