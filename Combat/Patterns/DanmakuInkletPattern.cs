using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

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

            run.Participants.Add(new Fighter(enemy, damagePerBullet));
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

    /// <summary>等饮水机雨跑满 300 个 30fps 帧。模拟停掉时最多再等 20 秒，避免软锁。</summary>
    private static async Task<bool> RunRainAsync(DanmakuBulletField field)
    {
        var guard = 0f;
        while (!DanmakuInkletRain.IsFinished && guard < 20f)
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
                MoveStrikerToRimAsync(strikerActor, new Vector2(-radius * 2.4f, cue.Y), Vector2.Right),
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
        foreach (var snap in snaps)
        {
            if (snap.Sunk && !snap.Cue)
                continue;

            var center = snap.Cue && snap.Sunk
                ? head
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
            balls.Add(DanmakuInkletBallBullet.SpawnBilliard(
                field,
                head,
                head,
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
            PlaceStriker(striker, shown, dir, strikerHurt, armed: false);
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
        var windup = aim.Striker + aim.Direction * 36f;
        if (!await SlideStrikerAsync(field, striker, aim.Striker, windup, aim.Direction, 0.48f, strikerHurt, armed: false))
            return false;

        striker?.PlayJab(2.6f, restart: false);
        var contact = aim.Striker - aim.Direction * 10f;
        if (!await SlideStrikerAsync(field, striker, windup, contact, aim.Direction, 0.11f, strikerHurt, armed: true))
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

        var direction = new Vector2(Mathf.Cos(DiveAngleRadians), Mathf.Sin(DiveAngleRadians));
        var impact = new Vector2(bounds.Size.X * 0.3f, 6f);
        var center = impact - direction * 180f;
        var velocity = direction * DiveSpeedPxPerSec;
        var scale = actor.ScaleFor(120f);
        var inner = new Rect2(bounds.Position + new Vector2(24f, 24f), bounds.Size - new Vector2(48f, 48f));
        var body = DanmakuInkletBallBullet.SpawnBody(field, 32f, striker.Damage, striker.Monster);
        var runtime = body.InkletRuntime;
        var bounces = 0;
        var entered = false;
        var bouncing = false;
        var time = 0f;
        PoseDiver(actor, center, velocity, scale, runtime, armed: false);

        while (bounces < DiveBounces && time < 12f)
        {
            var (ok, delta) = await StepAsync(field, slip: true);
            if (!ok)
                return;

            time += delta;
            var next = center + velocity * delta;
            if (!bouncing)
            {
                center = next;
                entered = bounds.HasPoint(center);
                bouncing = inner.HasPoint(center);
                if (entered)
                    DanmakuInkletSlip.AddPoint(center);
            }
            else
            {
                entered = true;
                var bounced = false;
                if (next.X < inner.Position.X || next.X > inner.End.X)
                {
                    velocity.X = -velocity.X;
                    next.X = Mathf.Clamp(next.X, inner.Position.X, inner.End.X);
                    bounced = true;
                }

                if (next.Y < inner.Position.Y || next.Y > inner.End.Y)
                {
                    velocity.Y = -velocity.Y;
                    next.Y = Mathf.Clamp(next.Y, inner.Position.Y, inner.End.Y);
                    bounced = true;
                }

                if (bounced)
                    bounces++;

                center = next;
                if (bounds.HasPoint(center))
                    DanmakuInkletSlip.AddPoint(center);
            }

            PoseDiver(actor, center, velocity, scale, runtime, entered);
        }

        var flown = 0f;
        while (flown < 1.15f)
        {
            var (ok, delta) = await StepAsync(field, slip: true);
            if (!ok)
                return;

            flown += delta;
            center += velocity * delta;
            if (bounds.Grow(8f).HasPoint(center))
                DanmakuInkletSlip.AddPoint(center);

            PoseDiver(actor, center, velocity, scale, runtime, bounds.HasPoint(center));
            if (!bounds.Grow(220f).HasPoint(center))
                break;
        }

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

    private static void PoseDiver(
        DanmakuInkletActor actor,
        Vector2 center,
        Vector2 velocity,
        Vector2 scale,
        DanmakuInkletRuntime? runtime,
        bool armed)
    {
        var rotation = velocity.LengthSquared() > 1f
            ? velocity.Angle() + Mathf.Pi * 0.5f
            : GodotObject.IsInstanceValid(actor.Body) ? actor.Body.Rotation : 0f;
        actor.Place(center, rotation, scale);
        actor.SetDiveAura(150f);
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

    private static async Task MoveStrikerToRimAsync(DanmakuInkletActor? striker, Vector2 fieldPoint, Vector2 facing)
    {
        if (striker == null)
            return;

        striker.Lift();
        var global = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint);
        if (global is not { } destination)
            return;

        await striker.TweenTo(
            destination,
            striker.ScaleFor(120f),
            HeadRotation(facing),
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
        bool armed)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var (ok, delta) = await StepAsync(field, slip: false);
            if (!ok)
                return false;

            elapsed += delta;
            var u = Mathf.Clamp(elapsed / Mathf.Max(0.01f, seconds), 0f, 1f);
            PlaceStriker(striker, from.Lerp(to, u), direction, strikerHurt, armed);
        }

        PlaceStriker(striker, to, direction, strikerHurt, armed);
        return true;
    }

    private static void PlaceStriker(
        DanmakuInkletActor? striker,
        Vector2 fieldPoint,
        Vector2 awayFromSoul,
        DanmakuBullet? strikerHurt,
        bool armed)
    {
        var head = awayFromSoul.LengthSquared() > 0.01f ? -awayFromSoul.Normalized() : Vector2.Up;
        if (striker != null)
            striker.Place(fieldPoint, HeadRotation(head), striker.ScaleFor(120f));

        if (strikerHurt?.InkletRuntime is { } runtime)
        {
            runtime.Center = fieldPoint;
            runtime.Armed = armed;
        }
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
            if (candidate.Damage > best.Damage || (candidate.Damage == best.Damage && x < bestX))
            {
                best = candidate;
                bestX = x;
            }
        }

        return best;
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

    private static float HeadRotation(Vector2 headDirection) =>
        headDirection.Angle() + Mathf.Pi * 0.5f;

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

    private readonly record struct Fighter(MonsterModel Monster, int Damage);

    private readonly record struct AimShot(bool Ok, Vector2 Striker, Vector2 Direction, Vector2 Cue);
}
