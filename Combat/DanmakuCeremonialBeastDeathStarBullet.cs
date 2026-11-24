using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// Feint finale: 20 cyan four-point death-stars (ceremonial_beast_death_particle).
/// Logic pipeline (do not break): one-by-one emerge → heart slots → short hold →
/// one-by-one launch → softened Newton seek + micro lead. No orbit, no tangential kick.
/// VFX: stage punch (emerge bloom, heartbeat hold, launch pop, seek trails) — cyan/clean.
/// Private additive material — never share .tres.
/// </summary>
internal static class DanmakuCeremonialBeastDeathStarBullet
{
    internal const string TypeId = "ceremonial_beast_death_star";
    internal const float GrazePoints = 1f;
    internal const float DisplayDr = 26f;
    internal const float HitboxScale = 0.75f;

    internal const int StarCount = 20;
    internal const float HeartLobeRadiusDr = 36f;
    internal const float HeartLobeSepFrac = 0.92f;
    internal const float FormationRightOfDeerDr = 22f;
    internal const float EmergeBehindDeerDr = 10f;
    internal const int EmergeStaggerFrames = 1;
    internal const float EmergeDurationSec = 0.24f;
    internal const float FormationHoldSec = 0.35f;
    internal const int LaunchGapFrames = 1;
    internal const float InitialSeekSpeedDrPerSec = 440f;
    internal const float GravityGDr = 1476000f;
    internal const float GravitySofteningDr = 18f;
    internal const float MaxSpeedDrPerSec = 6200f;
    /// <summary>Micro lead on Newton well / Arm aim (not full aimbot).</summary>
    internal const float SeekLeadBaseSec = 0.22f;
    internal const float SeekLeadPerIndexSec = 0.006f;
    internal const float SeekLeadDistExtraSec = 0.07f;
    internal const float SeekLeadMaxSec = 0.38f;
    /// <summary>Tiny vertical fan on Arm so one Y-lane is not safe.</summary>
    internal const float LaunchYSpreadDr = 18f;
    internal const float OobFadeMarginPx = 220f;
    internal const float FadeOutSeconds = 10f / 30f;

    /// <summary>
    /// id=62 d=1 stars arm at the head, which can sit outside the orange interior.
    /// The feint fade would remove them before seek carries them in.
    /// </summary>
    internal const float ImmediateSeekFadeSeconds = 4f;

    internal static readonly Color CyanTint = new(0.45f, 0.908f, 1f);
    internal static readonly Color GlowTint = new(0.45f, 0.908f, 1f, 0.48f);
    internal static readonly Color WhiteFlash = new(1f, 1f, 1f, 1f);
    /// <summary>Constellation-style trail rim — bright outer blue bloom.</summary>
    internal static readonly Color TrailRimBlue = new(0.22f, 0.62f, 1f, 1f);

    // --- stage VFX (visual only; motion constants above stay) ---
    internal const float EmergeScaleOvershoot = 0.38f;
    internal const float FormationTwinkleAmp = 0.09f;
    internal const float TwinkleHz = 2.8f;
    /// <summary>Shared heartbeat so both lobes pulse together while holding.</summary>
    internal const float HeartbeatHz = 1.65f;
    internal const float HeartbeatBrightAmp = 0.28f;
    internal const float LaunchPunchScale = 0.48f;
    internal const float LaunchPunchSec = 0.11f;
    internal const float BrightnessDecaySec = 0.14f;
    internal const float TrailBoostSec = 0.15f;
    internal const float TrailMinDistPx = 12f;
    internal const float TrailMinDistBoostPx = 7f;
    internal const int TrailMaxPerStar = 4;
    internal const int TrailMaxBoost = 7;
    internal const float TrailLifeSec = 0.14f;
    internal const float TrailLifeBoostSec = 0.18f;
    internal const float TrailStartAlpha = 0.36f;
    internal const float TrailBoostAlpha = 0.52f;
    /// <summary>Bright thick dense trails while emerging onto heart slots.</summary>
    internal const int EmergeTrailMax = 12;
    internal const float EmergeTrailMinDistPx = 4f;
    internal const float EmergeTrailLifeSec = 0.32f;
    internal const float EmergeTrailStartAlpha = 0.82f;
    internal const float EmergeTrailSizeMul = 1.38f;
    internal const float EmergeTrailIntensity = 1f;
    /// <summary>Dual-layer afterimage: larger blue halo + smaller white core (Terraria Constellation).</summary>
    internal const float TrailHaloRel = 1.42f;
    internal const float TrailCoreRel = 0.52f;
    internal const float TrailHaloAlphaMul = 0.95f;
    internal const float TrailCoreAlphaMul = 1.05f;
    internal const float SeekTrailIntensity = 0.62f;
    internal const float LaunchTrailIntensity = 0.85f;
    internal const float GlowSizeMul = 1.65f;
    internal const float SeekVelLean = 0.55f;
    internal const float SeekCorePulseAmp = 0.10f;
    internal const float SpeedLineThresholdDr = 900f;
    internal const float NearSoulPopDr = 42f;
    internal const float FxLifeSec = 0.16f;
    internal const int EmergeSparkCount = 3;

    internal const string TexturePath =
        "res://images/vfx/monsters/ceremonial_beast/ceremonial_beast_death_particle.png";

    private static CanvasItemMaterial? _additive;

    internal static Vector2 VisualSizePx(float pixelScale) =>
        new(DisplayDr * pixelScale, DisplayDr * pixelScale);

    /// <summary>Heart slot offset from deer-behind (Interior-local). Twin-lobe semicircles.</summary>
    internal static Vector2 HeartSlotLocal(int index, float pixelScale)
    {
        var r = HeartLobeRadiusDr * pixelScale;
        var sep = r * HeartLobeSepFrac;
        var half = Math.Max(1, StarCount / 2);
        var lobe = index < half ? 0 : 1;
        var n = index % half;
        var ang = half <= 1
            ? 0f
            : Mathf.Lerp(-Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, n / (float)(half - 1));
        var cx = FormationRightOfDeerDr * pixelScale + r;
        var cy = lobe == 0 ? -sep : sep;
        return new Vector2(cx + Mathf.Cos(ang) * r, cy + Mathf.Sin(ang) * r);
    }

    internal static float EmergeDelaySec(int index) =>
        index * (EmergeStaggerFrames / DanmakuOrangeSoulGameplay.LogicFps);

    /// <summary>
    /// Absolute launch time: after full emerge wave + brief hold, then one-by-one.
    /// </summary>
    internal static float LaunchDelaySec(int index)
    {
        var frame = 1f / DanmakuOrangeSoulGameplay.LogicFps;
        var emergeWaveDone =
            (StarCount - 1) * EmergeStaggerFrames * frame + EmergeDurationSec;
        return FormationHoldSec
            + emergeWaveDone
            + index * LaunchGapFrames * frame;
    }

    internal static float BaseSpinRadians(int index)
    {
        const float golden = 2.399963229728653f;
        return index * golden + (index % 5) * 0.37f;
    }

    internal static float SpinRateRadPerSec(int index)
    {
        var mag = 0.9f + (index % 7) * 0.35f;
        return (index & 1) == 0 ? mag : -mag;
    }

    internal static DanmakuBullet Create(
        Vector2 deerBehindLocal,
        int index,
        float pixelScale,
        int damage)
    {
        var visual = VisualSizePx(pixelScale);
        var hit = visual * HitboxScale;
        var emergeFrom = deerBehindLocal;
        var slot = deerBehindLocal + HeartSlotLocal(index, pixelScale);

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = emergeFrom - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = hit,
            TexturePath = TexturePath,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = 0,
            OutOfBoundsFadeSeconds = FadeOutSeconds,
            DeathStarRuntime = new DanmakuCeremonialBeastDeathStarRuntime
            {
                Index = index,
                PixelScale = pixelScale,
                ArmedDamage = Math.Max(1, damage),
                EmergeFrom = emergeFrom,
                SlotCenter = slot,
                EmergeDelaySec = EmergeDelaySec(index),
                EmergeDurationSec = EmergeDurationSec,
                LaunchAtSec = LaunchDelaySec(index),
                Center = emergeFrom,
                BaseSpinRadians = BaseSpinRadians(index),
                SpinRateRadPerSec = SpinRateRadPerSec(index),
                SpinRadians = BaseSpinRadians(index),
            },
        };
    }

    /// <summary>
    /// Same four-point star and Newton seek as <see cref="Create"/>, without the heart formation.
    /// Zero emerge and launch delays so the first tick arms at <paramref name="originLocal"/> and tracks the soul.
    /// <see cref="TickMotion"/> is unchanged. id=61 feint still uses <see cref="Create"/>.
    /// </summary>
    internal static DanmakuBullet CreateImmediateSeek(
        Vector2 originLocal,
        int index,
        float pixelScale,
        int damage)
    {
        var visual = VisualSizePx(pixelScale);
        var hit = visual * HitboxScale;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = originLocal - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = hit,
            TexturePath = TexturePath,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = 0,
            OutOfBoundsFadeSeconds = ImmediateSeekFadeSeconds,
            DeathStarRuntime = new DanmakuCeremonialBeastDeathStarRuntime
            {
                Index = index,
                PixelScale = pixelScale,
                ArmedDamage = Math.Max(1, damage),
                EmergeFrom = originLocal,
                SlotCenter = originLocal,
                HoldFadeUntilInside = true,
                EmergeDelaySec = 0f,
                EmergeDurationSec = 0f,
                LaunchAtSec = 0f,
                Center = originLocal,
                AppearAlpha = 1f,
                VisualScale = 1f,
                BaseSpinRadians = BaseSpinRadians(index),
                SpinRateRadPerSec = SpinRateRadPerSec(index),
                SpinRadians = BaseSpinRadians(index),
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta, DanmakuSoul? soul)
    {
        var rt = bullet.DeathStarRuntime;
        if (rt == null)
        {
            bullet.Position += bullet.Velocity * delta;
            return;
        }

        rt.Elapsed += delta;
        var t = rt.Elapsed;

        // Visual timers only — do not affect Center / Vel.
        if (rt.LaunchPunch > 0f)
            rt.LaunchPunch = Mathf.Max(0f, rt.LaunchPunch - delta / LaunchPunchSec);
        if (rt.Brightness > 0f)
            rt.Brightness = Mathf.Max(0f, rt.Brightness - delta / BrightnessDecaySec);
        if (rt.TrailBoostRemaining > 0f)
            rt.TrailBoostRemaining = Mathf.Max(0f, rt.TrailBoostRemaining - delta);

        // Wait for emerge turn.
        if (t < rt.EmergeDelaySec)
        {
            rt.Center = rt.EmergeFrom;
            rt.AppearAlpha = 0f;
            rt.VisualScale = 0f;
            rt.SpinRadians = rt.BaseSpinRadians;
            rt.SpeedPx = 0f;
            bullet.Damage = 0;
            bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
            bullet.RotationRadians = rt.SpinRadians;
            return;
        }

        // Soft bloom onto heart slot (path unchanged).
        var emergeT = t - rt.EmergeDelaySec;
        if (emergeT < rt.EmergeDurationSec)
        {
            var u = Mathf.Clamp(emergeT / rt.EmergeDurationSec, 0f, 1f);
            var ease = 1f - Mathf.Pow(1f - u, 3f);
            var overshoot = 1f + EmergeScaleOvershoot * Mathf.Sin(u * Mathf.Pi);
            rt.AppearAlpha = Mathf.Clamp(ease * ease, 0f, 1f);
            rt.VisualScale = Mathf.Clamp(ease * overshoot, 0f, 1f + EmergeScaleOvershoot);
            rt.SpinRadians = rt.BaseSpinRadians + u * 0.6f * Mathf.Sign(rt.SpinRateRadPerSec);
            rt.Center = rt.EmergeFrom.Lerp(rt.SlotCenter, ease);
            // Mid-emerge: energy overflow flash + tiny ring/sparks (SyncVisual).
            if (u > 0.52f && !rt.DidEmergeBurst)
            {
                rt.DidEmergeBurst = true;
                rt.PendingEmergeBurst = true;
                rt.Brightness = 1f;
                DanmakuCeremonialBeastDeathStarSounds.PlaySpawn();
            }

            rt.SpeedPx = 0f;
            bullet.Damage = 0;
            bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
            bullet.RotationRadians = rt.SpinRadians;
            return;
        }

        // Settle on slot until this star's launch turn (no orbit mixing).
        if (t < rt.LaunchAtSec)
        {
            rt.Center = rt.SlotCenter;
            rt.AppearAlpha = 1f;
            var twinkle = 0.5f + 0.5f * Mathf.Sin(t * TwinkleHz * Mathf.Tau + rt.Index * 0.7f);
            var beat = 0.5f + 0.5f * Mathf.Sin(t * HeartbeatHz * Mathf.Tau);
            rt.VisualScale = 1f
                + FormationTwinkleAmp * (twinkle - 0.5f) * 2f
                + 0.04f * (beat - 0.5f) * 2f;
            // Shared heartbeat brightness (formation charged).
            rt.ChargePulse = beat;
            rt.SpinRadians += rt.SpinRateRadPerSec * delta;
            rt.SpeedPx = 0f;
            bullet.Damage = 0;
            bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
            bullet.RotationRadians = rt.SpinRadians;
            return;
        }

        rt.ChargePulse = 0f;

        var soulNow = TrySoulHitboxCenter(soul);

        // Arm once: aim toward micro-predicted soul, then softened Newton gravity.
        if (!rt.Armed)
        {
            rt.Armed = true;
            rt.LaunchPunch = 1f;
            rt.Brightness = 1f;
            rt.TrailBoostRemaining = TrailBoostSec;
            rt.PendingLaunchFlash = true;
            rt.VisualScale = 1f;
            bullet.Damage = rt.ArmedDamage;
            rt.AppearAlpha = 1f;
            DanmakuCeremonialBeastDeathStarSounds.PlayFly();
            var aim = soulNow ?? (rt.SlotCenter + new Vector2(-200f * rt.PixelScale, 0f));
            if (soulNow is { } armSoul)
                aim = ResolveSeekTarget(rt, armSoul, soul);
            // Micro vertical fan — single Y lane is not a free dodge.
            var lobeFan = ((rt.Index % 12) - 5.5f) / 5.5f;
            aim += new Vector2(0f, lobeFan * LaunchYSpreadDr * rt.PixelScale);
            var to = aim - rt.Center;
            var dir = to.LengthSquared() > 1f ? to.Normalized() : new Vector2(-1f, 0f);
            var speed = InitialSeekSpeedDrPerSec * rt.PixelScale;
            rt.VelX = dir.X * speed;
            rt.VelY = dir.Y * speed;
        }

        if (soulNow is { } liveSoul)
        {
            var px = rt.PixelScale;
            var target = ResolveSeekTarget(rt, liveSoul, soul);
            var g = GravityGDr * px * px * px;
            var eps = GravitySofteningDr * px;
            var dx = target.X - rt.Center.X;
            var dy = target.Y - rt.Center.Y;
            var r2 = dx * dx + dy * dy;
            var denom = r2 + eps * eps;
            var softR = Mathf.Sqrt(denom);
            var inv3 = g / (denom * softR);
            rt.VelX += dx * inv3 * delta;
            rt.VelY += dy * inv3 * delta;

            // Close-pass pop vs live soul (visual only; once).
            var nearDx = liveSoul.X - rt.Center.X;
            var nearDy = liveSoul.Y - rt.Center.Y;
            var nearR = NearSoulPopDr * px;
            if (!rt.DidNearSoulPop && nearDx * nearDx + nearDy * nearDy < nearR * nearR)
            {
                rt.DidNearSoulPop = true;
                rt.Brightness = Mathf.Max(rt.Brightness, 0.85f);
                rt.PendingNearPop = true;
            }
        }

        var maxSp = MaxSpeedDrPerSec * rt.PixelScale;
        var sp = Mathf.Sqrt(rt.VelX * rt.VelX + rt.VelY * rt.VelY);
        if (sp > maxSp && sp > 0.001f)
        {
            var s = maxSp / sp;
            rt.VelX *= s;
            rt.VelY *= s;
            sp = maxSp;
        }

        rt.Center = new Vector2(
            rt.Center.X + rt.VelX * delta,
            rt.Center.Y + rt.VelY * delta);
        bullet.Position = rt.Center - bullet.VisualSize * 0.5f;
        rt.SpeedPx = sp;

        rt.SpinRadians += rt.SpinRateRadPerSec * delta;
        if (sp > 1f)
        {
            var velAng = Mathf.Atan2(rt.VelY, rt.VelX);
            bullet.RotationRadians = Mathf.LerpAngle(rt.SpinRadians, velAng, SeekVelLean);
        }
        else
        {
            bullet.RotationRadians = rt.SpinRadians;
        }

        rt.VisualScale = 1f + rt.LaunchPunch * LaunchPunchScale;
    }


    private static Vector2? TrySoulHitboxCenter(DanmakuSoul? soul)
    {
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
            return null;
        return soul.GetHitbox().GetCenter();
    }

    /// <summary>
    /// Micro prediction: gravity well / Arm aim at soulPos + soulVel * lead.
    /// Lead grows slightly with index (later volley covers dodges) and distance.
    /// Uses DanmakuSoul trail history velocity; force still points at predicted point.
    /// </summary>
    private static Vector2 ResolveSeekTarget(
        DanmakuCeremonialBeastDeathStarRuntime rt,
        Vector2 soulNow,
        DanmakuSoul? soul)
    {
        var lead = SeekLeadBaseSec + rt.Index * SeekLeadPerIndexSec;
        var px = rt.PixelScale;
        var dist = rt.Center.DistanceTo(soulNow);
        var distNorm = Mathf.Clamp(dist / (380f * px), 0f, 1f);
        lead += distNorm * SeekLeadDistExtraSec;
        lead = Mathf.Min(lead, SeekLeadMaxSec);
        if (lead <= 0f || soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return soulNow;

        var trailNow = soul.GetTrailSampleCenter();
        var trailAhead = soul.GetTrailSampleCenterAhead(lead);
        return soulNow + (trailAhead - trailNow);
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var rt = data.DeathStarRuntime;
        if (rt == null)
            return;

        var alpha = Mathf.Clamp(rt.AppearAlpha, 0f, 1f);
        if (data.FadeOutElapsed is float fadeElapsed &&
            data.OutOfBoundsFadeSeconds is float fadeSec &&
            fadeSec > 0.0001f)
        {
            alpha *= Mathf.Clamp(1f - fadeElapsed / fadeSec, 0f, 1f);
        }

        // CRITICAL: always sync Position — never drop.
        node.Position = data.Position;
        node.Size = data.VisualSize;
        node.CustomMinimumSize = data.VisualSize;
        node.Visible = alpha > 0.01f;
        node.Modulate = new Color(1f, 1f, 1f, alpha);
        // Immediate-seek stars (id=62 d=1) spawn on the deer, which is drawn at absolute
        // z 3012. A field-relative z of 0 hides them under the body. Feint stars leave this off.
        var drawScale = rt.VisualScale;
        if (rt.HoldFadeUntilInside)
        {
            if (drawScale < 0.05f)
                drawScale = 1f;
            node.ZAsRelative = false;
            node.ZIndex = 3018;
        }

        node.Scale = new Vector2(drawScale, drawScale);
        node.Rotation = data.RotationRadians;
        node.PivotOffset = data.VisualSize * 0.5f;

        var flash = Mathf.Clamp(rt.Brightness, 0f, 1f);
        var holdGlow = rt.Armed ? 0f : HeartbeatBrightAmp * rt.ChargePulse;
        var seekPulse = rt.Armed
            ? SeekCorePulseAmp * (0.5f + 0.5f * Mathf.Sin(rt.Elapsed * 16f + rt.Index))
            : 0f;
        var core = CyanTint.Lerp(WhiteFlash, flash * 0.9f);
        core.A = CyanTint.A;

        if (node.GetNodeOrNull("Sprite") is TextureRect sprite)
        {
            sprite.Modulate = core with { A = core.A * alpha };
            var coreScale = 1f + seekPulse + flash * 0.12f;
            sprite.Scale = new Vector2(coreScale, coreScale);
        }

        if (node.GetNodeOrNull("Glow") is TextureRect glow)
        {
            var glowA = GlowTint.A * alpha * (0.85f + holdGlow + flash * 0.55f + seekPulse);
            glow.Modulate = GlowTint with { A = Mathf.Clamp(glowA, 0f, 0.95f) };
            var gScale = 1f + holdGlow * 0.35f + flash * 0.45f + seekPulse * 0.5f;
            glow.Scale = new Vector2(gScale, gScale);
        }

        if (rt.PendingEmergeBurst)
        {
            rt.PendingEmergeBurst = false;
            SpawnStageFx(node, data, rt, StageFxKind.Emerge);
        }

        if (rt.PendingLaunchFlash)
        {
            rt.PendingLaunchFlash = false;
            SpawnStageFx(node, data, rt, StageFxKind.Launch);
        }

        if (rt.PendingNearPop)
        {
            rt.PendingNearPop = false;
            SpawnStageFx(node, data, rt, StageFxKind.NearSoul);
        }

        TickFx(node, rt, alpha);
        TickTrails(node, data, alpha);
        TickSpeedLine(node, data, rt, alpha);
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta)
    {
        var rt = bullet.DeathStarRuntime;
        // GetHitbox parks at (-99999) while unarmed — never feed that to OOB fade.
        if (rt == null || !rt.Armed)
            return false;

        var expanded = playableBounds.Grow(OobFadeMarginPx);
        if (expanded.HasPoint(rt.Center))
        {
            // id=62 d=1 only. Feint stars leave this false, so a partial fade stays put.
            if (rt.HoldFadeUntilInside)
                bullet.FadeOutElapsed = null;
            return false;
        }

        if (bullet.OutOfBoundsFadeSeconds is not float fadeSeconds || fadeSeconds <= 0f)
            return true;

        bullet.FadeOutElapsed ??= 0f;
        bullet.FadeOutElapsed += delta;
        var done = bullet.FadeOutElapsed >= fadeSeconds;
        if (done)
            ClearTrails(rt);
        return done;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var rt = bullet.DeathStarRuntime;
        if (rt != null && (!rt.Armed || rt.AppearAlpha < 0.2f))
            return new Rect2(-99999f, -99999f, 0f, 0f);

        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Rotation = data.RotationRadians,
            Material = AdditiveMaterial(),
        };

        if (ResourceLoader.Exists(TexturePath))
        {
            var texture = GD.Load<Texture2D>(TexturePath);
            if (texture != null)
            {
                var glowSize = data.VisualSize * GlowSizeMul;
                node.AddChildSafely(new TextureRect
                {
                    Name = "Glow",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = glowSize,
                    Position = (data.VisualSize - glowSize) * 0.5f,
                    PivotOffset = glowSize * 0.5f,
                    Modulate = GlowTint,
                    Material = AdditiveMaterial(),
                });
                node.AddChildSafely(new TextureRect
                {
                    Name = "Sprite",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = data.VisualSize,
                    PivotOffset = data.VisualSize * 0.5f,
                    Material = AdditiveMaterial(),
                });
            }
        }

        SyncVisual(node, data);
        return node;
    }

    private enum StageFxKind
    {
        Emerge,
        Launch,
        NearSoul,
    }

    /// <summary>
    /// Tiny capped FX: emerge ring+sparks, launch ring, near-soul pop.
    /// Reuses death-particle texture; no ExplosiveShockwave.
    /// </summary>
    private static void SpawnStageFx(
        Control node,
        DanmakuBullet data,
        DanmakuCeremonialBeastDeathStarRuntime rt,
        StageFxKind kind)
    {
        if (!ResourceLoader.Exists(TexturePath))
            return;

        var texture = GD.Load<Texture2D>(TexturePath);
        if (texture == null)
            return;

        rt.Fx ??= [];
        var origin = node.GetGlobalTransformWithCanvas() * (data.VisualSize * 0.5f);

        var ringMul = kind switch
        {
            StageFxKind.Emerge => 1.55f,
            StageFxKind.Launch => 1.85f,
            _ => 1.35f,
        };
        var endScale = kind switch
        {
            StageFxKind.Emerge => 2.2f,
            StageFxKind.Launch => 2.6f,
            _ => 1.9f,
        };
        var ringSize = data.VisualSize * ringMul;
        var ring = new TextureRect
        {
            Name = "DeathStarRing",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = ringSize,
            PivotOffset = ringSize * 0.5f,
            TopLevel = true,
            Material = AdditiveMaterial(),
            Modulate = WhiteFlash with { A = kind == StageFxKind.Launch ? 0.85f : 0.65f },
        };
        node.AddChildSafely(ring);
        ring.GlobalPosition = origin - ringSize * 0.5f;
        ring.Rotation = rt.SpinRadians;
        rt.Fx.Add(new DeathStarFxGhost(ring, FxLifeSec, endScale, isRing: true, origin));

        if (kind == StageFxKind.Emerge)
        {
            for (var s = 0; s < EmergeSparkCount; s++)
            {
                var ang = rt.BaseSpinRadians + s * (Mathf.Tau / EmergeSparkCount);
                var sparkSize = data.VisualSize * 0.32f;
                var spark = new TextureRect
                {
                    Name = "DeathStarSpark",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = sparkSize,
                    PivotOffset = sparkSize * 0.5f,
                    TopLevel = true,
                    Material = AdditiveMaterial(),
                    Modulate = CyanTint with { A = 0.85f },
                };
                node.AddChildSafely(spark);
                spark.GlobalPosition = origin - sparkSize * 0.5f;
                spark.Rotation = ang;
                rt.Fx.Add(new DeathStarFxGhost(
                    spark,
                    FxLifeSec * 0.85f,
                    1.4f,
                    isRing: false,
                    origin,
                    ejectAngle: ang,
                    ejectSpeedPx: 55f * rt.PixelScale));
            }
        }
    }

    private static void TickFx(Control node, DanmakuCeremonialBeastDeathStarRuntime rt, float alpha)
    {
        if (rt.Fx == null || rt.Fx.Count == 0)
            return;

        var dt = rt.Elapsed - rt.LastFxElapsed;
        if (dt < 0f)
            dt = 0f;
        if (dt > 0.1f)
            dt = 1f / 30f;
        rt.LastFxElapsed = rt.Elapsed;
        if (dt <= 0f)
            return;

        for (var i = rt.Fx.Count - 1; i >= 0; i--)
        {
            var fx = rt.Fx[i];
            if (!GodotObject.IsInstanceValid(fx.Node))
            {
                rt.Fx.RemoveAt(i);
                continue;
            }

            fx.Age += dt;
            var u = fx.MaxLife <= 0.0001f ? 1f : Mathf.Clamp(fx.Age / fx.MaxLife, 0f, 1f);
            var fade = 1f - u;
            if (fx.IsRing)
            {
                var s = 1f + (fx.EndScaleMul - 1f) * (1f - (1f - u) * (1f - u));
                fx.Node.Scale = new Vector2(s, s);
                fx.Node.Modulate = fx.Node.Modulate with { A = fade * fade * alpha };
            }
            else
            {
                var dist = fx.EjectSpeedPx * fx.Age;
                var off = new Vector2(Mathf.Cos(fx.EjectAngle), Mathf.Sin(fx.EjectAngle)) * dist;
                fx.Node.GlobalPosition = fx.OriginGlobal + off - fx.Node.Size * 0.5f;
                fx.Node.Modulate = CyanTint with { A = CyanTint.A * fade * alpha };
                fx.Node.Scale = new Vector2(1f - 0.45f * u, 1f - 0.45f * u);
            }

            if (u >= 1f)
            {
                fx.Node.QueueFree();
                rt.Fx.RemoveAt(i);
            }
        }

        _ = node;
    }

    private static void TickSpeedLine(
        Control node,
        DanmakuBullet data,
        DanmakuCeremonialBeastDeathStarRuntime rt,
        float alpha)
    {
        if (!rt.Armed || alpha < 0.2f)
        {
            if (node.GetNodeOrNull("SpeedLine") is TextureRect hide)
                hide.Visible = false;
            return;
        }

        var thresh = SpeedLineThresholdDr * rt.PixelScale;
        if (rt.SpeedPx < thresh)
        {
            if (node.GetNodeOrNull("SpeedLine") is TextureRect hide)
                hide.Visible = false;
            return;
        }

        if (!ResourceLoader.Exists(TexturePath))
            return;

        var line = node.GetNodeOrNull("SpeedLine") as TextureRect;
        if (line == null)
        {
            var texture = GD.Load<Texture2D>(TexturePath);
            if (texture == null)
                return;

            var size = new Vector2(data.VisualSize.X * 1.8f, data.VisualSize.Y * 0.28f);
            line = new TextureRect
            {
                Name = "SpeedLine",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = size,
                PivotOffset = new Vector2(size.X * 0.85f, size.Y * 0.5f),
                Material = AdditiveMaterial(),
            };
            node.AddChildSafely(line);
            // Sit behind core, stretched opposite velocity (local -X after parent rotation).
            line.Position = new Vector2(-size.X * 0.55f, (data.VisualSize.Y - size.Y) * 0.5f);
        }

        var speedU = Mathf.Clamp(
            (rt.SpeedPx / (MaxSpeedDrPerSec * rt.PixelScale) - 0.2f) / 0.8f,
            0f,
            1f);
        line.Visible = true;
        line.Modulate = CyanTint with { A = CyanTint.A * 0.35f * speedU * alpha };
        line.Scale = new Vector2(0.7f + 0.9f * speedU, 0.85f);
    }

    private static void TickTrails(Control node, DanmakuBullet data, float alpha)
    {
        var rt = data.DeathStarRuntime;
        if (rt == null)
            return;

        var dt = rt.Elapsed - rt.LastVisualElapsed;
        if (dt < 0f)
            dt = 0f;
        rt.LastVisualElapsed = rt.Elapsed;

        // Emerge path: bright/thick/dense; launch boost; then seek.
        var emergeTrail = !rt.Armed && rt.AppearAlpha > 0.05f;
        var boost = rt.Armed && rt.TrailBoostRemaining > 0f;
        int maxTrails;
        float minDist;
        float life;
        float startA;
        float sizeMul;
        float intensity;
        if (emergeTrail)
        {
            maxTrails = EmergeTrailMax;
            minDist = EmergeTrailMinDistPx;
            life = EmergeTrailLifeSec;
            startA = EmergeTrailStartAlpha;
            sizeMul = EmergeTrailSizeMul;
            intensity = EmergeTrailIntensity;
        }
        else if (boost)
        {
            maxTrails = TrailMaxBoost;
            minDist = TrailMinDistBoostPx;
            life = TrailLifeBoostSec;
            startA = TrailBoostAlpha;
            sizeMul = 1.12f;
            intensity = LaunchTrailIntensity;
        }
        else
        {
            maxTrails = TrailMaxPerStar;
            minDist = TrailMinDistPx;
            life = TrailLifeSec;
            startA = TrailStartAlpha;
            sizeMul = 1f;
            intensity = SeekTrailIntensity;
        }

        rt.Trails ??= [];
        for (var i = rt.Trails.Count - 1; i >= 0; i--)
        {
            var g = rt.Trails[i];
            if (!GodotObject.IsInstanceValid(g.Node))
            {
                rt.Trails.RemoveAt(i);
                continue;
            }

            g.Age += dt;
            var u = g.MaxLife <= 0.0001f ? 1f : Mathf.Clamp(g.Age / g.MaxLife, 0f, 1f);
            var fade = (1f - u) * (1f - u);
            var baseA = g.StartAlpha * fade * alpha;
            // Core stays hotter/whiter; rim stays saturated blue and softens a touch sooner.
            var rimA = Mathf.Clamp(baseA * TrailHaloAlphaMul * (0.85f + 0.15f * g.Intensity), 0f, 1f);
            var coreA = Mathf.Clamp(baseA * TrailCoreAlphaMul * (0.9f + 0.1f * g.Intensity) * (1f - 0.2f * u), 0f, 1f);
            if (GodotObject.IsInstanceValid(g.Halo))
                g.Halo.Modulate = TrailRimBlue with { A = rimA };
            if (GodotObject.IsInstanceValid(g.Core))
                g.Core.Modulate = WhiteFlash with { A = coreA };
            var shrink = 1f - 0.22f * u;
            g.Node.Scale = new Vector2(shrink, shrink);
            if (u >= 1f)
            {
                g.Node.QueueFree();
                rt.Trails.RemoveAt(i);
            }
        }

        // Spawn while emerging (motion to slots) or while seeking; hover sits still so minDist stops new ghosts.
        var canSpawn = (emergeTrail || rt.Armed) && alpha > 0.08f && dt > 0f;
        if (!canSpawn)
            return;

        if (rt.Trails.Count >= maxTrails)
            return;

        var center = data.Position + data.VisualSize * 0.5f;
        if (!rt.HasTrailAnchor)
        {
            rt.LastTrailCenter = center;
            rt.HasTrailAnchor = true;
            return;
        }

        if (center.DistanceSquaredTo(rt.LastTrailCenter) < minDist * minDist)
            return;

        rt.LastTrailCenter = center;
        SpawnTrailGhost(node, data, rt, life, startA, sizeMul, intensity);
    }

    private static void SpawnTrailGhost(
        Control node,
        DanmakuBullet data,
        DanmakuCeremonialBeastDeathStarRuntime rt,
        float life,
        float startA,
        float sizeMul = 1f,
        float intensity = 1f)
    {
        if (!ResourceLoader.Exists(TexturePath))
            return;

        var texture = GD.Load<Texture2D>(TexturePath);
        if (texture == null)
            return;

        // Constellation recipe: larger bright-blue outer halo + smaller hot-white core.
        var baseSize = data.VisualSize * 0.92f * sizeMul;
        var haloSize = baseSize * TrailHaloRel;
        var coreSize = baseSize * TrailCoreRel;
        var i = Mathf.Clamp(intensity, 0f, 1f);
        var rimA = Mathf.Clamp(startA * TrailHaloAlphaMul * (0.8f + 0.2f * i), 0f, 1f);
        var coreA = Mathf.Clamp(startA * TrailCoreAlphaMul * (0.85f + 0.15f * i), 0f, 1f);

        var root = new Control
        {
            Name = "DeathStarTrail",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = haloSize,
            PivotOffset = haloSize * 0.5f,
            TopLevel = true,
        };

        var halo = new TextureRect
        {
            Name = "Halo",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = haloSize,
            Position = Vector2.Zero,
            PivotOffset = haloSize * 0.5f,
            Material = AdditiveMaterial(),
            Modulate = TrailRimBlue with { A = rimA },
        };

        var core = new TextureRect
        {
            Name = "Core",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = coreSize,
            Position = (haloSize - coreSize) * 0.5f,
            PivotOffset = coreSize * 0.5f,
            Material = AdditiveMaterial(),
            Modulate = WhiteFlash with { A = coreA },
        };

        root.AddChildSafely(halo);
        root.AddChildSafely(core);
        node.AddChildSafely(root);
        root.GlobalPosition = node.GetGlobalTransformWithCanvas()
            * (data.VisualSize * 0.5f) - haloSize * 0.5f;
        root.Rotation = data.RotationRadians;
        rt.Trails!.Add(new DeathStarTrailGhost(root, halo, core, life, startA, i));
    }

    private static void ClearTrails(DanmakuCeremonialBeastDeathStarRuntime rt)
    {
        if (rt.Trails != null)
        {
            foreach (var g in rt.Trails)
            {
                if (GodotObject.IsInstanceValid(g.Node))
                    g.Node.QueueFree();
            }

            rt.Trails.Clear();
        }

        if (rt.Fx != null)
        {
            foreach (var g in rt.Fx)
            {
                if (GodotObject.IsInstanceValid(g.Node))
                    g.Node.QueueFree();
            }

            rt.Fx.Clear();
        }
    }

    /// <summary>
    /// Private additive material. Never bind shared.tres —
    /// EndSimulation/QueueFree must not leave a disposed shared ref for later ticks.
    /// </summary>
    internal static CanvasItemMaterial AdditiveMaterial()
    {
        if (_additive != null && GodotObject.IsInstanceValid(_additive))
            return _additive;

        _additive = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        return _additive;
    }
}

internal sealed class DanmakuCeremonialBeastDeathStarRuntime
{
    internal int Index { get; init; }
    internal float PixelScale { get; init; }
    internal int ArmedDamage { get; init; }
    internal Vector2 EmergeFrom { get; init; }
    internal Vector2 SlotCenter { get; init; }
    internal float EmergeDelaySec { get; init; }
    internal float EmergeDurationSec { get; init; }
    internal float LaunchAtSec { get; init; }
    internal float Elapsed { get; set; }
    internal bool Armed { get; set; }

    /// <summary>
    /// When set, leaving the expanded box starts the fade, and coming back inside clears it.
    /// id=61 feint leaves this false.
    /// </summary>
    internal bool HoldFadeUntilInside { get; init; }
    internal float AppearAlpha { get; set; }
    internal float VisualScale { get; set; } = 1f;
    internal float BaseSpinRadians { get; init; }
    internal float SpinRateRadPerSec { get; init; }
    internal float SpinRadians { get; set; }
    /// <summary>1 → 0 punch after arm/seek starts.</summary>
    internal float LaunchPunch { get; set; }
    /// <summary>1 → 0 white→cyan flash (emerge / launch / near-soul).</summary>
    internal float Brightness { get; set; }
    /// <summary>Formation heartbeat 0..1 while holding.</summary>
    internal float ChargePulse { get; set; }
    internal float TrailBoostRemaining { get; set; }
    internal float SpeedPx { get; set; }
    internal bool DidEmergeBurst { get; set; }
    internal bool PendingEmergeBurst { get; set; }
    internal bool PendingLaunchFlash { get; set; }
    internal bool DidNearSoulPop { get; set; }
    internal bool PendingNearPop { get; set; }
    internal float VelX { get; set; }
    internal float VelY { get; set; }
    internal Vector2 Center { get; set; }
    internal float LastVisualElapsed { get; set; }
    internal float LastFxElapsed { get; set; }
    internal Vector2 LastTrailCenter { get; set; }
    internal bool HasTrailAnchor { get; set; }
    internal List<DeathStarTrailGhost>? Trails { get; set; }
    internal List<DeathStarFxGhost>? Fx { get; set; }
}

internal sealed class DeathStarTrailGhost
{
    internal DeathStarTrailGhost(
        Control node,
        Control halo,
        Control core,
        float maxLife,
        float startAlpha,
        float intensity)
    {
        Node = node;
        Halo = halo;
        Core = core;
        MaxLife = maxLife;
        StartAlpha = startAlpha;
        Intensity = intensity;
    }

    internal Control Node { get; }
    internal Control Halo { get; }
    internal Control Core { get; }
    internal float Age { get; set; }
    internal float MaxLife { get; }
    internal float StartAlpha { get; }
    internal float Intensity { get; }
}

internal sealed class DeathStarFxGhost
{
    internal DeathStarFxGhost(
        Control node,
        float maxLife,
        float endScaleMul,
        bool isRing,
        Vector2 originGlobal,
        float ejectAngle = 0f,
        float ejectSpeedPx = 0f)
    {
        Node = node;
        MaxLife = maxLife;
        EndScaleMul = endScaleMul;
        IsRing = isRing;
        OriginGlobal = originGlobal;
        EjectAngle = ejectAngle;
        EjectSpeedPx = ejectSpeedPx;
    }

    internal Control Node { get; }
    internal float Age { get; set; }
    internal float MaxLife { get; }
    internal float EndScaleMul { get; }
    internal bool IsRing { get; }
    internal Vector2 OriginGlobal { get; }
    internal float EjectAngle { get; }
    internal float EjectSpeedPx { get; }
}
