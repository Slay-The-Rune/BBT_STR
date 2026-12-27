using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 叠塔：中史莱姆（或两只小史莱姆里大的那只）当底座在地上走，上面摞 1～2 只小史莱姆。
/// 底座走到灵魂旁边，上面的接力起跳：A 驮着 B 跳，A 到顶点时 B 再从 A 头上蹬出去。小史莱姆的弧线从灵魂旁边过去，并且跳不高；
/// 最后落回塔顶，底座在地上跑过去接。中史莱姆底座同时按自己的招式隔一阵往天上吐一口。
/// </summary>
internal static partial class DanmakuSlimeTacklePattern
{
    private const float TowerJoinTimeoutSeconds = 0.45f;

    private const float TowerBindTimeoutSeconds = 0.6f;

    private const float TowerMountSlideSeconds = 0.34f;

    private const float TowerMountHopSeconds = 0.3f;

    private const float TowerWalkMinSeconds = 0.7f;

    private const float TowerWalkMaxSeconds = 1.1f;

    private const float TowerMediumWalkSpeed = 85f;

    private const float TowerSmallWalkSpeed = 115f;

    /// <summary>底座站在灵魂横向这么远的地方起跳。</summary>
    private const float TowerLaunchOffsetPx = 60f;

    private const float TowerRiderJumpSeconds = 0.66f;

    /// <summary>驮着别人跳的那只慢一点。</summary>
    private const float TowerCarrierJumpSeconds = 0.76f;

    /// <summary>上面那只在下面那只飞到这个进度时蹬出去（差不多是顶点）。</summary>
    private const float TowerRelayAtT = 0.5f;

    /// <summary>弧线顶点至少比两端里高的那端再高这么多。</summary>
    private const float TowerMinRisePx = 36f;

    private const float TowerInterceptSpeed = 330f;

    private const float TowerSeatFollowRate = 18f;

    private const float TowerCatchRestSeconds = 0.22f;

    private const float TowerBumpSeconds = 0.36f;

    private const float TowerBumpApexPx = 34f;

    private const float TowerBumpLaunchAtT = 0.45f;

    private const float TowerCycleMinSeconds = 1.7f;

    /// <summary>小史莱姆单跳时，弧线经过灵魂预判点，预判用的飞行时间取跳跃时长的一半。</summary>
    private const float SoloAimLead = 0.4f;

    /// <summary>小史莱姆跳跃的前推。比戳刺和中史莱姆单跳松得多，直线跑不会被拦截到身上。</summary>
    private const float SmallHopAimLead = 0.15f;

    /// <summary>小史莱姆前推距离上限，大约灵魂挪一步的距离。</summary>
    private const float SmallHopLeadCapPx = 32f;

    /// <summary>弧线故意从灵魂旁边过去，不穿身体中心。</summary>
    private const float SmallHopSideMissMinPx = 48f;

    private const float SmallHopSideMissMaxPx = 84f;

    /// <summary>弧线中点最多比起跳的身体中心再高这么多。叶小 / 枝小。</summary>
    private const float SmallLeafMaxRisePx = 72f;

    private const float SmallTwigMaxRisePx = 56f;

    private static readonly object TowerGate = new();

    private static TowerRendezvous? _openTower;

    /// <summary>中史莱姆从 17/18/19 招式进来：有小史莱姆冲撞就去当底座，<paramref name="spit"/> 拿到塔的时长去排吐弹。</summary>
    internal static async Task<bool> TryRunMediumInTowerAsync(MonsterModel medium, Func<float, Task> spit)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return false;

        var session = await JoinTowerAsync(medium);
        if (session == null || !session.Has(medium))
            return false;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var visuals = NCombatRoom.Instance?.GetCreatureNode(medium.Creature)?.Visuals;
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            session.Bind(medium, null, null);
            session.Finish(collapsed: true);
            await spit(DurationSeconds);
            return true;
        }

        var home = VisualsHome.Capture(visuals);
        try
        {
            AttachVisualsToArenaInterior(visuals, arena.Interior);
            session.Bind(medium, visuals, null);
            await Task.WhenAll(DirectTowerAsync(arena, field, bounds, session), spit(DurationSeconds));
        }
        finally
        {
            await home.RestoreAsync(visuals);
        }

        return true;
    }

    /// <summary>中史莱姆这回合不叠（枝中戳刺），让小史莱姆别等它。</summary>
    internal static void DeclineTower(MonsterModel medium)
    {
        lock (TowerGate)
        {
            var rendezvous = OpenRendezvousLocked();
            rendezvous.Declined.Add(medium);
            TryCloseLocked(rendezvous, force: false);
        }
    }

    private static async Task<TowerSession?> JoinTowerAsync(MonsterModel enemy)
    {
        TowerRendezvous rendezvous;
        lock (TowerGate)
        {
            rendezvous = OpenRendezvousLocked();
            if (!rendezvous.Joined.Contains(enemy))
                rendezvous.Joined.Add(enemy);
            TryCloseLocked(rendezvous, force: false);
        }

        while (!rendezvous.Closed && !enemy.Creature.IsDead)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            await DanmakuFrameWait.NextClampedDeltaAsync();
            if (ElapsedSeconds(rendezvous.CreatedMsec) < TowerJoinTimeoutSeconds)
                continue;

            lock (TowerGate)
                TryCloseLocked(rendezvous, force: true);
        }

        return rendezvous.Session;
    }

    private static TowerRendezvous OpenRendezvousLocked()
    {
        if (_openTower == null || _openTower.Closed || ElapsedSeconds(_openTower.CreatedMsec) > 2.5f)
            _openTower = new TowerRendezvous { CreatedMsec = DanmakuTimeStopController.WorldMsec };
        return _openTower;
    }

    private static void TryCloseLocked(TowerRendezvous rendezvous, bool force)
    {
        if (rendezvous.Closed)
            return;

        if (!force)
        {
            var anyone = rendezvous.Joined.Count > 0 ? rendezvous.Joined[0] : null;
            if (anyone == null)
                return;

            foreach (var expected in ExpectedTowerMembers(anyone))
            {
                if (!rendezvous.Joined.Contains(expected) && !rendezvous.Declined.Contains(expected))
                    return;
            }
        }

        rendezvous.Closed = true;
        rendezvous.Session = BuildSession(rendezvous.Joined);
        if (ReferenceEquals(_openTower, rendezvous))
            _openTower = null;
    }

    /// <summary>这回合会来集合的：要冲撞的小史莱姆 + 所有活着的中史莱姆（它们每回合不是吐弹就是戳刺，都会报到）。</summary>
    private static IEnumerable<MonsterModel> ExpectedTowerMembers(MonsterModel anyone)
    {
        var combatState = anyone.CombatState;
        if (combatState == null)
            yield break;

        foreach (var creature in combatState.Enemies)
        {
            if (!creature.IsAlive || creature.Monster is not { } monster)
                continue;

            if (IsMediumSlime(monster))
                yield return monster;
            else if (monster is LeafSlimeS or TwigSlimeS && monster.NextMove.Id == "TACKLE_MOVE")
                yield return monster;
        }
    }

    private static TowerSession? BuildSession(List<MonsterModel> joined)
    {
        MonsterModel? medium = null;
        var smalls = new List<MonsterModel>();
        foreach (var member in joined)
        {
            if (member.Creature.IsDead)
                continue;

            if (IsMediumSlime(member))
                medium ??= member;
            else
                smalls.Add(member);
        }

        smalls.Sort((a, b) => EstimateBulk(b).CompareTo(EstimateBulk(a)));
        if (smalls.Count == 0)
            return null;

        if (medium != null)
            return new TowerSession(medium, smalls.Take(2).ToList(), baseIsMedium: true);

        if (smalls.Count < 2)
            return null;

        return new TowerSession(smalls[0], smalls.Skip(1).Take(2).ToList(), baseIsMedium: false);
    }

    private static bool IsMediumSlime(MonsterModel monster) => monster is LeafSlimeM or TwigSlimeM;

    private static float EstimateBulk(MonsterModel monster)
    {
        var visuals = NCombatRoom.Instance?.GetCreatureNode(monster.Creature)?.Visuals;
        if (DanmakuSlimeTackleBullet.TryGetBodyFieldRect(visuals, out var rect))
            return rect.Size.X * rect.Size.Y + monster.Creature.MaxHp * 0.01f;

        return monster.Creature.MaxHp;
    }

    /// <summary>底座那只的任务跑这里：上塔、走位、接力起跳、接住，直到时间到或塔塌。</summary>
    private static async Task DirectTowerAsync(DanmakuArena arena, DanmakuBulletField field, Rect2 bounds, TowerSession session)
    {
        try
        {
            await WaitUntilAsync(() => session.AllBound, TowerBindTimeoutSeconds);
            var baseV = session.BaseVisuals;
            if (baseV == null || !GodotObject.IsInstanceValid(baseV) || !IsTowerAlive(field, session))
                return;

            DrawRidersOnTop(session);
            await MountTowerAsync(arena, field, bounds, session, baseV);
            session.StartMsec = DanmakuTimeStopController.WorldMsec;

            while (IsTowerAlive(field, session)
                   && ElapsedSeconds(session.StartMsec) + TowerCycleMinSeconds <= DurationSeconds)
            {
                await TowerWalkAsync(arena, field, bounds, session, baseV);
                if (!IsTowerAlive(field, session))
                    break;

                if (session.LivingSeatedRiders().Count == 0)
                {
                    if (!session.BaseIsMedium)
                        break;
                    continue;
                }

                if (ElapsedSeconds(session.StartMsec) + TowerCarrierJumpSeconds + 0.4f > DurationSeconds)
                    break;

                await RelayLaunchAsync(arena, field, bounds, session, baseV);
            }

            if (IsTowerAlive(field, session) && !session.BaseIsMedium && session.LivingRiders().Count == 0)
            {
                await RunSoloHopLoopAsync(arena, field, bounds, baseV, session.Base, ResolveHop(session.Base), session.StartMsec);
                return;
            }

            while (IsTowerAlive(field, session) && ElapsedSeconds(session.StartMsec) < DurationSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                FollowSeats(session, dt);
            }
        }
        finally
        {
            session.Finish(collapsed: session.Base.Creature.IsDead);
        }
    }

    /// <summary>上面的成员（小史莱姆）的任务：等塔散，塔塌了就落地自己跳完剩下的时间。</summary>
    private static async Task RideTowerAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals? visuals,
        MonsterModel enemy,
        TowerSession session)
    {
        await session.WaitDoneAsync();
        if (!session.Collapsed || !IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
            return;

        await DropFeetToFloorAsync(visuals, bounds);
        var start = session.StartMsec != 0 ? session.StartMsec : DanmakuTimeStopController.WorldMsec;
        await RunSoloHopLoopAsync(arena, field, bounds, visuals, enemy, ResolveHop(enemy), start);
    }

    private static async Task MountTowerAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        TowerSession session,
        NCreatureVisuals baseV)
    {
        var soul = SoulNow(arena, session.Base) ?? bounds.GetCenter();
        var startX = DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(baseV, out var feet) ? feet.X : bounds.End.X;
        var side = startX >= soul.X ? 1f : -1f;
        var baseX = ClampFloorX(bounds, baseV, soul.X + side * (TowerLaunchOffsetPx + 40f));
        var floorY = ResolveFloorY(bounds);

        var slides = new List<Task>();
        if (TryGetLocalPositionForLocalPoint(baseV, Vector2.Zero, new Vector2(baseX, floorY), out var baseLocal))
            slides.Add(SlideVisualsToLocalAsync(baseV, baseLocal, TowerMountSlideSeconds));
        FaceToward(baseV, soul.X - baseX);

        var riders = session.LivingRiders();
        for (var i = 0; i < riders.Count; i++)
        {
            var v = riders[i].Visuals!;
            var x = ClampFloorX(bounds, v, baseX + side * (34f + i * 30f));
            if (TryGetLocalPositionForLocalPoint(v, Vector2.Zero, new Vector2(x, floorY), out var local))
                slides.Add(SlideVisualsToLocalAsync(v, local, TowerMountSlideSeconds));
            FaceToward(v, baseX - x);
        }

        await Task.WhenAll(slides);

        foreach (var rider in riders)
        {
            if (!IsTowerAlive(field, session))
                return;
            if (rider.Enemy.Creature.IsDead || rider.Visuals == null || !GodotObject.IsInstanceValid(rider.Visuals))
                continue;

            await HopOntoSeatAsync(field, session, rider);
        }
    }

    private static async Task HopOntoSeatAsync(DanmakuBulletField field, TowerSession session, TowerMember rider)
    {
        var v = rider.Visuals!;
        if (!DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(v, out var startCenter)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(v, out var startFeet))
            return;

        var centerLocal = DanmakuSlimeTackleBullet.GetBodyCenterLocal(v);
        var centerFromFeet = startCenter - startFeet;
        rider.Airborne = true;
        var elapsed = 0f;
        while (elapsed < TowerMountHopSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsTowerAlive(field, session) || rider.Enemy.Creature.IsDead || !GodotObject.IsInstanceValid(v))
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            if (!TryGetSeatFeet(session, rider, out var seat))
                break;

            var landCenter = seat + centerFromFeet;
            var apexY = Mathf.Min(startCenter.Y, landCenter.Y) - 70f;
            var control = new Vector2((startCenter.X + landCenter.X) * 0.5f, apexY);
            var t = Mathf.Clamp(elapsed / TowerMountHopSeconds, 0f, 1f);
            MoveVisualsSoLocalPointAt(v, centerLocal, SampleQuadratic(startCenter, control, landCenter, t));
        }

        rider.Airborne = false;
        rider.Seated = true;
        FollowSeats(session, 1f);
        DanmakuCombatSounds.PlayPhrogLandImpact();
    }

    /// <summary>底座在地上挪到灵魂旁边（保持在灵魂同一侧，贴墙了就换边），顺便颠两下。</summary>
    private static async Task TowerWalkAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        TowerSession session,
        NCreatureVisuals baseV)
    {
        var rng = session.Base.Rng;
        var seconds = Mathf.Lerp(TowerWalkMinSeconds, TowerWalkMaxSeconds, rng.NextFloat());
        var speed = session.BaseIsMedium ? TowerMediumWalkSpeed : TowerSmallWalkSpeed;
        var wander = (rng.NextFloat() * 2f - 1f) * 22f;
        var elapsed = 0f;
        var phase = 0f;
        while (elapsed < seconds && ElapsedSeconds(session.StartMsec) < DurationSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsTowerAlive(field, session) || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(baseV, out var feet))
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            var soul = SoulNow(arena, session.Base) ?? bounds.GetCenter();
            var targetX = PickLaunchX(bounds, baseV, feet.X, soul.X) + wander;
            var nx = MoveToward(feet.X, targetX, speed * dt);
            var moving = Mathf.Abs(nx - feet.X) > 0.05f;
            phase = moving ? phase + dt * 9f : 0f;
            var bob = moving ? -Mathf.Abs(Mathf.Sin(phase)) * 3f : 0f;
            FaceToward(baseV, soul.X - nx);
            MoveVisualsSoLocalPointAt(baseV, Vector2.Zero, new Vector2(ClampFloorX(bounds, baseV, nx), ResolveFloorY(bounds) + bob));
            FollowSeats(session, dt);
        }

        SetFeetOnFloor(baseV, bounds, DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(baseV, out var end) ? end.X : bounds.GetCenter().X);
    }

    private static float PickLaunchX(Rect2 bounds, NCreatureVisuals baseV, float baseX, float soulX)
    {
        var side = baseX >= soulX ? 1f : -1f;
        var x = soulX + side * TowerLaunchOffsetPx;
        var clamped = ClampFloorX(bounds, baseV, x);
        if (Mathf.Abs(clamped - x) > 20f)
            clamped = ClampFloorX(bounds, baseV, soulX - side * TowerLaunchOffsetPx);
        return clamped;
    }

    /// <summary>
    /// 接力：最底下那只骑手（A）驮着上面的（B）起跳，A 飞到顶点时 B 蹬出去；两只的弧线都穿过起跳那一刻的灵魂预判点，
    /// 落点在灵魂另一侧的塔顶，底座跑过去接。小史莱姆底座先颠一下把 A 弹出去。
    /// </summary>
    private static async Task RelayLaunchAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        TowerSession session,
        NCreatureVisuals baseV)
    {
        var chain = session.LivingSeatedRiders();
        if (chain.Count == 0 || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(baseV, out var baseFeet)
            || !DanmakuSlimeTackleBullet.TryGetSitFieldPoint(baseV, out var baseSit))
            return;

        var a = chain[0];
        var b = chain.Count > 1 ? chain[1] : null;
        var baseSitHeight = baseFeet.Y - baseSit.Y;
        var floorY = ResolveFloorY(bounds);
        var soulAtStart = SoulNow(arena, session.Base) ?? bounds.GetCenter();
        float across = Mathf.Sign(soulAtStart.X - baseFeet.X);
        if (across == 0f)
            across = 1f;
        var catchX = ClampFloorX(bounds, baseV, soulAtStart.X + across * (44f + session.Base.Rng.NextFloat() * 26f));
        var catchSit = new Vector2(catchX, floorY - baseSitHeight);

        TowerFlight? flightA = null;
        TowerFlight? flightB = null;
        var bump = !session.BaseIsMedium;
        var bumpStartFeet = baseFeet;
        var elapsed = 0f;
        var safety = TowerBumpSeconds + TowerCarrierJumpSeconds + TowerRiderJumpSeconds + 0.6f;

        if (bump)
            TriggerAttack(session.Base);
        else
            flightA = LaunchRider(arena, bounds, session, a, catchSit, b != null ? TowerCarrierJumpSeconds : TowerRiderJumpSeconds);

        while (elapsed < safety)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsTowerAlive(field, session) || ElapsedSeconds(session.StartMsec) >= DurationSeconds)
                break;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;

            if (bump && elapsed <= TowerBumpSeconds)
            {
                var bt = elapsed / TowerBumpSeconds;
                var lift = 4f * bt * (1f - bt) * TowerBumpApexPx;
                MoveVisualsSoLocalPointAt(baseV, Vector2.Zero, new Vector2(bumpStartFeet.X, floorY - lift));
                if (flightA == null && bt >= TowerBumpLaunchAtT && a.Alive)
                    flightA = LaunchRider(arena, bounds, session, a, catchSit, b != null ? TowerCarrierJumpSeconds : TowerRiderJumpSeconds);
            }
            else if (DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(baseV, out var feet))
            {
                if (flightA == null && a.Alive)
                    flightA = LaunchRider(arena, bounds, session, a, catchSit, b != null ? TowerCarrierJumpSeconds : TowerRiderJumpSeconds);
                var nx = MoveToward(feet.X, catchX, TowerInterceptSpeed * dt);
                FaceToward(baseV, soulAtStart.X - nx);
                SetFeetOnFloor(baseV, bounds, nx);
            }

            var aLanded = StepFlight(a, flightA, dt, out var aT);
            if (b != null && flightB == null && b.Alive && flightA != null && (aT >= TowerRelayAtT || aLanded))
            {
                var aSitOffset = flightA.Value.SitFromFeet;
                var aLandSit = catchSit + aSitOffset;
                flightB = LaunchRider(arena, bounds, session, b, aLandSit, TowerRiderJumpSeconds);
            }

            var bLanded = b == null || !b.Alive || StepFlight(b, flightB, dt, out _);
            FollowSeats(session, dt);

            var baseSettled = (!bump || elapsed > TowerBumpSeconds)
                && DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(baseV, out var settled)
                && Mathf.Abs(settled.X - catchX) <= 3f;
            var aDone = !a.Alive || (flightA != null && aLanded);
            if (aDone && bLanded && (baseSettled || elapsed >= safety - 0.2f))
                break;
        }

        foreach (var rider in chain)
        {
            rider.Airborne = false;
            if (rider.Alive)
                rider.Seated = true;
        }

        SetFeetOnFloor(baseV, bounds, catchX);
        FollowSeats(session, 1f);
        await WaitSecondsBounded(TowerCatchRestSeconds, field, session.Base, session.StartMsec, DurationSeconds);
    }

    private static TowerFlight? LaunchRider(
        DanmakuArena arena,
        Rect2 bounds,
        TowerSession session,
        TowerMember rider,
        Vector2 landSit,
        float seconds)
    {
        var v = rider.Visuals;
        if (v == null || !GodotObject.IsInstanceValid(v)
            || !DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(v, out var startCenter)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(v, out var startFeet)
            || !DanmakuSlimeTackleBullet.TryGetSitFieldPoint(v, out var startSit))
            return null;

        var centerFromFeet = startCenter - startFeet;
        var landCenter = landSit + centerFromFeet;
        var through = SoulThrough(arena, rider.Enemy, startCenter, seconds) ?? (startCenter + landCenter) * 0.5f;
        if (rider.Enemy is LeafSlimeS or TwigSlimeS)
            through = SoftenSmallHop(rider.Enemy, through, startCenter, bounds);
        var control = ArcControlThrough(startCenter, landCenter, through, bounds, TowerMinRisePx);
        FaceToward(v, landCenter.X - startCenter.X);
        TriggerAttack(rider.Enemy);
        rider.Seated = false;
        rider.Airborne = true;
        rider.FlightElapsed = 0f;
        return new TowerFlight(startCenter, control, landCenter, seconds, startSit - startFeet, DanmakuSlimeTackleBullet.GetBodyCenterLocal(v));
    }

    /// <summary>按匀速 t 走二次贝塞尔：匀速参数下贝塞尔就是恒定重力的抛物线。返回是否已落地。</summary>
    private static bool StepFlight(TowerMember rider, TowerFlight? flight, float dt, out float t)
    {
        t = 0f;
        if (flight is not { } f || rider.Visuals is not { } v || !GodotObject.IsInstanceValid(v) || !rider.Alive)
            return false;

        rider.FlightElapsed = rider.Airborne ? rider.FlightElapsed + dt : f.Seconds;
        t = Mathf.Clamp(rider.FlightElapsed / f.Seconds, 0f, 1f);
        if (!rider.Airborne)
            return true;

        MoveVisualsSoLocalPointAt(v, f.CenterLocal, SampleQuadratic(f.StartCenter, f.Control, f.LandCenter, t));
        if (t < 1f)
            return false;

        rider.Airborne = false;
        rider.Seated = true;
        rider.FlightElapsed = 0f;
        DanmakuCombatSounds.PlayPhrogLandImpact();
        return true;
    }

    /// <summary>
    /// 二次贝塞尔的控制点：让 t=0.5 时正好经过 <paramref name="through"/>（C = 2S − ½(P0+P2)）。
    /// 但弧线顶点至少比高的那端再高 <paramref name="minRise"/>（不能往下凹），也不能飞出框顶。
    /// </summary>
    private static Vector2 ArcControlThrough(Vector2 p0, Vector2 p2, Vector2 through, Rect2 bounds, float minRise)
    {
        var c = 2f * through - 0.5f * (p0 + p2);
        var ends = 0.5f * (p0.Y + p2.Y);
        var lowestAllowed = 2f * (Mathf.Min(p0.Y, p2.Y) - minRise) - ends;
        var highestAllowed = 2f * (bounds.Position.Y + 14f) - ends;
        c.Y = Mathf.Max(Mathf.Min(c.Y, lowestAllowed), highestAllowed);
        c.X = Mathf.Clamp(c.X, bounds.Position.X - bounds.Size.X * 0.2f, bounds.End.X + bounds.Size.X * 0.2f);
        return c;
    }

    /// <summary>坐着的骑手跟着身下那只的头顶：身下那只在飞就贴死，否则带一点弹性追过去，死掉一只上面的会顺滑地落一层。</summary>
    private static void FollowSeats(TowerSession session, float dt)
    {
        var below = session.BaseVisuals;
        var belowAirborne = false;
        foreach (var rider in session.Riders)
        {
            if (!rider.Alive || rider.Visuals is not { } v || !GodotObject.IsInstanceValid(v))
                continue;

            if (rider.Seated && !rider.Airborne && below != null && GodotObject.IsInstanceValid(below)
                && DanmakuSlimeTackleBullet.TryGetSitFieldPoint(below, out var seat)
                && DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(v, out var feet))
            {
                var k = belowAirborne ? 1f : 1f - Mathf.Exp(-TowerSeatFollowRate * dt);
                MoveVisualsSoLocalPointAt(v, Vector2.Zero, feet.Lerp(seat, k));
                MatchFacing(below, v);
            }

            below = v;
            belowAirborne = rider.Airborne;
        }
    }

    private static bool TryGetSeatFeet(TowerSession session, TowerMember rider, out Vector2 seat)
    {
        seat = default;
        var below = session.BaseVisuals;
        foreach (var r in session.Riders)
        {
            if (ReferenceEquals(r, rider))
                break;
            if (r.Alive && r.Seated && r.Visuals != null && GodotObject.IsInstanceValid(r.Visuals))
                below = r.Visuals;
        }

        return DanmakuSlimeTackleBullet.TryGetSitFieldPoint(below, out seat);
    }

    private static void DrawRidersOnTop(TowerSession session)
    {
        foreach (var rider in session.Riders)
        {
            var v = rider.Visuals;
            if (v?.GetParent() is not { } parent)
                continue;

            v.ZIndex = 1;
            parent.MoveChild(v, parent.GetChildCount() - 1);
        }
    }

    private static Vector2? SoulNow(DanmakuArena arena, MonsterModel enemy) =>
        DanmakuSlimeAim.PickSoul(arena, enemy)?.GetTrailSampleCenter();

    /// <summary>弧线要经过的点：灵魂现在的位置往它跑的方向推一点（飞到弧线中点的那段时间 × 预判系数）。</summary>
    private static Vector2? SoulThrough(DanmakuArena arena, MonsterModel enemy, Vector2 from, float flightSeconds)
    {
        var soul = DanmakuSlimeAim.PickSoul(arena, enemy);
        if (soul == null)
            return null;

        var small = enemy is LeafSlimeS or TwigSlimeS;
        return DanmakuSlimeAim.Intercept(
            from,
            soul,
            _ => flightSeconds * 0.5f,
            small ? SmallHopAimLead : SoloAimLead,
            arena.BulletCoordinateBounds,
            12f,
            small ? SmallHopLeadCapPx : 96f);
    }

    /// <summary>
    /// 小史莱姆不追到灵魂身上：横向偏开一截，高度最多只比起跳点再高一截。
    /// 画面 Y 朝下，所以更高的点 Y 更小。
    /// </summary>
    private static Vector2 SoftenSmallHop(MonsterModel enemy, Vector2 through, Vector2 startCenter, Rect2 bounds)
    {
        var span = SmallHopSideMissMaxPx - SmallHopSideMissMinPx;
        var sign = enemy.Rng.NextFloat() < 0.5f ? -1f : 1f;
        var miss = sign * (SmallHopSideMissMinPx + enemy.Rng.NextFloat() * span);
        var maxRise = enemy is TwigSlimeS ? SmallTwigMaxRisePx : SmallLeafMaxRisePx;
        var y = Mathf.Max(through.Y, startCenter.Y - maxRise);
        var x = Mathf.Clamp(through.X + miss, bounds.Position.X + 12f, bounds.End.X - 12f);
        return new Vector2(x, y);
    }

    private static void TriggerAttack(MonsterModel enemy)
    {
        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
        _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0f);
    }

    private static void MatchFacing(NCreatureVisuals reference, NCreatureVisuals visuals)
    {
        var mag = Mathf.Abs(visuals.Scale.X) < 0.01f ? 1f : Mathf.Abs(visuals.Scale.X);
        visuals.Scale = new Vector2(reference.Scale.X < 0f ? -mag : mag, visuals.Scale.Y);
    }

    private static void SetFeetOnFloor(NCreatureVisuals visuals, Rect2 bounds, float x)
    {
        if (!GodotObject.IsInstanceValid(visuals))
            return;

        MoveVisualsSoLocalPointAt(visuals, Vector2.Zero, new Vector2(ClampFloorX(bounds, visuals, x), ResolveFloorY(bounds)));
    }

    private static async Task DropFeetToFloorAsync(NCreatureVisuals visuals, Rect2 bounds)
    {
        if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(visuals, out var feet))
            return;

        var target = new Vector2(ClampFloorX(bounds, visuals, feet.X), ResolveFloorY(bounds));
        if (TryGetLocalPositionForLocalPoint(visuals, Vector2.Zero, target, out var local))
            await SlideVisualsToLocalAsync(visuals, local, 0.22f);
    }

    private static bool IsTowerAlive(DanmakuBulletField field, TowerSession session) =>
        IsFieldActive(field)
        && !session.Base.Creature.IsDead
        && session.BaseVisuals is { } v
        && GodotObject.IsInstanceValid(v);

    private static float MoveToward(float current, float target, float maxDelta)
    {
        var delta = target - current;
        return Mathf.Abs(delta) <= maxDelta ? target : current + Mathf.Sign(delta) * maxDelta;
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

    private readonly record struct TowerFlight(
        Vector2 StartCenter,
        Vector2 Control,
        Vector2 LandCenter,
        float Seconds,
        Vector2 SitFromFeet,
        Vector2 CenterLocal);

    private sealed class TowerRendezvous
    {
        internal ulong CreatedMsec { get; init; }

        internal List<MonsterModel> Joined { get; } = [];

        internal HashSet<MonsterModel> Declined { get; } = new(ReferenceEqualityComparer.Instance);

        internal bool Closed { get; set; }

        internal TowerSession? Session { get; set; }
    }

    private sealed class TowerMember(MonsterModel enemy)
    {
        internal MonsterModel Enemy { get; } = enemy;

        internal NCreatureVisuals? Visuals { get; set; }

        internal DanmakuBullet? Hitbox { get; set; }

        internal bool Bound { get; set; }

        internal bool Seated { get; set; }

        internal bool Airborne { get; set; }

        internal float FlightElapsed { get; set; }

        internal bool Alive =>
            !Enemy.Creature.IsDead && Visuals != null && GodotObject.IsInstanceValid(Visuals);
    }

    private sealed class TowerSession
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TowerMember _base;

        internal TowerSession(MonsterModel baseMonster, List<MonsterModel> riders, bool baseIsMedium)
        {
            _base = new TowerMember(baseMonster);
            Riders = riders.Select(r => new TowerMember(r)).ToList();
            BaseIsMedium = baseIsMedium;
        }

        internal MonsterModel Base => _base.Enemy;

        internal NCreatureVisuals? BaseVisuals => _base.Visuals;

        /// <summary>从下往上。</summary>
        internal List<TowerMember> Riders { get; }

        internal bool BaseIsMedium { get; }

        internal ulong StartMsec { get; set; }

        internal bool Collapsed { get; private set; }

        internal bool AllBound => _base.Bound && Riders.All(r => r.Bound || r.Enemy.Creature.IsDead);

        internal bool Has(MonsterModel enemy) => Find(enemy) != null;

        internal bool IsBase(MonsterModel enemy) => ReferenceEquals(enemy, Base);

        internal void Bind(MonsterModel enemy, NCreatureVisuals? visuals, DanmakuBullet? hitbox)
        {
            if (Find(enemy) is not { } member)
                return;

            member.Visuals = visuals;
            member.Hitbox = hitbox;
            member.Bound = true;
        }

        internal List<TowerMember> LivingRiders() => Riders.Where(r => r.Alive && r.Bound).ToList();

        internal List<TowerMember> LivingSeatedRiders() => Riders.Where(r => r.Alive && r.Bound && r.Seated).ToList();

        internal Task WaitDoneAsync() => _done.Task;

        internal void Finish(bool collapsed)
        {
            Collapsed = collapsed;
            _done.TrySetResult();
        }

        private TowerMember? Find(MonsterModel enemy)
        {
            if (ReferenceEquals(enemy, _base.Enemy))
                return _base;

            return Riders.FirstOrDefault(r => ReferenceEquals(r.Enemy, enemy));
        }
    }

    /// <summary>上场前 Visuals 的父节点、层级、位置，散场时还回去。</summary>
    private sealed class VisualsHome
    {
        private Node? _parent;
        private int _index;
        private int _z;
        private bool _zRelative;
        private Vector2 _position;
        private Vector2 _scale;

        internal static VisualsHome Capture(NCreatureVisuals visuals)
        {
            DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.Remember(visuals);
            if (DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.TryGet(visuals, out var rest)
                && rest.Parent != null)
            {
                return new VisualsHome
                {
                    _parent = rest.Parent,
                    _index = rest.Index,
                    _z = rest.Z,
                    _zRelative = rest.ZRelative,
                    _position = rest.Position,
                    _scale = rest.Scale,
                };
            }

            return new VisualsHome
            {
                _parent = visuals.GetParent(),
                _index = visuals.GetIndex(),
                _z = visuals.ZIndex,
                _zRelative = visuals.ZAsRelative,
                _position = visuals.Position,
                _scale = visuals.Scale,
            };
        }

        internal async Task RestoreAsync(NCreatureVisuals visuals)
        {
            if (!GodotObject.IsInstanceValid(visuals)
                || DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.IsRidden(visuals))
                return;

            RestoreVisualsParent(visuals, _parent, _index, _z, _zRelative);
            visuals.Scale = _scale;
            await SlideVisualsToLocalAsync(visuals, _position, SlideSeconds);
            DanmakuSlitheringStranglerLashPattern.DanmakuPartnerVisuals.Forget(visuals);
        }
    }
}
