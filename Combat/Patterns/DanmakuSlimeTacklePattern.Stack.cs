using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuSlimeTacklePattern
{
    private const float StackJoinTimeoutSeconds = 0.55f;

    private const float StackMountSeconds = 0.36f;

    private const float StackMountHopSeconds = 0.28f;

    private const float StackBesidePx = 28f;

    private const float StackSearchSeconds = 0.82f;

    private const float StackSearchSpeed = 108f;

    private const float StackBumpSeconds = 0.4f;

    private const float StackBumpApexPx = 56f;

    private const float StackLaunchAtT = 0.48f;

    private const float StackRiderJumpSeconds = 0.62f;

    private const float StackRiderApexPx = 102f;

    private const float StackInterceptSpeed = 360f;

    private const float StackCatchRestSeconds = 0.14f;

    private const float StackCycleMinSeconds = 1.9f;

    private static readonly object StackGate = new();

    private static StackRendezvous? _openRendezvous;

    private static async Task<TackleStackSession?> TryJoinStackAsync(MonsterModel enemy)
    {
        if (CountLivingTackleSlimes(enemy) != 2)
            return null;

        StackRendezvous rendezvous;
        lock (StackGate)
        {
            _openRendezvous ??= new StackRendezvous();
            rendezvous = _openRendezvous;
            if (!RendezvousHas(rendezvous, enemy))
                rendezvous.Members.Add(enemy);

            TryCompleteRendezvous(rendezvous);
        }

        if (rendezvous.Session != null)
            return rendezvous.Session;

        await WaitUntilAsync(
            () => rendezvous.Session != null || enemy.Creature.IsDead,
            StackJoinTimeoutSeconds);

        if (rendezvous.Session != null)
            return rendezvous.Session;

        lock (StackGate)
        {
            if (ReferenceEquals(_openRendezvous, rendezvous))
            {
                RemoveFromRendezvous(rendezvous, enemy);
                if (rendezvous.Members.Count == 0)
                    _openRendezvous = null;
            }
        }

        return null;
    }

    private static void TryCompleteRendezvous(StackRendezvous rendezvous)
    {
        if (rendezvous.Session != null || rendezvous.Members.Count < 2)
            return;

        MonsterModel? first = null;
        MonsterModel? second = null;
        foreach (var member in rendezvous.Members)
        {
            if (member.Creature.IsDead)
                continue;
            if (first == null)
                first = member;
            else
            {
                second = member;
                break;
            }
        }

        if (first == null || second == null)
            return;

        AssignStackRoles(first, second, out var carrier, out var rider);
        rendezvous.Session = new TackleStackSession(carrier, rider);
        if (ReferenceEquals(_openRendezvous, rendezvous))
            _openRendezvous = null;
    }

    private static bool RendezvousHas(StackRendezvous rendezvous, MonsterModel enemy)
    {
        foreach (var member in rendezvous.Members)
        {
            if (ReferenceEquals(member, enemy))
                return true;
        }

        return false;
    }

    private static void RemoveFromRendezvous(StackRendezvous rendezvous, MonsterModel enemy)
    {
        for (var i = rendezvous.Members.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(rendezvous.Members[i], enemy))
                rendezvous.Members.RemoveAt(i);
        }
    }

    private static void AssignStackRoles(
        MonsterModel a,
        MonsterModel b,
        out MonsterModel carrier,
        out MonsterModel rider)
    {
        if (CompareSlimeSize(a, b) >= 0)
        {
            carrier = a;
            rider = b;
        }
        else
        {
            carrier = b;
            rider = a;
        }
    }

    private static int CompareSlimeSize(MonsterModel a, MonsterModel b)
    {
        var rank = SizeClass(a).CompareTo(SizeClass(b));
        if (rank != 0)
            return rank;

        rank = a.Creature.MaxHp.CompareTo(b.Creature.MaxHp);
        if (rank != 0)
            return rank;

        rank = EstimateBulk(a).CompareTo(EstimateBulk(b));
        if (rank != 0)
            return rank;

        return NamedSize(a).CompareTo(NamedSize(b));
    }

    private static int SizeClass(MonsterModel monster) =>
        monster is LeafSlimeM or TwigSlimeM ? 2 : 1;

    private static int NamedSize(MonsterModel monster) =>
        monster switch
        {
            LeafSlimeM or TwigSlimeM => 3,
            LeafSlimeS => 2,
            TwigSlimeS => 1,
            _ => 0,
        };

    private static float EstimateBulk(MonsterModel monster)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(monster.Creature)?.Visuals;
        if (visuals != null
            && GodotObject.IsInstanceValid(visuals)
            && DanmakuSlimeTackleBullet.TryGetBodyFieldRect(visuals, out var rect))
            return rect.Size.X * rect.Size.Y;

        return monster switch
        {
            LeafSlimeM or TwigSlimeM => 4000f,
            LeafSlimeS => 220f,
            TwigSlimeS => 180f,
            _ => 100f,
        };
    }

    private static int CountLivingTackleSlimes(MonsterModel enemy)
    {
        var combatState = enemy.CombatState;
        if (combatState == null)
            return 0;

        var count = 0;
        foreach (var creature in combatState.Enemies)
        {
            if (!creature.IsAlive || !IsFloorSlime(creature.Monster))
                continue;
            if (creature.Monster!.NextMove.Id == "TACKLE_MOVE")
                count++;
        }

        return count;
    }

    private static async Task DriveStackAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel carrier,
        TackleStackSession stack)
    {
        try
        {
            await stack.WaitBoundAsync();
            var carrierVisuals = stack.CarrierVisuals;
            var riderVisuals = stack.RiderVisuals;
            if (carrierVisuals == null || riderVisuals == null
                || !GodotObject.IsInstanceValid(carrierVisuals)
                || !GodotObject.IsInstanceValid(riderVisuals))
                return;

            EnsureRiderDrawsOnTop(carrierVisuals, riderVisuals);
            await MountStackAsync(arena, field, bounds, carrier, stack, carrierVisuals, riderVisuals);
            if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals))
                return;

            stack.AttackStartMsec = Time.GetTicksMsec();
            var startMsec = stack.AttackStartMsec;

            while (IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals)
                   && ElapsedSeconds(startMsec) + StackCycleMinSeconds <= DurationSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals))
                    break;

                await SearchOnFloorAsync(
                    arena, field, bounds, carrier, stack, carrierVisuals, riderVisuals, startMsec);
                if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals)
                    || ElapsedSeconds(startMsec) + StackBumpSeconds + StackRiderJumpSeconds > DurationSeconds)
                    break;

                await LaunchAndCatchAsync(
                    arena, field, bounds, carrier, stack, carrierVisuals, riderVisuals, startMsec);
            }

            if (IsFieldActive(field) && !carrier.Creature.IsDead && stack.Rider.Creature.IsDead)
            {
                stack.SetRiderMounted(false);
                var hop = ResolveHop(carrier);
                await RunSoloHopLoopAsync(arena, field, bounds, carrierVisuals, carrier, hop, startMsec);
                return;
            }

            var remaining = DurationSeconds - ElapsedSeconds(startMsec);
            while (remaining > 0f
                   && IsFieldActive(field)
                   && !carrier.Creature.IsDead
                   && GodotObject.IsInstanceValid(carrierVisuals))
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || carrier.Creature.IsDead)
                    break;

                if (!stack.Rider.Creature.IsDead && GodotObject.IsInstanceValid(riderVisuals))
                    SnapRiderToCarrierHead(carrierVisuals, riderVisuals);

                remaining -= await DanmakuFrameWait.NextClampedDeltaAsync();
            }
        }
        finally
        {
            stack.SetRiderMounted(false);
            stack.NotifyDriverFinished(carrier.Creature.IsDead);
        }
    }

    private static async Task RideStackAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals? visuals,
        MonsterModel enemy,
        TackleStackSession stack)
    {
        await stack.WaitBoundAsync();
        await stack.WaitDoneAsync();
        if (!stack.RiderShouldSolo || !IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        if (visuals != null && GodotObject.IsInstanceValid(visuals))
            await DropFeetToFloorAsync(visuals, bounds);

        var startMsec = stack.AttackStartMsec != 0
            ? stack.AttackStartMsec
            : Time.GetTicksMsec();
        var hop = ResolveHop(enemy);
        await RunSoloHopLoopAsync(arena, field, bounds, visuals, enemy, hop, startMsec);
    }

    private static async Task MountStackAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel carrier,
        TackleStackSession stack,
        NCreatureVisuals carrierVisuals,
        NCreatureVisuals riderVisuals)
    {
        var soul = PickSoulFieldPoint(arena, carrier) ?? bounds.GetCenter();
        var stackX = PredictLaunchX(arena, bounds, carrierVisuals, carrier, wander: false);
        var side = soul.X >= stackX ? 1f : -1f;
        var riderFloorX = ClampFloorX(bounds, riderVisuals, stackX + side * StackBesidePx);
        var floorY = ResolveFloorY(bounds);

        if (!TryGetLocalPositionForLocalPoint(carrierVisuals, Vector2.Zero, new Vector2(stackX, floorY), out var carrierLocal)
            || !TryGetLocalPositionForLocalPoint(riderVisuals, Vector2.Zero, new Vector2(riderFloorX, floorY), out var riderLocal))
            return;

        FaceToward(carrierVisuals, soul.X - stackX);
        FaceToward(riderVisuals, stackX - riderFloorX);

        await Task.WhenAll(
            SlideVisualsToLocalAsync(carrierVisuals, carrierLocal, StackMountSeconds),
            SlideVisualsToLocalAsync(riderVisuals, riderLocal, StackMountSeconds));

        if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals))
            return;

        await HopOntoHeadAsync(field, carrier, stack, carrierVisuals, riderVisuals);
    }

    private static async Task HopOntoHeadAsync(
        DanmakuBulletField field,
        MonsterModel carrier,
        TackleStackSession stack,
        NCreatureVisuals carrierVisuals,
        NCreatureVisuals riderVisuals)
    {
        if (!DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(riderVisuals, out var startCenter)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(riderVisuals, out var startFeet)
            || !DanmakuSlimeTackleBullet.TryGetSitFieldPoint(carrierVisuals, out var sit))
            return;

        var landFeet = sit;
        var landCenter = startCenter + (landFeet - startFeet);
        var midX = (startCenter.X + landCenter.X) * 0.5f;
        var apexY = Mathf.Min(startCenter.Y, landCenter.Y) - 72f;
        var control = new Vector2(midX, apexY);
        var centerLocal = DanmakuSlimeTackleBullet.GetBodyCenterLocal(riderVisuals);
        var elapsed = 0f;

        while (elapsed < StackMountHopSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals))
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            var t = SlamEase(Mathf.Clamp(elapsed / StackMountHopSeconds, 0f, 1f));
            if (DanmakuSlimeTackleBullet.TryGetSitFieldPoint(carrierVisuals, out sit))
            {
                landFeet = sit;
                landCenter = startCenter + (landFeet - startFeet);
                control = new Vector2((startCenter.X + landCenter.X) * 0.5f, apexY);
            }

            MoveVisualsSoLocalPointAt(
                riderVisuals,
                centerLocal,
                SampleQuadratic(startCenter, control, landCenter, t));
        }

        SnapRiderToCarrierHead(carrierVisuals, riderVisuals);
        stack.SetRiderMounted(true);
    }

    private static async Task SearchOnFloorAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel carrier,
        TackleStackSession stack,
        NCreatureVisuals carrierVisuals,
        NCreatureVisuals riderVisuals,
        ulong startMsec)
    {
        stack.SetRiderMounted(true);
        var elapsed = 0f;
        var retargetAt = 0f;
        var targetX = PredictLaunchX(arena, bounds, carrierVisuals, carrier, wander: true);

        while (elapsed < StackSearchSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals)
                || ElapsedSeconds(startMsec) >= DurationSeconds)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            if (elapsed >= retargetAt)
            {
                var settle = elapsed > StackSearchSeconds - 0.22f;
                targetX = PredictLaunchX(arena, bounds, carrierVisuals, carrier, wander: !settle);
                retargetAt += 0.16f;
            }

            if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(carrierVisuals, out var feet))
                return;

            var dx = MoveToward(feet.X, targetX, StackSearchSpeed * dt) - feet.X;
            FaceToward(carrierVisuals, dx);
            SetFeetOnFloor(carrierVisuals, bounds, feet.X + dx);
            SnapRiderToCarrierHead(carrierVisuals, riderVisuals);
        }
    }

    private static async Task LaunchAndCatchAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel carrier,
        TackleStackSession stack,
        NCreatureVisuals carrierVisuals,
        NCreatureVisuals riderVisuals,
        ulong startMsec)
    {
        if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(carrierVisuals, out var startFeet)
            || !DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(carrierVisuals, out var startCenter))
            return;

        var soul = PickSoulFieldPoint(arena, carrier) ?? bounds.GetCenter();
        float bumpDir = Mathf.Sign(soul.X - startCenter.X);
        if (bumpDir == 0f)
            bumpDir = 1f;
        var bumpLandX = ClampFloorX(bounds, carrierVisuals, startFeet.X + bumpDir * 18f);
        FaceToward(carrierVisuals, bumpLandX - startFeet.X);
        MatchRiderFacing(carrierVisuals, riderVisuals);

        if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(carrierVisuals, out startFeet)
            || !DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(carrierVisuals, out startCenter))
            return;

        var bumpLandFeet = new Vector2(bumpLandX, ResolveFloorY(bounds));
        var bumpLandCenter = startCenter + (bumpLandFeet - startFeet);
        var bumpApexY = Mathf.Max(
            bounds.Position.Y + 20f,
            Mathf.Min(startCenter.Y, bumpLandCenter.Y) - StackBumpApexPx * 2f);
        var bumpControl = new Vector2((startCenter.X + bumpLandCenter.X) * 0.5f, bumpApexY);
        var carrierCenterLocal = DanmakuSlimeTackleBullet.GetBodyCenterLocal(carrierVisuals);
        var riderCenterLocal = DanmakuSlimeTackleBullet.GetBodyCenterLocal(riderVisuals);

        var entry = carrier.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
        _ = CreatureCmd.TriggerAnim(carrier.Creature, "Attack", 0.15f);

        var bumpElapsed = 0f;
        var riderElapsed = -1f;
        var safety = 0f;
        var catchX = bumpLandX;
        RiderFlight? flight = null;

        while (safety < StackBumpSeconds + StackRiderJumpSeconds + 0.45f)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals)
                || ElapsedSeconds(startMsec) >= DurationSeconds)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            safety += dt;
            bumpElapsed += dt;

            var bumpT = SlamEase(Mathf.Clamp(bumpElapsed / StackBumpSeconds, 0f, 1f));
            var bumpSample = SampleQuadratic(startCenter, bumpControl, bumpLandCenter, bumpT);

            if (riderElapsed < 0f && bumpT >= StackLaunchAtT)
            {
                flight = TryComputeRiderFlight(arena, bounds, carrier, carrierVisuals, riderVisuals);
                if (flight != null)
                {
                    catchX = flight.Value.LandFeet.X;
                    riderElapsed = 0f;
                    stack.SetRiderMounted(false);
                    var riderEntry = stack.Rider.Id.Entry.ToLowerInvariant();
                    SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{riderEntry}/{riderEntry}_attack");
                    _ = CreatureCmd.TriggerAnim(stack.Rider.Creature, "Attack", 0.15f);
                }
                else if (bumpElapsed >= StackBumpSeconds)
                {
                    break;
                }
            }

            if (bumpElapsed < StackBumpSeconds)
            {
                var carrierCenter = bumpSample;
                if (flight != null
                    && DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(carrierVisuals, out var liveCenter))
                {
                    var nx = MoveToward(liveCenter.X, catchX, StackInterceptSpeed * dt);
                    carrierCenter = new Vector2(nx, bumpSample.Y);
                }

                MoveVisualsSoLocalPointAt(carrierVisuals, carrierCenterLocal, carrierCenter);
            }
            else if (DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(carrierVisuals, out var feet))
            {
                var nx = MoveToward(feet.X, catchX, StackInterceptSpeed * dt);
                FaceToward(carrierVisuals, nx - feet.X);
                SetFeetOnFloor(carrierVisuals, bounds, nx);
            }

            if (riderElapsed < 0f)
            {
                SnapRiderToCarrierHead(carrierVisuals, riderVisuals);
            }
            else if (flight != null)
            {
                riderElapsed += dt;
                var rt = SlamEase(Mathf.Clamp(riderElapsed / flight.Value.Seconds, 0f, 1f));
                MoveVisualsSoLocalPointAt(
                    riderVisuals,
                    riderCenterLocal,
                    SampleQuadratic(flight.Value.StartCenter, flight.Value.Control, flight.Value.LandCenter, rt));
            }

            var carrierReady = bumpElapsed >= StackBumpSeconds
                && DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(carrierVisuals, out var settled)
                && Mathf.Abs(settled.X - catchX) <= 4f;
            var riderReady = flight != null && riderElapsed >= flight.Value.Seconds;
            if (flight != null && riderReady && (carrierReady || bumpElapsed >= StackBumpSeconds + 0.35f))
                break;
        }

        SetFeetOnFloor(carrierVisuals, bounds, catchX);
        SnapRiderToCarrierHead(carrierVisuals, riderVisuals);
        stack.SetRiderMounted(true);
        if (IsFieldActive(field) && !carrier.Creature.IsDead)
            DanmakuCombatSounds.PlayPhrogLandImpact();

        await WaitSecondsBounded(StackCatchRestSeconds, field, carrier, startMsec, DurationSeconds);
        if (IsStackAlive(field, carrier, stack, carrierVisuals, riderVisuals))
            SnapRiderToCarrierHead(carrierVisuals, riderVisuals);
    }

    private static RiderFlight? TryComputeRiderFlight(
        DanmakuArena arena,
        Rect2 bounds,
        MonsterModel carrier,
        NCreatureVisuals carrierVisuals,
        NCreatureVisuals riderVisuals)
    {
        if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(riderVisuals, out var startFeet)
            || !DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(riderVisuals, out var startCenter))
            return null;

        var soul = PickSoulFieldPoint(arena, carrier) ?? bounds.GetCenter();
        float dir = Mathf.Sign(soul.X - startCenter.X);
        if (dir == 0f)
            dir = 1f;

        var landX = ClampFloorX(
            bounds,
            riderVisuals,
            soul.X + dir * (32f + carrier.Rng.NextFloat() * 28f));
        var landFeet = new Vector2(landX, ResolveCatchFeetY(bounds, carrierVisuals));
        var landCenter = startCenter + (landFeet - startFeet);
        var midX = Mathf.Lerp((startCenter.X + landCenter.X) * 0.5f, soul.X, 0.62f);
        var floorY = Mathf.Min(startCenter.Y, landCenter.Y);
        var apexY = Mathf.Max(bounds.Position.Y + 16f, floorY - StackRiderApexPx * 2f);
        var control = new Vector2(midX, apexY);
        return new RiderFlight(startCenter, control, landCenter, landFeet, StackRiderJumpSeconds);
    }

    private static float ResolveCatchFeetY(Rect2 bounds, NCreatureVisuals carrierVisuals)
    {
        var floorY = ResolveFloorY(bounds);
        if (!DanmakuSlimeTackleBullet.TryGetSitFieldPoint(carrierVisuals, out var sit)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(carrierVisuals, out var feet))
            return floorY - 48f;

        return floorY - (feet.Y - sit.Y);
    }

    private static float PredictLaunchX(
        DanmakuArena arena,
        Rect2 bounds,
        NCreatureVisuals carrierVisuals,
        MonsterModel carrier,
        bool wander)
    {
        var soul = PickSoulFieldPoint(arena, carrier) ?? bounds.GetCenter();
        var side = soul.X >= bounds.GetCenter().X ? -1f : 1f;
        var x = soul.X + side * (52f + carrier.Rng.NextFloat() * 18f);
        if (wander)
            x += (carrier.Rng.NextFloat() * 2f - 1f) * 34f;

        return ClampFloorX(bounds, carrierVisuals, x);
    }

    private static void SnapRiderToCarrierHead(NCreatureVisuals carrierVisuals, NCreatureVisuals riderVisuals)
    {
        if (!GodotObject.IsInstanceValid(carrierVisuals) || !GodotObject.IsInstanceValid(riderVisuals))
            return;
        if (!DanmakuSlimeTackleBullet.TryGetSitFieldPoint(carrierVisuals, out var sit))
            return;

        MoveVisualsSoLocalPointAt(riderVisuals, Vector2.Zero, sit);
        MatchRiderFacing(carrierVisuals, riderVisuals);
    }

    private static void MatchRiderFacing(NCreatureVisuals carrierVisuals, NCreatureVisuals riderVisuals)
    {
        if (!GodotObject.IsInstanceValid(carrierVisuals) || !GodotObject.IsInstanceValid(riderVisuals))
            return;

        var mag = Mathf.Abs(riderVisuals.Scale.X) < 0.01f ? 1f : Mathf.Abs(riderVisuals.Scale.X);
        riderVisuals.Scale = new Vector2(carrierVisuals.Scale.X < 0f ? -mag : mag, riderVisuals.Scale.Y);
    }

    private static void SetFeetOnFloor(NCreatureVisuals visuals, Rect2 bounds, float x)
    {
        if (!GodotObject.IsInstanceValid(visuals))
            return;

        var feet = new Vector2(ClampFloorX(bounds, visuals, x), ResolveFloorY(bounds));
        MoveVisualsSoLocalPointAt(visuals, Vector2.Zero, feet);
    }

    private static void EnsureRiderDrawsOnTop(NCreatureVisuals carrierVisuals, NCreatureVisuals riderVisuals)
    {
        var parent = riderVisuals.GetParent();
        if (parent == null || parent != carrierVisuals.GetParent())
            return;

        carrierVisuals.ZIndex = 1;
        riderVisuals.ZIndex = 1;
        parent.MoveChild(riderVisuals, parent.GetChildCount() - 1);
    }

    private static async Task DropFeetToFloorAsync(NCreatureVisuals visuals, Rect2 bounds)
    {
        if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(visuals, out var feet))
            return;

        var target = new Vector2(ClampFloorX(bounds, visuals, feet.X), ResolveFloorY(bounds));
        if (!TryGetLocalPositionForLocalPoint(visuals, Vector2.Zero, target, out var local))
            return;

        await SlideVisualsToLocalAsync(visuals, local, 0.22f);
    }

    private static bool IsStackAlive(
        DanmakuBulletField field,
        MonsterModel carrier,
        TackleStackSession stack,
        NCreatureVisuals carrierVisuals,
        NCreatureVisuals riderVisuals) =>
        IsFieldActive(field)
        && !carrier.Creature.IsDead
        && !stack.Rider.Creature.IsDead
        && GodotObject.IsInstanceValid(carrierVisuals)
        && GodotObject.IsInstanceValid(riderVisuals);

    private static float MoveToward(float current, float target, float maxDelta)
    {
        var delta = target - current;
        if (Mathf.Abs(delta) <= maxDelta)
            return target;

        return current + Mathf.Sign(delta) * maxDelta;
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds && !predicate())
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private readonly record struct RiderFlight(
        Vector2 StartCenter,
        Vector2 Control,
        Vector2 LandCenter,
        Vector2 LandFeet,
        float Seconds);

    private sealed class StackRendezvous
    {
        internal readonly List<MonsterModel> Members = [];

        internal TackleStackSession? Session;
    }

    private sealed class TackleStackSession
    {
        private readonly TaskCompletionSource _bound =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource _done =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _bindCount;

        internal TackleStackSession(MonsterModel carrier, MonsterModel rider)
        {
            Carrier = carrier;
            Rider = rider;
        }

        internal MonsterModel Carrier { get; }

        internal MonsterModel Rider { get; }

        internal NCreatureVisuals? CarrierVisuals { get; private set; }

        internal NCreatureVisuals? RiderVisuals { get; private set; }

        internal DanmakuBullet? RiderHitbox { get; private set; }

        internal bool RiderShouldSolo { get; private set; }

        internal ulong AttackStartMsec { get; set; }

        internal bool IsCarrier(MonsterModel enemy) =>
            ReferenceEquals(enemy, Carrier);

        internal void Bind(MonsterModel enemy, NCreatureVisuals? visuals, DanmakuBullet? hitbox)
        {
            if (IsCarrier(enemy))
            {
                CarrierVisuals = visuals;
            }
            else
            {
                RiderVisuals = visuals;
                RiderHitbox = hitbox;
            }

            if (Interlocked.Increment(ref _bindCount) >= 2)
                _bound.TrySetResult();
        }

        internal Task WaitBoundAsync() => _bound.Task;

        internal Task WaitDoneAsync() => _done.Task;

        internal void NotifyDriverFinished(bool carrierDied)
        {
            RiderShouldSolo = carrierDied && !Rider.Creature.IsDead;
            _done.TrySetResult();
        }

        internal void SetRiderMounted(bool mounted)
        {
            var runtime = RiderHitbox?.SlimeTackleRuntime;
            if (runtime != null)
                runtime.SuppressHit = mounted;
        }
    }
}
