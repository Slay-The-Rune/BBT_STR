using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=74</c> 刺击与 <c>id=75</c> 旋风共用这一场。
/// 按存活墨宝数分支：三只合成后打饮水机雨 special 1，两只打台球，一只俯冲并留滑溜轨迹。
/// 同一敌人回合里多只一起进攻时只跑一场。
/// </summary>
internal static class DanmakuInkletPattern
{
    internal const int JabPatternId = 74;

    internal const int WhirlwindPatternId = 75;

    private const float DiveAngleRadians = 32f * Mathf.Pi / 180f;

    private const int DiveBounces = 10;

    private const float DiveSpeedPxPerSec = 400f;

    private static readonly object Gate = new();

    private static SharedRun? _open;

    internal static Task RunAsync(MonsterModel enemy, int damagePerBullet) =>
        JoinAsync(enemy, damagePerBullet);

    private static Task JoinAsync(MonsterModel enemy, int damagePerBullet)
    {
        SharedRun run;
        var leader = false;
        lock (Gate)
        {
            if (_open == null || _open.Done.Task.IsCompleted)
            {
                _open = new SharedRun();
                leader = true;
            }

            run = _open;
        }

        lock (run.Gate)
        {
            for (var i = run.Participants.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(run.Participants[i].Monster, enemy))
                    run.Participants.RemoveAt(i);
            }

            run.Participants.Add(new Fighter(enemy, damagePerBullet, DanmakuBulletNetworkState.PatternEmission));
        }

        return leader ? LeadAsync(run) : run.Done.Task;
    }

    private static async Task LeadAsync(SharedRun run)
    {
        try
        {
            await GatherAsync(run);
            List<Fighter> snapshot;
            lock (run.Gate)
                snapshot = [.. run.Participants];

            await RunCoreAsync(snapshot);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"Inklet pattern failed: {ex}");
        }
        finally
        {
            lock (Gate)
            {
                if (ReferenceEquals(_open, run))
                    _open = null;
            }

            run.Done.TrySetResult();
        }
    }

    private static async Task GatherAsync(SharedRun run)
    {
        var stable = 0;
        var last = -1;
        var elapsed = 0f;
        while (elapsed < 0.22f)
        {
            int count;
            lock (run.Gate)
                count = run.Participants.Count;

            if (count == last)
                stable++;
            else
            {
                last = count;
                stable = 0;
            }

            if (stable >= 2 && elapsed >= 0.05f)
                break;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private static async Task RunCoreAsync(IReadOnlyList<Fighter> fighters)
    {
        if (fighters.Count == 0)
            return;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var actors = DanmakuInkletActor.CaptureAlive();
        var alive = CountAlive();
        var striker = PickStriker(fighters, actors);
        await DanmakuBulletNetworkState.RunWithEmissionAsync(striker.Emission,
            () => RunAttackAsync(arena, actors, fighters, striker, alive));
    }

    private static async Task RunAttackAsync(
        DanmakuArena arena, List<DanmakuInkletActor> actors, IReadOnlyList<Fighter> fighters, Fighter striker, int alive)
    {
        var field = arena.BulletField;
        var simulating = false;
        try
        {
            var bounds = arena.BulletCoordinateBounds;
            field.ConfigureBounds(bounds);
            DanmakuInkletBallBullet.WorldBounds = bounds;
            field.BeginSimulation(striker.Monster, arena.LocalSoul);
            simulating = true;

            if (alive != 2)
                DanmakuInkletBilliardMemory.Clear();

            if (alive >= 3)
                await RunMergeAsync(arena, field, actors, striker);
            else if (alive == 2)
                await RunBilliardsAsync(arena, field, actors, fighters, striker);
            else
                await RunDiveAsync(arena, field, actors, striker);
        }
        finally
        {
            DanmakuInkletSlip.Clear();
            DanmakuInkletBallBullet.ClearWorld();
            if (simulating && IsFieldActive(field))
                field.EndSimulation();

            foreach (var actor in actors)
                actor.RestoreImmediate();
        }
    }

    private static async Task RunMergeAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        List<DanmakuInkletActor> actors,
        Fighter striker)
    {
        var bounds = arena.BulletCoordinateBounds;
        DanmakuInkletBallBullet.WorldBounds = bounds;
        var center = bounds.GetCenter();
        if (!await FlyIntoDiamondAsync(field, actors, center))
            return;

        if (!await FlashWhiteAsync(field, bounds, actors))
            return;

        if (!DanmakuInkletRain.Begin(field, center, striker.Damage, striker.Monster))
            return;

        if (!await RunRainAsync(field))
            return;

        await ReturnHomeAsync(actors, center);
    }

    /// <summary>等雨生成结束、雨滴全部入球、墨球炸开。模拟停掉时最多再等 24 秒，避免软锁。</summary>
    private static async Task<bool> RunRainAsync(DanmakuBulletField field)
    {
        var guard = 0f;
        while (!DanmakuInkletRain.IsFinished && guard < 24f)
        {
            var (ok, delta) = await StepAsync(field, slip: false);
            if (!ok)
                return false;

            guard += delta;
        }

        return IsFieldActive(field);
    }

    private static async Task<bool> FlyIntoDiamondAsync(
        DanmakuBulletField field,
        List<DanmakuInkletActor> actors,
        Vector2 center)
    {
        if (actors.Count == 0)
            return await WaitAsync(field, 0.05f, slip: false);

        var flights = new List<Task>();
        for (var i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            actor.Lift();
            var angle = actors.Count == 3
                ? DiamondAngle(i)
                : -Mathf.Pi * 0.5f + i * Mathf.Tau / actors.Count;
            var offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 64f;
            var head = (-offset).Normalized();
            var rotation = head.Angle() + Mathf.Pi * 0.5f;
            var global = DanmakuCoordBridge.TryBulletFieldToGlobal(center + offset);
            if (global is not { } destination)
                continue;

            flights.Add(actor.TweenTo(
                destination,
                actor.ScaleFor(108f),
                rotation,
                0.48f,
                Tween.EaseType.Out,
                Tween.TransitionType.Back));
        }

        if (flights.Count > 0)
            await Task.WhenAll(flights);

        return IsFieldActive(field);
    }

    private static float DiamondAngle(int index) => index switch
    {
        0 => -Mathf.Pi * 0.5f,
        1 => Mathf.Pi / 6f,
        _ => 5f * Mathf.Pi / 6f,
    };

    private static async Task<bool> FlashWhiteAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        List<DanmakuInkletActor> actors)
    {
        var center = bounds.GetCenter();
        var centerGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(center);
        var flash = new ColorRect
        {
            Name = "InkletFlash",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.White,
            Size = bounds.Size,
            Modulate = new Color(1f, 1f, 1f, 0f),
            ZAsRelative = false,
            ZIndex = 50,
        };
        field.Node.AddChildSafely(flash);

        var bloom = new TextureRect
        {
            Name = "InkletBloom",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = DanmakuInkletBallBullet.GlowTexture(),
            Material = DanmakuInkletBallBullet.AdditiveMaterial(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = new Vector2(220f, 220f),
            PivotOffset = new Vector2(110f, 110f),
            Position = center - new Vector2(110f, 110f),
            Scale = new Vector2(0.2f, 0.2f),
            Modulate = new Color(0.35f, 1f, 0.48f, 0f),
            ZAsRelative = false,
            ZIndex = 62,
        };
        field.Node.AddChildSafely(bloom);

        var orb = DanmakuInkletRain.CreateBirthOrb(center);
        field.Node.AddChildSafely(orb);

        var posed = new List<(DanmakuInkletActor Actor, Vector2 Start, Vector2 Scale, float Rotation, float Spin)>();
        for (var i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (!GodotObject.IsInstanceValid(actor.Body))
                continue;

            posed.Add((
                actor,
                actor.Body.GlobalPosition,
                actor.Body.Scale,
                actor.Body.Rotation,
                i % 2 == 0 ? 1.15f : -1.15f));
        }

        const float duration = 0.58f;
        var elapsed = 0f;
        while (elapsed < duration)
        {
            var (ok, delta) = await StepAsync(field, slip: false);
            if (!ok)
            {
                FreeIfLive(flash);
                FreeIfLive(bloom);
                FreeIfLive(orb);
                return false;
            }

            elapsed += delta;
            var u = Mathf.Clamp(elapsed / duration, 0f, 1f);
            float alpha;
            if (u < 0.16f)
                alpha = EaseOutCubic(u / 0.16f) * 0.1f;
            else if (u < 0.28f)
                alpha = Mathf.Lerp(0.1f, 0.5f, EaseOutCubic((u - 0.16f) / 0.12f));
            else
                alpha = Mathf.Lerp(0.5f, 0.16f, EaseInOutCubic((u - 0.28f) / 0.72f));
            flash.Modulate = new Color(1f, 1f, 1f, alpha);

            var bloomU = Mathf.Clamp(elapsed / duration, 0f, 1f);
            bloom.Scale = Vector2.One * Mathf.Lerp(0.22f, 1.55f, EaseOutCubic(bloomU));
            bloom.Modulate = new Color(0.35f, 1f, 0.48f, Mathf.Sin(bloomU * Mathf.Pi) * 0.8f);

            var orbEase = EaseOutBack(Mathf.Clamp(elapsed / 0.5f, 0f, 1f));
            var orbScale = 0.5f * Mathf.Lerp(0.08f, 1f, orbEase);
            orb.Scale = new Vector2(orbScale, orbScale);

            var gather = EaseInCubic(Mathf.Clamp((elapsed - 0.06f) / 0.38f, 0f, 1f));
            var squash = 1f + 0.22f * Mathf.Sin(gather * Mathf.Pi);
            foreach (var pose in posed)
            {
                if (!GodotObject.IsInstanceValid(pose.Actor.Body))
                    continue;

                var body = pose.Actor.Body;
                var target = centerGlobal ?? pose.Start;
                body.GlobalPosition = pose.Start.Lerp(target, gather);
                body.Rotation = pose.Rotation + gather * pose.Spin;
                var shrink = Mathf.Lerp(1f, 0.05f, gather);
                body.Scale = new Vector2(
                    pose.Scale.X * shrink * squash,
                    pose.Scale.Y * shrink * (2f - squash));
                body.Modulate = new Color(1.7f, 1.7f, 1.7f).Lerp(new Color(0.35f, 1.35f, 0.48f), gather);
            }
        }

        foreach (var pose in posed)
        {
            if (!GodotObject.IsInstanceValid(pose.Actor.Body))
                continue;

            pose.Actor.Body.Visible = false;
            pose.Actor.Body.Modulate = pose.Actor.HomeModulate;
        }

        orb.Visible = false;
        bloom.Visible = false;
        FreeIfLive(orb);
        FreeIfLive(bloom);
        DanmakuInkletRain.KeepAfterglow(flash);
        return true;
    }

    private static void FreeIfLive(Node node)
    {
        if (GodotObject.IsInstanceValid(node))
            node.QueueFree();
    }

    private static float EaseInCubic(float t) => t * t * t;

    private static float EaseOutCubic(float t)
    {
        var u = 1f - Mathf.Clamp(t, 0f, 1f);
        return 1f - u * u * u;
    }

    private static float EaseInOutCubic(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
    }

    private static float EaseOutBack(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        var u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static async Task ReturnHomeAsync(List<DanmakuInkletActor> actors, Vector2 center)
    {
        var flights = new List<Task>();
        foreach (var actor in actors)
        {
            if (!GodotObject.IsInstanceValid(actor.Body))
                continue;

            actor.Body.Visible = true;
            actor.Body.Modulate = actor.HomeModulate;
            actor.Place(center, actor.HomeRotation, actor.ScaleFor(72f));
            flights.Add(actor.TweenTo(
                actor.HomeGlobal,
                actor.HomeScale,
                actor.HomeRotation,
                0.36f,
                Tween.EaseType.InOut,
                Tween.TransitionType.Cubic));
        }

        if (flights.Count > 0)
            await Task.WhenAll(flights);
    }

    private static async Task RunBilliardsAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        List<DanmakuInkletActor> actors,
        IReadOnlyList<Fighter> fighters,
        Fighter striker)
    {
        DanmakuInkletTable? table = null;
        List<DanmakuBullet>? balls = null;
        var outer = Vector2.Zero;
        var freshBreak = true;
        try
        {
            var resume = DanmakuInkletBilliardMemory.TryGet(out var savedOuter, out var snaps);
            outer = resume ? savedOuter : ComputeBilliardOuter(arena);
            freshBreak = !resume;
            arena.SetOuterSize(outer);
            foreach (var soul in arena.Souls)
            {
                if (GodotObject.IsInstanceValid(soul.Node))
                    soul.SnapToPlayableCenter();
            }

            var bounds = arena.BulletCoordinateBounds;
            field.ConfigureBounds(bounds);
            DanmakuInkletBallBullet.WorldBounds = bounds;
            DanmakuInkletBallBullet.PhysicsActive = false;
            var radius = BallRadiusFor(bounds);
            table = new DanmakuInkletTable(field, bounds, radius);

            var head = HeadSpot(bounds);
            balls = resume
                ? SpawnSaved(field, bounds, snaps, head, radius, striker)
                : SpawnRack(field, bounds, head, radius, striker);
            var cue = CueCenter(balls, head);

            var strikerActor = FindActor(actors, striker.Monster);
            var donor = PickDonor(actors, fighters, striker.Monster);
            var entrance = new Task[]
            {
                FlyDonorOffAsync(donor),
                MoveStrikerToRimAsync(strikerActor, new Vector2(-radius * 2.4f, cue.Y), cue),
            };
            await Task.WhenAll(entrance);
            if (!IsFieldActive(field))
                return;

            var fell = 0f;
            while (fell < 1.4f && !RackRested(balls))
            {
                var (ok, delta) = await StepAsync(field, slip: false);
                if (!ok)
                    return;
                fell += delta;
            }

            cue = CueCenter(balls, head);
            var strikerHurt = DanmakuInkletBallBullet.SpawnBody(field, 34f, striker.Damage, striker.Monster);
            var aim = await AimAsync(field, bounds, table, strikerActor, cue, strikerHurt);
            if (!aim.Ok)
                return;

            if (!await ChargeAndStrikeAsync(field, strikerActor, balls, aim, strikerHurt, freshBreak))
                return;

            if (strikerHurt.InkletRuntime is { } hurtRuntime)
                hurtRuntime.Armed = false;

            table.SetAim(null, null, null);
            await SimBilliardsAsync(field, balls);
            await Task.WhenAll(
                ReturnStrikerAsync(strikerActor),
                DropDonorAsync(field, donor));
        }
        finally
        {
            if (balls != null)
                DanmakuInkletBilliardMemory.Remember(outer, balls);

            table?.Dispose();
            DanmakuInkletBallBullet.PhysicsActive = false;
        }
    }

    private static List<DanmakuBullet> SpawnRack(
        DanmakuBulletField field,
        Rect2 bounds,
        Vector2 head,
        float radius,
        Fighter striker)
    {
        var gap = radius * 2.04f;
        var step = gap * 0.8660254f;
        var apex = new Vector2(
            bounds.Size.X - radius * 3.2f - step * 4f,
            bounds.Size.Y * 0.5f);
        var slots = RackSlots(apex, gap, step);
        var balls = new List<DanmakuBullet>(16);
        var mouth = new Vector2(bounds.Size.X * 0.55f, -radius * 3f);
        balls.Add(DanmakuInkletBallBullet.SpawnBilliard(
            field,
            mouth + new Vector2(-radius, -radius),
            head,
            cue: true,
            number: 0,
            striker.Damage,
            striker.Monster,
            radius,
            falling: true));
        for (var i = 0; i < slots.Length; i++)
        {
            var spawn = mouth + new Vector2((i - 7f) * radius * 0.45f, -radius * (1.2f + (i % 5) * 0.8f));
            balls.Add(DanmakuInkletBallBullet.SpawnBilliard(
                field,
                spawn,
                slots[i],
                cue: false,
                number: RackNumbers[i],
                striker.Damage,
                striker.Monster,
                radius,
                falling: true));
        }

        return balls;
    }

    private static List<DanmakuBullet> SpawnSaved(
        DanmakuBulletField field,
        Rect2 bounds,
        DanmakuInkletBilliardMemory.BallSnap[] snaps,
        Vector2 head,
        float radius,
        Fighter striker)
    {
        var balls = new List<DanmakuBullet>(snaps.Length);
        var cueKept = false;
        var rng = MotionRandom("inklet.billiard.respawn");
        foreach (var snap in snaps)
        {
            if (snap.Sunk && !snap.Cue)
                continue;

            var center = snap.Cue && snap.Sunk
                ? CueRespawnSpot(bounds, head, radius, snaps, rng)
                : ClampOnFelt(snap.Center, bounds, radius);
            if (snap.Cue)
                cueKept = true;

            balls.Add(DanmakuInkletBallBullet.SpawnBilliard(
                field,
                center,
                center,
                snap.Cue,
                snap.Number,
                striker.Damage,
                striker.Monster,
                radius,
                falling: false));
        }

        if (!cueKept)
        {
            var spot = CueRespawnSpot(bounds, head, radius, snaps, rng);
            balls.Add(DanmakuInkletBallBullet.SpawnBilliard(
                field,
                spot,
                spot,
                cue: true,
                number: 0,
                striker.Damage,
                striker.Monster,
                radius,
                falling: false));
        }

        return balls;
    }

    /// <summary>顶点朝左（朝母球），8 号在第三排正中。</summary>
    private static readonly int[] RackNumbers =
    [
        1,
        2, 3,
        4, 8, 5,
        6, 7, 9, 10,
        11, 12, 13, 14, 15,
    ];

    private static Vector2[] RackSlots(Vector2 apex, float gap, float step)
    {
        var slots = new Vector2[15];
        var index = 0;
        for (var row = 0; row < 5; row++)
        {
            var count = row + 1;
            var x = apex.X + row * step;
            for (var i = 0; i < count; i++)
            {
                var y = apex.Y + (i - row * 0.5f) * gap;
                slots[index] = new Vector2(x, y);
                index++;
            }
        }

        return slots;
    }

    private static Vector2 HeadSpot(Rect2 bounds) =>
        new(Mathf.Max(bounds.Size.X * 0.22f, 48f), bounds.Size.Y * 0.5f);

    /// <summary>母球进袋后的下一颗落在台面随机空位，开球点只用于第一杆。</summary>
    private static Vector2 CueRespawnSpot(
        Rect2 bounds,
        Vector2 head,
        float radius,
        DanmakuInkletBilliardMemory.BallSnap[] snaps,
        Random rng)
    {
        var margin = Mathf.Max(radius * 2.6f, 28f);
        var minX = bounds.Position.X + margin;
        var maxX = bounds.End.X - margin;
        var minY = bounds.Position.Y + margin;
        var maxY = bounds.End.Y - margin;
        if (maxX <= minX + 4f || maxY <= minY + 4f)
            return head;

        var spanX = maxX - minX;
        var spanY = maxY - minY;
        var clear = radius * 3.1f;
        var best = head;
        var bestGap = -1f;
        for (var attempt = 0; attempt < 14; attempt++)
        {
            var spot = new Vector2(
                minX + spanX * (0.08f + rng.NextSingle() * 0.78f),
                minY + spanY * (0.10f + rng.NextSingle() * 0.80f));
            var gap = CueClearance(spot, snaps, bounds);
            if (gap > bestGap)
            {
                bestGap = gap;
                best = spot;
            }

            var leftHead = spot.DistanceTo(head) >= radius * 4f || attempt >= 8;
            if (gap >= clear && leftHead)
                return spot;
        }

        return bestGap >= radius * 2.2f ? best : head;
    }

    private static float CueClearance(Vector2 spot, DanmakuInkletBilliardMemory.BallSnap[] snaps, Rect2 bounds)
    {
        var gap = float.PositiveInfinity;
        foreach (var snap in snaps)
        {
            if (snap.Cue || snap.Sunk)
                continue;

            gap = Mathf.Min(gap, spot.DistanceTo(snap.Center));
        }

        var min = bounds.Position;
        var max = bounds.End;
        var mid = bounds.GetCenter();
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(min.X, min.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(max.X, min.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(min.X, max.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(max.X, max.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(mid.X, min.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(mid.X, max.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(min.X, mid.Y)));
        gap = Mathf.Min(gap, spot.DistanceTo(new Vector2(max.X, mid.Y)));
        return gap;
    }

    private static float BallRadiusFor(Rect2 bounds)
    {
        var shortSide = Mathf.Min(bounds.Size.X, bounds.Size.Y);
        return Mathf.Clamp(shortSide * 0.062f, 8f, 16f);
    }

    private static Vector2 CueCenter(List<DanmakuBullet> balls, Vector2 fallback)
    {
        foreach (var ball in balls)
        {
            if (ball.InkletRuntime is { Cue: true, Sunk: false } runtime)
                return runtime.Center;
        }

        return fallback;
    }

    private static Vector2 ClampOnFelt(Vector2 center, Rect2 bounds, float radius)
    {
        return new Vector2(
            Mathf.Clamp(center.X, bounds.Position.X + radius, bounds.End.X - radius),
            Mathf.Clamp(center.Y, bounds.Position.Y + radius, bounds.End.Y - radius));
    }

    private static async Task<AimShot> AimAsync(
        DanmakuBulletField field,
        Rect2 bounds,
        DanmakuInkletTable table,
        DanmakuInkletActor? striker,
        Vector2 cue,
        DanmakuBullet strikerHurt)
    {
        striker?.PlayIdleLoop();
        var shown = new Vector2(-28f, cue.Y);
        Vector2 lockedStriker = shown;
        Vector2 lockedDir = Vector2.Left;
        var elapsed = 0f;
        while (elapsed < 0.9f)
        {
            var (ok, delta) = await StepAsync(field, slip: false);
            if (!ok)
                return default;

            elapsed += delta;
            var soul = AimSoulCenter(DanmakuArenaHost.Arena);
            if (!TryAim(bounds, cue, soul, out var target, out var dir))
                continue;

            var blend = 1f - Mathf.Exp(-12f * delta);
            shown = shown.Lerp(target, blend);
            lockedStriker = shown;
            lockedDir = dir;
            table.SetAim(shown, cue, soul);
            PlaceStriker(striker, shown, strikerHurt, armed: false, cue);
        }

        return new AimShot(true, lockedStriker, lockedDir, cue);
    }

    private static async Task<bool> ChargeAndStrikeAsync(
        DanmakuBulletField field,
        DanmakuInkletActor? striker,
        List<DanmakuBullet> balls,
        AimShot aim,
        DanmakuBullet strikerHurt,
        bool freshBreak)
    {
        striker?.PlayJab(0.32f, restart: true);
        var windup = aim.Striker + aim.Direction * 18f;
        if (!await SlideStrikerAsync(field, striker, aim.Striker, windup, aim.Direction, 0.48f, strikerHurt, armed: false, aim.Cue))
            return false;

        striker?.PlayJab(2.6f, restart: false);
        var contact = aim.Striker - aim.Direction * 8f;
        if (!await SlideStrikerAsync(field, striker, windup, contact, aim.Direction, 0.11f, strikerHurt, armed: true, aim.Cue))
            return false;

        var shot = -aim.Direction;
        if (shot.LengthSquared() < 0.01f)
            shot = Vector2.Right;
        shot = shot.Normalized();
        foreach (var ball in balls)
        {
            var runtime = ball.InkletRuntime;
            if (runtime == null || runtime.Sunk)
                continue;

            runtime.Phase = DanmakuInkletBallPhase.Live;
            runtime.Armed = true;
            if (runtime.Cue)
                runtime.Velocity = shot * DanmakuInkletBallBullet.CueSpeedPxPerSec;
        }

        DanmakuInkletBallBullet.PhysicsActive = true;
        DanmakuCombatSounds.PlayInkletCueHit();
        if (freshBreak)
            DanmakuCombatSounds.PlayInkletPoolBreak();

        // 刺击不循环，time_scale 停在出手速度。球还在滚时就回到待机，避免贴成一张静图。
        striker?.ResumeHomeIdle();
        return true;
    }

    private static async Task SimBilliardsAsync(DanmakuBulletField field, List<DanmakuBullet> balls)
    {
        var elapsed = 0f;
        var slow = 0f;
        while (elapsed < 8.5f)
        {
            var (ok, delta) = await StepAsync(field, slip: false);
            if (!ok)
                return;

            elapsed += delta;
            var any = false;
            var moving = false;
            foreach (var ball in balls)
            {
                var runtime = ball.InkletRuntime;
                if (runtime == null || ball.Consumed || runtime.Sunk)
                    continue;

                any = true;
                if (runtime.Velocity.LengthSquared() > 45f * 45f)
                    moving = true;
            }

            if (!any)
                return;

            if (!moving && elapsed > 3.2f)
            {
                slow += delta;
                if (slow > 0.75f)
                    return;
            }
            else
            {
                slow = 0f;
            }
        }
    }

    private static async Task RunDiveAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        List<DanmakuInkletActor> actors,
        Fighter striker)
    {
        var actor = FindActor(actors, striker.Monster) ?? (actors.Count > 0 ? actors[0] : null);
        if (actor == null)
            return;

        var bounds = arena.BulletCoordinateBounds;
        DanmakuInkletBallBullet.WorldBounds = bounds;
        DanmakuInkletSlip.Begin(field.Node);
        actor.Lift();
        var home = DanmakuCoordBridge.TryGlobalToBulletField(actor.HomeGlobal)
            ?? new Vector2(bounds.GetCenter().X, bounds.Position.Y - 180f);
        var plan = BuildDivePlan(bounds, home);
        var scale = actor.ScaleFor(120f);
        if (GodotObject.IsInstanceValid(actor.Body))
        {
            actor.Place(home, actor.HomeRotation, actor.HomeScale);
            actor.Body.GlobalPosition = actor.HomeGlobal;
            actor.Body.Rotation = actor.HomeRotation;
            actor.ClearDiveAura();
        }

        if (!await HoldAtHomeAsync(field, actor, 0.28f))
            return;
        if (!await CrouchAsync(field, actor, 0.34f))
            return;
        if (!await SpringAsync(field, actor, plan, scale))
            return;

        var body = DanmakuInkletBallBullet.SpawnBody(field, 32f, striker.Damage, striker.Monster);
        var runtime = body.InkletRuntime;
        if (runtime != null)
        {
            runtime.Armed = false;
            runtime.Center = new Vector2(-800f, -800f);
        }

        if (!await FollowDiveAsync(field, actor, plan, bounds, scale, runtime, striker.Damage, striker.Monster))
            return;

        if (runtime != null)
        {
            runtime.Armed = false;
            runtime.Center = new Vector2(-800f, -800f);
        }

        await DropFromSkyAsync(field, actor);
        var remain = DanmakuInkletSlip.SecondsUntilClear();
        if (remain > 0f)
            await WaitAsync(field, remain, slip: true);
    }

    private static DivePlan BuildDivePlan(Rect2 bounds, Vector2 home)
    {
        var rng = MotionRandom("inklet.dive.plan");
        var fromLeft = rng.Next(2) == 0;
        var degrees = Mathf.RadToDeg(DiveAngleRadians) + (rng.NextSingle() * 16f - 8f);
        var angle = Mathf.DegToRad(degrees);
        var direction = new Vector2((fromLeft ? 1f : -1f) * Mathf.Cos(angle), Mathf.Sin(angle));
        var speed = DiveSpeedPxPerSec * (0.9f + rng.NextSingle() * 0.24f);
        var inset = bounds.Size.X < 80f || bounds.Size.Y < 80f ? 8f : 24f;
        var inner = new Rect2(
            bounds.Position + new Vector2(inset, inset),
            bounds.Size - new Vector2(inset * 2f, inset * 2f));
        var entrySpan = Mathf.Max(24f, inner.Size.X * 0.34f);
        var entryX = fromLeft
            ? inner.Position.X + 16f + rng.NextSingle() * entrySpan
            : inner.End.X - 16f - rng.NextSingle() * entrySpan;
        var entry = new Vector2(Mathf.Clamp(entryX, inner.Position.X + 8f, inner.End.X - 8f), inner.Position.Y + 6f);
        var diveStart = entry - direction * (180f + rng.NextSingle() * 80f);

        var rise = 168f + rng.NextSingle() * 70f;
        const float gravity = 2400f;
        var riseSeconds = Mathf.Sqrt(2f * rise / gravity);
        var apex = new Vector2(
            Mathf.Lerp(home.X, diveStart.X, 0.18f) + (rng.NextSingle() - 0.5f) * 28f,
            home.Y - rise);

        var points = new List<Vector2> { diveStart, entry };
        var pos = entry;
        var dir = direction;
        for (var bounce = 0; bounce < DiveBounces; bounce++)
        {
            if (!TryRayWall(inner, pos, dir, out var hit, out var inward))
                break;

            points.Add(hit);
            var reflected = dir - 2f * dir.Dot(inward) * inward;
            if (reflected.LengthSquared() < 0.0001f)
                break;

            dir = reflected.Normalized();
            pos = hit + inward * 2.5f;
        }

        var exitEnd = points[^1] + dir * 2400f;
        var legs = new List<DiveLeg>(points.Count);
        for (var i = 0; i < points.Count - 1; i++)
            legs.Add(new DiveLeg(points[i], points[i + 1], HurtAtEnd: i >= 1, Exit: false));
        legs.Add(new DiveLeg(points[^1], exitEnd, HurtAtEnd: false, Exit: true));

        return new DivePlan(
            home,
            apex,
            riseSeconds,
            -gravity * riseSeconds,
            gravity,
            0.24f + rng.NextSingle() * 0.08f,
            speed,
            legs.ToArray());
    }

    private static bool TryRayWall(Rect2 box, Vector2 origin, Vector2 dir, out Vector2 hit, out Vector2 inward)
    {
        RayHit? best = null;

        void Consider(float time, Vector2 point, Vector2 normal)
        {
            if (time < 1f || (best is { } have && time >= have.Time))
                return;

            best = new RayHit(time, point, normal);
        }

        if (dir.X > 0.0001f)
        {
            var time = (box.End.X - origin.X) / dir.X;
            var y = origin.Y + dir.Y * time;
            if (y >= box.Position.Y - 0.5f && y <= box.End.Y + 0.5f)
                Consider(time, new Vector2(box.End.X, Mathf.Clamp(y, box.Position.Y, box.End.Y)), Vector2.Left);
        }
        else if (dir.X < -0.0001f)
        {
            var time = (box.Position.X - origin.X) / dir.X;
            var y = origin.Y + dir.Y * time;
            if (y >= box.Position.Y - 0.5f && y <= box.End.Y + 0.5f)
                Consider(time, new Vector2(box.Position.X, Mathf.Clamp(y, box.Position.Y, box.End.Y)), Vector2.Right);
        }

        if (dir.Y > 0.0001f)
        {
            var time = (box.End.Y - origin.Y) / dir.Y;
            var x = origin.X + dir.X * time;
            if (x >= box.Position.X - 0.5f && x <= box.End.X + 0.5f)
                Consider(time, new Vector2(Mathf.Clamp(x, box.Position.X, box.End.X), box.End.Y), Vector2.Up);
        }
        else if (dir.Y < -0.0001f)
        {
            var time = (box.Position.Y - origin.Y) / dir.Y;
            var x = origin.X + dir.X * time;
            if (x >= box.Position.X - 0.5f && x <= box.End.X + 0.5f)
                Consider(time, new Vector2(Mathf.Clamp(x, box.Position.X, box.End.X), box.Position.Y), Vector2.Down);
        }

        if (best is not { } chosen)
        {
            hit = origin;
            inward = Vector2.Zero;
            return false;
        }

        hit = chosen.Point;
        inward = chosen.Inward;
        return true;
    }

    private static async Task<bool> HoldAtHomeAsync(DanmakuBulletField field, DanmakuInkletActor actor, float seconds)
    {
        actor.PlayIdleLoop();
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var (ok, delta) = await StepAsync(field, slip: true);
            if (!ok || !GodotObject.IsInstanceValid(actor.Body))
                return false;

            elapsed += delta;
            actor.Body.GlobalPosition = actor.HomeGlobal;
            actor.Body.Rotation = actor.HomeRotation;
            actor.Body.Scale = actor.HomeScale;
            actor.Body.Modulate = actor.HomeModulate;
            actor.ClearDiveAura();
        }

        return true;
    }

    private static async Task<bool> CrouchAsync(DanmakuBulletField field, DanmakuInkletActor actor, float seconds)
    {
        var flat = new Vector2(actor.HomeScale.X * 1.24f, actor.HomeScale.Y * 0.56f);
        var dipped = actor.HomeGlobal + new Vector2(0f, 12f);
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var (ok, delta) = await StepAsync(field, slip: true);
            if (!ok || !GodotObject.IsInstanceValid(actor.Body))
                return false;

            elapsed += delta;
            var u = Mathf.Clamp(elapsed / seconds, 0f, 1f);
            var ease = u * u * (3f - 2f * u);
            actor.Body.GlobalPosition = actor.HomeGlobal.Lerp(dipped, ease);
            actor.Body.Rotation = actor.HomeRotation;
            actor.Body.Scale = actor.HomeScale.Lerp(flat, ease);
            actor.ClearDiveAura();
        }

        return true;
    }

    private static async Task<bool> SpringAsync(
        DanmakuBulletField field,
        DanmakuInkletActor actor,
        DivePlan plan,
        Vector2 diveScale)
    {
        var diveDir = plan.Legs.Length == 0
            ? new Vector2(Mathf.Cos(DiveAngleRadians), Mathf.Sin(DiveAngleRadians))
            : plan.Legs[0].To - plan.Legs[0].From;
        if (diveDir.LengthSquared() < 0.01f)
            diveDir = Vector2.Down;
        diveDir = diveDir.Normalized();
        var diveRot = diveDir.Angle() + Mathf.Pi * 0.5f;
        var flat = new Vector2(actor.HomeScale.X * 1.24f, actor.HomeScale.Y * 0.56f);
        var tall = new Vector2(actor.HomeScale.X * 0.84f, actor.HomeScale.Y * 1.32f);
        var elapsed = 0f;
        var rising = true;
        while (rising || elapsed < plan.GlideSeconds)
        {
            var (ok, delta) = await StepAsync(field, slip: true);
            if (!ok || !GodotObject.IsInstanceValid(actor.Body))
                return false;

            elapsed += delta;
            Vector2 pos;
            float rot;
            Vector2 shown;
            var poseAura = false;
            if (rising)
            {
                var t = Mathf.Min(elapsed, plan.RiseSeconds);
                var u = Mathf.Clamp(t / Mathf.Max(0.01f, plan.RiseSeconds), 0f, 1f);
                var x = Mathf.Lerp(plan.Home.X, plan.Apex.X, u);
                var y = plan.Home.Y + plan.RiseLaunchY * t + 0.5f * plan.RiseGravity * t * t;
                pos = new Vector2(x, y);
                rot = actor.HomeRotation;
                shown = u < 0.35f
                    ? flat.Lerp(tall, u / 0.35f)
                    : tall.Lerp(actor.HomeScale, (u - 0.35f) / 0.65f);
                if (elapsed >= plan.RiseSeconds)
                {
                    rising = false;
                    elapsed = 0f;
                }
            }
            else
            {
                var u = Mathf.Clamp(elapsed / Mathf.Max(0.01f, plan.GlideSeconds), 0f, 1f);
                var ease = u * u;
                pos = plan.Apex.Lerp(plan.Legs.Length == 0 ? plan.Apex : plan.Legs[0].From, ease);
                var turn = u * u * (3f - 2f * u);
                rot = Mathf.LerpAngle(actor.HomeRotation, diveRot, turn);
                shown = actor.HomeScale.Lerp(diveScale, turn);
                poseAura = u > 0.25f;
            }

            actor.Place(pos, rot, shown);
            if (poseAura)
                actor.SetDiveAura(DanmakuInkletActor.DiveHazeDiameterPx);
            else
                actor.ClearDiveAura();
        }

        return true;
    }

    private static async Task<bool> FollowDiveAsync(
        DanmakuBulletField field,
        DanmakuInkletActor actor,
        DivePlan plan,
        Rect2 bounds,
        Vector2 scale,
        DanmakuInkletRuntime? runtime,
        int damage,
        MonsterModel source)
    {
        actor.PlayIdleLoop();
        var opening = plan.Legs.Length == 0 ? Vector2.Down : plan.Legs[0].To - plan.Legs[0].From;
        if (opening.LengthSquared() < 0.01f)
            opening = Vector2.Down;
        var shownRot = opening.Normalized().Angle() + Mathf.Pi * 0.5f;
        var hurtLeft = 0f;
        var resumeIdle = false;
        var time = 0f;
        var skidRandom = MotionRandom("inklet.dive.skid.speed");
        for (var legIndex = 0; legIndex < plan.Legs.Length; legIndex++)
        {
            var leg = plan.Legs[legIndex];
            var span = leg.To - leg.From;
            var length = span.Length();
            if (length < 0.5f)
                continue;

            var dir = span / length;
            var targetRot = dir.Angle() + Mathf.Pi * 0.5f;
            var traveled = 0f;
            var impacted = false;
            var left = false;
            while (traveled < length && time < 16f)
            {
                var (ok, delta) = await StepAsync(field, slip: true);
                if (!ok)
                    return false;

                time += delta;
                traveled += plan.Speed * delta;
                var u = Mathf.Clamp(traveled / length, 0f, 1f);
                var center = leg.From.Lerp(leg.To, u);
                var inside = bounds.HasPoint(center);
                if (inside)
                    DanmakuInkletSlip.AddPoint(center);

                if (!impacted && leg.HurtAtEnd && traveled >= length)
                {
                    impacted = true;
                    actor.PlayHurt();
                    hurtLeft = 0.28f;
                    resumeIdle = true;
                    DanmakuInkletBallBullet.SpawnSkids(field, leg.To - dir * 10f, -dir, damage, source, (uint)legIndex, skidRandom);
                }

                var prevHurt = hurtLeft;
                hurtLeft = Mathf.Max(0f, hurtLeft - delta);
                if (resumeIdle && prevHurt > 0f && hurtLeft <= 0f)
                {
                    actor.PlayIdleLoop();
                    resumeIdle = false;
                }

                shownRot = Mathf.LerpAngle(shownRot, targetRot, 1f - Mathf.Exp(-16f * delta));
                var impact = hurtLeft > 0f ? hurtLeft / 0.28f : 0f;
                var breathe = 1f + 0.08f * Mathf.Sin(time * 16f);
                var posed = new Vector2(
                    scale.X * (1f + 0.34f * impact) / breathe,
                    scale.Y * (1f - 0.28f * impact) * breathe);
                var wobble = Mathf.Sin(time * 17f) * 0.06f * (1f - impact);
                PoseDiver(actor, center, shownRot + wobble, posed, runtime, inside);

                if (leg.Exit && traveled > 70f && !bounds.Grow(460f).HasPoint(center))
                {
                    left = true;
                    break;
                }
            }

            if (left || time >= 16f)
                break;
        }

        return true;
    }

    private static void PoseDiver(
        DanmakuInkletActor actor,
        Vector2 center,
        float rotation,
        Vector2 scale,
        DanmakuInkletRuntime? runtime,
        bool armed)
    {
        actor.Place(center, rotation, scale);
        actor.SetDiveAura(DanmakuInkletActor.DiveHazeDiameterPx);
        if (runtime == null)
            return;

        runtime.Center = center;
        runtime.Armed = armed;
    }

    private static async Task DropFromSkyAsync(DanmakuBulletField field, DanmakuInkletActor actor)
    {
        if (!GodotObject.IsInstanceValid(actor.Body))
            return;

        actor.ClearDiveAura();
        actor.Body.Visible = true;
        actor.Body.Modulate = actor.HomeModulate;
        actor.Body.Rotation = actor.HomeRotation;
        actor.Body.Scale = actor.HomeScale;
        var sky = actor.HomeGlobal + new Vector2(0f, -380f);
        actor.Body.GlobalPosition = sky;
        var elapsed = 0f;
        const float duration = 0.45f;
        while (elapsed < duration)
        {
            var (ok, delta) = await StepAsync(field, slip: true);
            if (!ok)
                return;

            elapsed += delta;
            var u = Mathf.Clamp(elapsed / duration, 0f, 1f);
            if (GodotObject.IsInstanceValid(actor.Body))
                actor.Body.GlobalPosition = sky.Lerp(actor.HomeGlobal, u * u);
        }

        if (GodotObject.IsInstanceValid(actor.Body))
        {
            actor.Body.GlobalPosition = actor.HomeGlobal;
            actor.Body.Scale = actor.HomeScale;
            actor.Body.Rotation = actor.HomeRotation;
        }
    }

    private static async Task FlyDonorOffAsync(DanmakuInkletActor? donor)
    {
        if (donor == null || !GodotObject.IsInstanceValid(donor.Body))
            return;

        donor.Lift();
        var off = new Vector2(donor.HomeGlobal.X, -140f);
        await donor.TweenTo(
            off,
            donor.ScaleFor(DanmakuSoul.HitboxSize.X),
            donor.HomeRotation,
            0.32f,
            Tween.EaseType.In,
            Tween.TransitionType.Cubic);
        if (GodotObject.IsInstanceValid(donor.Body))
            donor.Body.Visible = false;
    }

    private static async Task MoveStrikerToRimAsync(DanmakuInkletActor? striker, Vector2 fieldPoint, Vector2 cue)
    {
        if (striker == null)
            return;

        striker.Lift();
        var global = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint);
        if (global is not { } destination)
            return;

        var scale = FaceCue(striker.ScaleFor(120f), fieldPoint, cue);
        if (GodotObject.IsInstanceValid(striker.Body) && scale.X != 0f && Mathf.Sign(striker.Body.Scale.X) != Mathf.Sign(scale.X))
            striker.Body.Scale = new Vector2(scale.X, striker.Body.Scale.Y);

        await striker.TweenTo(
            destination,
            scale,
            striker.HomeRotation,
            0.32f,
            Tween.EaseType.Out,
            Tween.TransitionType.Cubic);
    }

    private static async Task<bool> SlideStrikerAsync(
        DanmakuBulletField field,
        DanmakuInkletActor? striker,
        Vector2 from,
        Vector2 to,
        Vector2 direction,
        float seconds,
        DanmakuBullet strikerHurt,
        bool armed,
        Vector2 cue)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var (ok, delta) = await StepAsync(field, slip: false);
            if (!ok)
                return false;

            elapsed += delta;
            var u = Mathf.Clamp(elapsed / Mathf.Max(0.01f, seconds), 0f, 1f);
            PlaceStriker(striker, from.Lerp(to, u), strikerHurt, armed, cue);
        }

        PlaceStriker(striker, to, strikerHurt, armed, cue);
        return true;
    }

    private static void PlaceStriker(
        DanmakuInkletActor? striker,
        Vector2 fieldPoint,
        DanmakuBullet? strikerHurt,
        bool armed,
        Vector2 cue)
    {
        if (striker != null)
            striker.Place(fieldPoint, striker.HomeRotation, FaceCue(striker.ScaleFor(120f), fieldPoint, cue));

        if (strikerHurt?.InkletRuntime is { } runtime)
        {
            runtime.Center = fieldPoint;
            runtime.Armed = armed;
        }
    }

    /// <summary>立绘默认朝左。母球在右侧时镜像，脸朝球台。</summary>
    private static Vector2 FaceCue(Vector2 scale, Vector2 from, Vector2 cue)
    {
        if (cue.X >= from.X)
            return new Vector2(-scale.X, scale.Y);

        return scale;
    }

    private static async Task ReturnStrikerAsync(DanmakuInkletActor? striker)
    {
        if (striker == null || !GodotObject.IsInstanceValid(striker.Body))
            return;

        striker.Body.Visible = true;
        await striker.TweenTo(
            striker.HomeGlobal,
            striker.HomeScale,
            striker.HomeRotation,
            0.35f,
            Tween.EaseType.InOut,
            Tween.TransitionType.Cubic);
    }

    private static async Task DropDonorAsync(DanmakuBulletField field, DanmakuInkletActor? donor)
    {
        if (donor == null)
            return;

        await DropFromSkyAsync(field, donor);
    }

    private static bool TryAim(Rect2 bounds, Vector2 cue, Vector2 soul, out Vector2 striker, out Vector2 direction)
    {
        var away = cue - soul;
        direction = away.LengthSquared() < 16f ? Vector2.Left : away.Normalized();
        if (!RayExit(bounds, cue, direction, out var hit))
            hit = cue + direction * 48f;

        striker = hit + direction * 32f;
        return true;
    }

    private static bool RayExit(Rect2 rect, Vector2 origin, Vector2 direction, out Vector2 hit)
    {
        var best = float.PositiveInfinity;
        Vector2? chosen = null;

        void Consider(float t, Vector2 point)
        {
            if (t <= 0.001f || t >= best)
                return;
            if (point.X < rect.Position.X - 1f || point.X > rect.End.X + 1f)
                return;
            if (point.Y < rect.Position.Y - 1f || point.Y > rect.End.Y + 1f)
                return;

            best = t;
            chosen = point;
        }

        if (Mathf.Abs(direction.X) > 0.0001f)
        {
            var tRight = (rect.End.X - origin.X) / direction.X;
            Consider(tRight, new Vector2(rect.End.X, origin.Y + direction.Y * tRight));
            var tLeft = (rect.Position.X - origin.X) / direction.X;
            Consider(tLeft, new Vector2(rect.Position.X, origin.Y + direction.Y * tLeft));
        }

        if (Mathf.Abs(direction.Y) > 0.0001f)
        {
            var tBottom = (rect.End.Y - origin.Y) / direction.Y;
            Consider(tBottom, new Vector2(origin.X + direction.X * tBottom, rect.End.Y));
            var tTop = (rect.Position.Y - origin.Y) / direction.Y;
            Consider(tTop, new Vector2(origin.X + direction.X * tTop, rect.Position.Y));
        }

        hit = chosen ?? origin;
        return chosen.HasValue;
    }

    private static Vector2 AimSoulCenter(DanmakuArena? arena)
    {
        if (arena == null)
            return Vector2.Zero;

        DanmakuSoul? chosen = null;
        var bestId = ulong.MaxValue;
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;

            var id = soul.BoundPlayerNetId ?? ulong.MaxValue;
            if (chosen != null && id >= bestId)
                continue;

            chosen = soul;
            bestId = id;
        }

        chosen ??= arena.LocalSoul;
        if (chosen == null || !GodotObject.IsInstanceValid(chosen.Node))
            return arena.BulletCoordinateBounds.GetCenter();

        return chosen.GetHitbox().GetCenter();
    }

    private static Vector2 ComputeBilliardOuter(DanmakuArena arena)
    {
        var viewport = arena.Node.IsInsideTree()
            ? arena.Node.GetViewportRect().Size
            : Vector2.Zero;
        if (viewport.X < 64f || viewport.Y < 64f)
            viewport = new Vector2(1920f, 1080f);

        var availH = Mathf.Max(420f, viewport.Y - DanmakuArena.HandReservedBottomPx - 20f);
        var availW = Mathf.Max(360f, viewport.X - 40f);
        var length = Mathf.Min(660f, availW);
        var shortSide = Mathf.Min(availH, Mathf.Max(380f, length * 0.64f));
        if (shortSide > length - 48f)
            shortSide = Mathf.Max(320f, length - 48f);

        const float shrink = 0.67f;
        return new Vector2(length * shrink, shortSide * shrink);
    }

    private static Fighter PickStriker(IReadOnlyList<Fighter> fighters, List<DanmakuInkletActor> actors)
    {
        var best = fighters[0];
        var bestX = ActorX(actors, best.Monster);
        for (var i = 1; i < fighters.Count; i++)
        {
            var candidate = fighters[i];
            var x = ActorX(actors, candidate.Monster);
            if (candidate.Damage > best.Damage || (candidate.Damage == best.Damage
                && (x < bestX || (x == bestX && candidate.Monster.Creature.CombatId < best.Monster.Creature.CombatId))))
            {
                best = candidate;
                bestX = x;
            }
        }

        return best;
    }

    private static Random MotionRandom(string purpose)
    {
        if (!DanmakuBulletResolveAction.UsesActionQueue || DanmakuBulletNetworkState.PatternEmission is not { } emission)
            return Random.Shared;

        return emission.CreateRandom(purpose, RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL);
    }

    private static DanmakuInkletActor? PickDonor(
        List<DanmakuInkletActor> actors,
        IReadOnlyList<Fighter> fighters,
        MonsterModel striker)
    {
        DanmakuInkletActor? fallback = null;
        foreach (var actor in actors)
        {
            if (ReferenceEquals(actor.Monster, striker))
                continue;

            var participating = false;
            foreach (var fighter in fighters)
            {
                if (ReferenceEquals(fighter.Monster, actor.Monster))
                    participating = true;
            }

            if (!participating)
                return actor;

            fallback ??= actor;
        }

        return fallback;
    }

    private static DanmakuInkletActor? FindActor(List<DanmakuInkletActor> actors, MonsterModel monster)
    {
        foreach (var actor in actors)
        {
            if (ReferenceEquals(actor.Monster, monster))
                return actor;
        }

        return null;
    }

    private static float ActorX(List<DanmakuInkletActor> actors, MonsterModel monster) =>
        FindActor(actors, monster)?.HomeGlobal.X ?? 0f;

    private static int CountAlive()
    {
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null)
            return 0;

        var count = 0;
        foreach (var enemy in combat.Enemies)
        {
            if (enemy.IsAlive && DanmakuMonsterKinds.IsInklet(enemy.Monster))
                count++;
        }

        return count;
    }

    private static bool RackRested(List<DanmakuBullet> balls)
    {
        foreach (var ball in balls)
        {
            if (ball.InkletRuntime is { Phase: DanmakuInkletBallPhase.Fall, Sunk: false })
                return false;
        }

        return true;
    }

    private static async Task<bool> WaitAsync(DanmakuBulletField field, float seconds, bool slip)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var (ok, delta) = await StepAsync(field, slip);
            if (!ok)
                return false;
            elapsed += delta;
        }

        return IsFieldActive(field);
    }

    private static async Task<(bool Ok, float Delta)> StepAsync(DanmakuBulletField field, bool slip)
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        if (!IsFieldActive(field))
            return (false, 0f);

        var delta = await DanmakuFrameWait.NextClampedDeltaAsync();
        if (slip)
            DanmakuInkletSlip.Tick(delta);
        return (IsFieldActive(field), delta);
    }

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;

    private sealed class SharedRun
    {
        internal object Gate { get; } = new();

        internal List<Fighter> Participants { get; } = [];

        internal TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly record struct Fighter(
        MonsterModel Monster, int Damage, DanmakuBulletNetworkState.Emission? Emission);

    private readonly record struct AimShot(bool Ok, Vector2 Striker, Vector2 Direction, Vector2 Cue);

    private readonly record struct DivePlan(
        Vector2 Home,
        Vector2 Apex,
        float RiseSeconds,
        float RiseLaunchY,
        float RiseGravity,
        float GlideSeconds,
        float Speed,
        DiveLeg[] Legs);

    private readonly record struct DiveLeg(Vector2 From, Vector2 To, bool HurtAtEnd, bool Exit);

    private readonly record struct RayHit(float Time, Vector2 Point, Vector2 Inward);
}
