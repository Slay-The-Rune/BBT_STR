using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=20</c> 枝中戳刺：枝中史莱姆整只站在当前框右侧外面，慢慢跟着灵魂的高度挪（跟不死）。
/// 每一戳放原版 attack：蓄力照常播，冲出去那一帧冻住，把头上那根 <c>twig 1</c> 拉到很长（带一点过冲）、停一下发抖、再缩回来，然后接着播原版的收势。
/// </summary>
internal static partial class DanmakuSlimeTacklePattern
{
    private const string PokeTwigBone = "twig 1";

    /// <summary>骨骼本地长度（setup）。</summary>
    private const float PokeTwigLength = 137.1f;

    private const int PokeCount = 3;

    /// <summary>attack 里蓄力结束、冲出去之前；这一刻锁定瞄准点。</summary>
    private const float PokeAimLockAt = 0.2f;

    /// <summary>冲出去以后的定格帧（原版 0.333～1.0 是一段保持）。</summary>
    private const float PokeFreezeAt = 0.45f;

    /// <summary>原版收势从这里开始。</summary>
    private const float PokeRecoilFrom = 1f;

    private const float PokeRecoilSeconds = 0.47f;

    private const float PokeExtendSeconds = 0.32f;

    private const float PokeHoldSeconds = 0.12f;

    private const float PokeRetractSeconds = 0.22f;

    private const float PokeRestSeconds = 0.3f;

    /// <summary>枝条最多往灵魂方向拧这么多度。</summary>
    private const float PokeMaxAimDegrees = 28f;

    private const float PokeHitThickness = 18f;

    /// <summary>拉长到这么多倍以后才算戳到（刚开始伸时还在身上）。</summary>
    private const float PokeHitFromScale = 1.3f;

    private const float PokeFollowSpeed = 140f;

    private const float PokeFollowSpeedWhileExtended = 40f;

    private const float PokeEnterSeconds = 0.42f;

    private const float PokeAimLead = 0.4f;

    /// <summary>吊在尾钩上时瞄这段时间之前的灵魂位置。站着不动仍会被戳中，走开就打在身后。</summary>
    private const float HookAimHistorySeconds = 0.5f;

    private const float PokeAimFlightSeconds = 0.3f;

    /// <summary>立绘左沿离绿框外沿再留这么一点，避免贴在边线上。</summary>
    private const float PokeOutsideGap = 8f;

    internal static async Task RunPokeyAsync(MonsterModel enemy, int damage)
    {
        DeclineTower(enemy);
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.PlayableBounds;
        var visuals = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
            return;

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        var home = VisualsHome.Capture(visuals);
        var spine = DanmakuSlimeSpine.TryCreate(enemy.Creature);
        var poke = new PokeState();
        DanmakuBullet? body = null;
        DanmakuBullet? twig = null;
        try
        {
            // 吊在尾钩上时身体归甩动管，不要再拖去框外。枝条照样戳。
            var hanging = DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals);
            if (!hanging)
                AttachVisualsToArenaInterior(visuals, arena.Interior);
            if (!hanging)
                body = field.SpawnAt(DanmakuSlimeTackleBullet.Create(damage, visuals), enemy, "slime.pokey.body", 0);
            twig = field.SpawnAt(DanmakuSlimeTwigBullet.Create(damage), enemy, "slime.pokey.twig", 0);
            if (spine != null)
                spine.BeforeWorld = () => ApplyPoke(spine, poke);

            if (!hanging)
                await EnterRightWallAsync(arena, bounds, visuals, enemy);
            var poked = 0;
            var hookAimReady = false;
            while (poked < PokeCount)
            {
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                // 被拽出去或往下掉的时候先别戳。挂稳之后再戳，钩上的第一下才打得到。
                if (DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals))
                {
                    if (!await WaitUntilHookedAsync(field, visuals, enemy))
                        break;

                    if (!hookAimReady
                        && DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsHooked(visuals))
                    {
                        spine?.ResetWorldYSign();
                        hookAimReady = true;
                    }
                }

                if (DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals) && body != null)
                {
                    body.Consumed = true;
                    body = null;
                }

                if (!await PokeOnceAsync(arena, field, bounds, visuals, enemy, spine, poke, twig))
                {
                    if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
                        break;

                    continue;
                }

                poked++;
                await PokeIdleAsync(arena, field, bounds, visuals, enemy, PokeRestSeconds);
            }
        }
        finally
        {
            poke.Active = false;
            if (spine != null)
            {
                spine.BeforeWorld = null;
                spine.Dispose();
            }

            if (twig != null)
            {
                DanmakuSlimeTwigBullet.Deactivate(twig);
                twig.Consumed = true;
            }

            if (body != null)
                body.Consumed = true;

            if (!DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals))
                await home.RestoreAsync(visuals);
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task EnterRightWallAsync(
        DanmakuArena arena,
        Rect2 bounds,
        NCreatureVisuals visuals,
        MonsterModel enemy)
    {
        bounds = arena.PlayableBounds;
        if (DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals))
            return;

        if (!TryWallFeet(arena, bounds, visuals, enemy, out var feet)
            || !TryGetLocalPositionForLocalPoint(visuals, Vector2.Zero, feet, out var local))
            return;

        FaceToward(visuals, -bounds.Size.X);
        await SlideVisualsToLocalAsync(visuals, local, PokeEnterSeconds);
    }

    /// <summary>脚底位置：整只立绘的左沿贴在绿框外沿外侧，身体中心对着灵魂的高度。</summary>
    private static bool TryWallFeet(DanmakuArena arena, Rect2 bounds, NCreatureVisuals visuals, MonsterModel enemy, out Vector2 feet)
    {
        feet = default;
        if (!TryStandRect(visuals, out var rect)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(visuals, out var nowFeet))
            return false;

        var soulY = SoulNow(arena, enemy)?.Y ?? bounds.GetCenter().Y;
        var centerY = ClampBodyCenterY(bounds, rect, soulY);
        var center = new Vector2(StandLeftX(arena, bounds) + rect.Size.X * 0.5f, centerY);
        feet = center + (nowFeet - rect.GetCenter());
        return true;
    }

    /// <summary>整只立绘。判定盒只有身子中间一截，用它贴墙会让画出的半截身子留在框里。</summary>
    private static bool TryStandRect(NCreatureVisuals visuals, out Rect2 rect) =>
        DanmakuSlimeTackleBullet.TryGetVisualFieldRect(visuals, out rect);

    /// <summary>可玩区右缘再过绿框，立绘左沿停在这里。</summary>
    private static float StandLeftX(DanmakuArena arena, Rect2 bounds) =>
        bounds.End.X + arena.CurrentFrameThickness + PokeOutsideGap;

    private static float ClampBodyCenterY(Rect2 bounds, Rect2 body, float y)
    {
        var min = bounds.Position.Y + body.Size.Y * 0.5f + 4f;
        var max = bounds.End.Y - body.Size.Y * 0.5f - 4f;
        if (min > max)
            return (bounds.Position.Y + bounds.End.Y) * 0.5f;

        return Mathf.Clamp(y, min, max);
    }

    /// <summary>高度慢慢追灵魂，横向一直把整只立绘留在框外。</summary>
    private static void FollowSoulHeight(
        DanmakuArena arena,
        Rect2 bounds,
        NCreatureVisuals visuals,
        MonsterModel enemy,
        float dt,
        float speed)
    {
        bounds = arena.PlayableBounds;
        if (DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals))
            return;

        if (!TryStandRect(visuals, out var rect)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(visuals, out var feet))
            return;

        var soulY = SoulNow(arena, enemy)?.Y ?? rect.GetCenter().Y;
        var targetY = ClampBodyCenterY(bounds, rect, soulY);
        var dy = MoveToward(rect.GetCenter().Y, targetY, speed * dt) - rect.GetCenter().Y;
        var dx = StandLeftX(arena, bounds) - rect.Position.X;
        MoveVisualsSoLocalPointAt(visuals, Vector2.Zero, feet + new Vector2(dx, dy));
    }

    private static async Task PokeIdleAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals visuals,
        MonsterModel enemy,
        float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            FollowSoulHeight(arena, arena.PlayableBounds, visuals, enemy, dt, PokeFollowSpeed);
        }
    }

    /// <summary>等原版 attack 播到 <paramref name="trackSeconds"/>（最多等 <paramref name="timeout"/>），期间照样追高度。</summary>
    private static async Task WaitAttackTrackAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals visuals,
        MonsterModel enemy,
        DanmakuSlimeSpine? spine,
        float trackSeconds,
        float timeout,
        float followSpeed)
    {
        var elapsed = 0f;
        while (elapsed < timeout)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            FollowSoulHeight(arena, arena.PlayableBounds, visuals, enemy, dt, followSpeed);
            if (spine?.CurrentAnimationName() is { } anim
                && anim.Contains("attack", StringComparison.OrdinalIgnoreCase)
                && spine.TrackTime() >= trackSeconds)
                return;
        }
    }

    /// <summary>还在被拽、还没挂上尾钩。这一戳的瞄准是旧的，作废重来。</summary>
    private static bool GrabbedBeforeHook(NCreatureVisuals visuals) =>
        DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals)
        && !DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsHooked(visuals);

    private static async Task<bool> WaitUntilHookedAsync(
        DanmakuBulletField field,
        NCreatureVisuals visuals,
        MonsterModel enemy)
    {
        while (GrabbedBeforeHook(visuals))
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
                return false;

            await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        return IsFieldActive(field) && !enemy.Creature.IsDead && GodotObject.IsInstanceValid(visuals);
    }

    private static bool AbandonPoke(NCreatureVisuals visuals, PokeState poke, DanmakuBullet? twig)
    {
        if (!GrabbedBeforeHook(visuals))
            return false;

        poke.Active = false;
        poke.Scale = 1f;
        if (twig != null)
            DanmakuSlimeTwigBullet.Deactivate(twig);
        return true;
    }

    /// <returns>这一戳打完了。被拎走、还没挂上时返回 false，不计入三下。</returns>
    private static async Task<bool> PokeOnceAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals visuals,
        MonsterModel enemy,
        DanmakuSlimeSpine? spine,
        PokeState poke,
        DanmakuBullet? twig)
    {
        TriggerAttack(enemy);
        await WaitAttackTrackAsync(arena, field, bounds, visuals, enemy, spine, PokeAimLockAt, 0.5f, PokeFollowSpeed);
        if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
            return false;

        if (AbandonPoke(visuals, poke, twig))
            return false;

        var aimFrom = TwigSegmentField(spine, visuals, out var o, out _) ? o : BodyLeftCenter(visuals, bounds);
        var aim = PokeAim(arena, enemy, visuals, aimFrom, bounds);

        await WaitAttackTrackAsync(
            arena, field, bounds, visuals, enemy, spine,
            PokeFreezeAt, PokeFreezeAt - PokeAimLockAt + 0.25f, PokeFollowSpeedWhileExtended);
        if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
            return false;

        if (AbandonPoke(visuals, poke, twig))
            return false;

        spine?.Freeze(PokeFreezeAt);
        await DanmakuFrameWait.NextClampedDeltaAsync();

        poke.BaseRotation = spine?.ReadBone(PokeTwigBone, "get_rotation", 160f) ?? 160f;
        poke.BaseScaleX = spine?.ReadBone(PokeTwigBone, "get_scale_x", 1.6f) ?? 1.6f;
        poke.Scale = 1f;

        var hasSegment = TwigSegmentField(spine, visuals, out var origin, out var tip);
        if (!hasSegment)
        {
            origin = BodyLeftCenter(visuals, bounds);
            tip = origin + Vector2.Left * 60f;
        }

        var restAngle = (tip - origin).Angle();
        var turn = Mathf.Clamp(
            Mathf.Wrap((aim - origin).Angle() - restAngle, -Mathf.Pi, Mathf.Pi),
            -Mathf.DegToRad(PokeMaxAimDegrees),
            Mathf.DegToRad(PokeMaxAimDegrees));
        // Spine 本地角是 Y 朝上逆时针；画面 Y 朝下，所以没翻转时要取反，横向翻转（det<0）再反一次。
        var flipSign = BasisDeterminant(visuals) >= 0f ? -1f : 1f;
        poke.RotationDelta = Mathf.RadToDeg(turn) * flipSign;
        poke.Active = spine != null;

        var restLength = Mathf.Max(8f, origin.DistanceTo(tip));
        var dir = Vector2.FromAngle(restAngle + turn);
        bounds = arena.PlayableBounds;
        var maxScale = Mathf.Clamp((RayToBoxEdge(origin, dir, bounds) + 6f) / restLength, 1.5f, 14f);
        DanmakuCombatSounds.PlayWideSlashLow(1.35f);

        var signChecked = spine == null || Mathf.Abs(turn) < 0.05f;
        var t = 0f;
        var total = PokeExtendSeconds + PokeHoldSeconds + PokeRetractSeconds;
        while (t < total)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
                break;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            t += dt;
            if (AbandonPoke(visuals, poke, twig))
            {
                spine?.ResumeFrom(PokeRecoilFrom);
                return false;
            }

            bounds = arena.PlayableBounds;
            FollowSoulHeight(arena, bounds, visuals, enemy, dt, PokeFollowSpeedWhileExtended);
            if (TwigSegmentField(spine, visuals, out var liveOrigin, out _))
                maxScale = Mathf.Clamp((RayToBoxEdge(liveOrigin, dir, bounds) + 6f) / restLength, 1.5f, 14f);
            poke.Scale = PokeScaleAt(t, maxScale);

            if (hasSegment && TwigSegmentField(spine, visuals, out origin, out tip))
            {
                // 吊着时身体自己在转。骨骼还停在原处就比，误差会大于转角，把正确的朝向反过来。等它先动起来。
                if (!signChecked && t > 0.05f)
                {
                    var live = (tip - origin).Angle();
                    var moved = Mathf.Abs(Mathf.Wrap(live - restAngle, -Mathf.Pi, Mathf.Pi));
                    var hooked = DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsHooked(visuals);
                    var boneReady = !hooked || moved >= 0.04f || t >= 0.15f;
                    if (boneReady)
                    {
                        var targetAngle = restAngle + turn;
                        var error = Mathf.Abs(Mathf.Wrap(live - targetAngle, -Mathf.Pi, Mathf.Pi));
                        var limit = Mathf.Abs(turn) + (hooked ? 0.12f : 0f);
                        if (error > limit)
                            poke.RotationDelta = -poke.RotationDelta;
                        signChecked = true;
                    }
                }
            }
            else
            {
                origin = BodyLeftCenter(visuals, bounds);
                tip = origin + dir * restLength * poke.Scale;
            }

            if (twig != null)
                DanmakuSlimeTwigBullet.SetSegment(twig, origin, tip, PokeHitThickness, poke.Scale >= PokeHitFromScale);
        }

        poke.Active = false;
        poke.Scale = 1f;
        if (twig != null)
            DanmakuSlimeTwigBullet.Deactivate(twig);
        spine?.ResumeFrom(PokeRecoilFrom);
        await PokeIdleAsync(arena, field, arena.PlayableBounds, visuals, enemy, PokeRecoilSeconds);
        return true;
    }

    /// <summary>伸：过冲缓出（冲过头一点再回到最长）；停：小幅发抖；缩：先慢后快收回。</summary>
    private static float PokeScaleAt(float t, float maxScale)
    {
        if (t < PokeExtendSeconds)
            return 1f + (maxScale - 1f) * EaseOutBack(t / PokeExtendSeconds);

        t -= PokeExtendSeconds;
        if (t < PokeHoldSeconds)
            return maxScale * (1f + Mathf.Sin(t * 70f) * 0.015f);

        t -= PokeHoldSeconds;
        var u = Mathf.Clamp(t / PokeRetractSeconds, 0f, 1f);
        var ease = u * u * (3f - 2f * u);
        return Mathf.Lerp(maxScale, 1f, ease);
    }

    private static void ApplyPoke(DanmakuSlimeSpine spine, PokeState poke)
    {
        if (!poke.Active)
            return;

        spine.SetBoneRotation(PokeTwigBone, poke.BaseRotation + poke.RotationDelta);
        spine.SetBoneScaleX(PokeTwigBone, poke.BaseScaleX * poke.Scale);
    }

    private static bool TwigSegmentField(DanmakuSlimeSpine? spine, NCreatureVisuals visuals, out Vector2 origin, out Vector2 tip)
    {
        origin = tip = default;
        if (spine == null || !GodotObject.IsInstanceValid(visuals)
            || !spine.TryBoneSegmentGlobal(PokeTwigBone, PokeTwigLength, out var o, out var t))
            return false;

        var fo = DanmakuCoordBridge.TryGlobalToBulletField(o);
        var ft = DanmakuCoordBridge.TryGlobalToBulletField(t);
        if (fo == null || ft == null)
            return false;

        origin = fo.Value;
        tip = ft.Value;
        return true;
    }

    private static Vector2 BodyLeftCenter(NCreatureVisuals visuals, Rect2 bounds) =>
        DanmakuSlimeTackleBullet.TryGetBodyFieldRect(visuals, out var rect)
            ? new Vector2(rect.Position.X, rect.GetCenter().Y)
            : new Vector2(bounds.End.X - 40f, bounds.GetCenter().Y);

    private static Vector2 PokeAim(
        DanmakuArena arena,
        MonsterModel enemy,
        NCreatureVisuals visuals,
        Vector2 from,
        Rect2 bounds)
    {
        var soul = DanmakuSlimeAim.PickSoul(arena, enemy);
        if (soul == null)
            return from + Vector2.Left * 100f;

        // 吊着时枝条从框心伸出去，预判会锁死走位。改打灵魂刚才的位置。
        if (DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsHooked(visuals))
            return DanmakuSlimeAim.ClampInside(bounds, soul.GetTrailSampleCenterAgo(HookAimHistorySeconds), 8f);

        return DanmakuSlimeAim.Intercept(from, soul, _ => PokeAimFlightSeconds, PokeAimLead, bounds, 8f);
    }

    /// <summary>从 <paramref name="origin"/> 沿 <paramref name="dir"/> 到框边的距离。</summary>
    private static float RayToBoxEdge(Vector2 origin, Vector2 dir, Rect2 bounds)
    {
        var best = float.MaxValue;
        if (dir.X < -0.001f)
            best = Mathf.Min(best, (origin.X - bounds.Position.X) / -dir.X);
        if (dir.X > 0.001f)
            best = Mathf.Min(best, (bounds.End.X - origin.X) / dir.X);
        if (dir.Y < -0.001f)
            best = Mathf.Min(best, (origin.Y - bounds.Position.Y) / -dir.Y);
        if (dir.Y > 0.001f)
            best = Mathf.Min(best, (bounds.End.Y - origin.Y) / dir.Y);
        return best == float.MaxValue ? bounds.Size.X : Mathf.Max(0f, best);
    }

    private static float BasisDeterminant(NCreatureVisuals visuals)
    {
        var xf = visuals.GetGlobalTransformWithCanvas();
        return xf.X.X * xf.Y.Y - xf.X.Y * xf.Y.X;
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private sealed class PokeState
    {
        internal bool Active { get; set; }

        internal float BaseRotation { get; set; }

        internal float BaseScaleX { get; set; }

        internal float RotationDelta { get; set; }

        internal float Scale { get; set; } = 1f;
    }
}
