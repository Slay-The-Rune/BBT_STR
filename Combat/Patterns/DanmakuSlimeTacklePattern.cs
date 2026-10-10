using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=15</c>：小史莱姆冲撞。Visuals 站进框底，向随机灵魂抛物线跃起，落地后间隔再跳。
/// 两只冲撞时：大体型顶着小的在地上找位，起跳弹射小史莱姆扑魂，再预判落点用头顶接住。
/// 中史莱姆体型系数留给叠乘冲撞；戳刺扑击（<c>id=20</c>）是枝中粘液球，不走本跳跃。
/// </summary>
internal static partial class DanmakuSlimeTacklePattern
{
    internal const int PatternId = 15;

    private const float DurationSeconds = 6.2f;

    private const float SlideSeconds = 0.36f;

    private const float FloorInsetPx = 8f;

    private const float SideMarginPx = 16f;

    private readonly record struct SlimeHopProfile(
        float ApexPx,
        float JumpSeconds,
        float RestSeconds,
        float FirstWindupSeconds,
        int LaneIndex,
        int LaneCount,
        float LandBias,
        float SoulLean);

    private static SlimeHopProfile ResolveHop(MonsterModel enemy)
    {
        var lane = ResolveLaneIndex(enemy);
        var lanes = Mathf.Max(1, CountFloorSlimes(enemy));
        var (apex, jump, rest, windup, lean) = enemy switch
        {
            LeafSlimeM or TwigSlimeM => (108f, 0.72f, 0.4f, 0.2f, 0.5f),
            TwigSlimeS => (70f, 0.52f, 0.5f, 0.38f, 0.7f),
            _ => (86f, 0.68f, 0.34f, 0.12f, 0.4f),
        };

        if (lane % 2 == 1)
        {
            jump *= 0.84f;
            rest += 0.14f;
            apex *= 0.88f;
            windup += 0.22f;
            lean = Mathf.Clamp(lean + 0.15f, 0.25f, 0.85f);
        }

        var bias = lane % 2 == 0 ? -1f : 1f;
        if (enemy is TwigSlimeS or TwigSlimeM)
            bias = -bias;

        return new SlimeHopProfile(apex, jump, rest, windup, lane, lanes, bias, lean);
    }

    private static int ResolveLaneIndex(MonsterModel enemy)
    {
        var combatState = enemy.CombatState;
        if (combatState == null)
            return 0;

        var index = 0;
        foreach (var creature in combatState.Enemies)
        {
            if (!creature.IsAlive || !IsFloorSlime(creature.Monster))
                continue;
            if (ReferenceEquals(creature.Monster, enemy))
                return index;
            index++;
        }

        return 0;
    }

    private static int CountFloorSlimes(MonsterModel enemy)
    {
        var combatState = enemy.CombatState;
        if (combatState == null)
            return 1;

        var count = 0;
        foreach (var creature in combatState.Enemies)
        {
            if (creature.IsAlive && IsFloorSlime(creature.Monster))
                count++;
        }

        return Mathf.Max(1, count);
    }

    private static bool IsFloorSlime(MonsterModel? monster) =>
        monster is LeafSlimeS or TwigSlimeS or LeafSlimeM or TwigSlimeM;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        var visuals = creatureNode?.Visuals;
        var homeVisualLocal = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.Position
            : (Vector2?)null;
        var homeScale = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.Scale
            : Vector2.One;
        var homeParent = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.GetParent()
            : null;
        var homeChildIndex = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.GetIndex()
            : -1;
        var homeZIndex = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.ZIndex
            : 0;
        var homeZAsRelative = visuals == null
            || !GodotObject.IsInstanceValid(visuals)
            || visuals.ZAsRelative;

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        DanmakuBullet? bodyHitbox = null;
        try
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                AttachVisualsToArenaInterior(visuals, arena.Interior);
                bodyHitbox = field.Spawn(DanmakuSlimeTackleBullet.Create(damagePerBullet, visuals), enemy);
                if (bodyHitbox != null)
                    DanmakuSlimeTackleBullet.TickMotion(bodyHitbox);
            }

            var stack = await TryJoinStackAsync(enemy);
            if (stack != null)
            {
                stack.Bind(enemy, visuals, bodyHitbox);
                if (stack.IsCarrier(enemy))
                    await DriveStackAsync(arena, field, bounds, enemy, stack);
                else
                    await RideStackAsync(arena, field, bounds, visuals, enemy, stack);
            }
            else
            {
                var hop = ResolveHop(enemy);
                await SlideToFloorAsync(creatureNode, visuals, bounds, enemy, hop);
                await RunSoloHopLoopAsync(arena, field, bounds, visuals, enemy, hop, Time.GetTicksMsec());
            }
        }
        finally
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                RestoreVisualsParent(visuals, homeParent, homeChildIndex, homeZIndex, homeZAsRelative);
                visuals.Scale = homeScale;
                if (homeVisualLocal != null)
                    await SlideVisualsToLocalAsync(visuals, homeVisualLocal.Value, SlideSeconds);
            }

            if (bodyHitbox != null)
            {
                if (bodyHitbox.SlimeTackleRuntime != null)
                {
                    bodyHitbox.SlimeTackleRuntime.SuppressHit = false;
                    bodyHitbox.SlimeTackleRuntime.HitActive = false;
                }

                bodyHitbox.Consumed = true;
            }

            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static async Task RunSoloHopLoopAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals? visuals,
        MonsterModel enemy,
        SlimeHopProfile hop,
        ulong startMsec)
    {
        if (!IsFieldActive(field) || enemy.Creature.IsDead)
            return;

        await WaitSecondsBounded(hop.FirstWindupSeconds, field, enemy, startMsec, DurationSeconds);

        while (IsFieldActive(field) && !enemy.Creature.IsDead
               && ElapsedSeconds(startMsec) + hop.JumpSeconds <= DurationSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                break;

            await JumpAtSoulAsync(arena, field, bounds, visuals, enemy, hop);

            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                break;

            var rest = Mathf.Min(hop.RestSeconds, DurationSeconds - ElapsedSeconds(startMsec));
            if (rest <= 0.05f)
                break;

            await WaitSecondsBounded(rest, field, enemy, startMsec, DurationSeconds);
        }

        var remaining = DurationSeconds - ElapsedSeconds(startMsec);
        if (remaining > 0f)
            await WaitSecondsBounded(remaining, field, enemy, startMsec, DurationSeconds);
    }

    private static async Task JumpAtSoulAsync(
        DanmakuArena arena,
        DanmakuBulletField field,
        Rect2 bounds,
        NCreatureVisuals? visuals,
        MonsterModel enemy,
        SlimeHopProfile hop)
    {
        if (visuals == null || !GodotObject.IsInstanceValid(visuals)
            || !DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(visuals, out var startFeet)
            || !DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(visuals, out var startCenter))
            return;

        var soulField = PickSoulFieldPoint(arena, enemy) ?? bounds.GetCenter();
        var landOffset = hop.LandBias * (38f + enemy.Rng.NextFloat() * 32f);
        var landX = ClampFloorX(bounds, visuals, soulField.X + landOffset);
        FaceToward(visuals, landX - startCenter.X);

        if (!DanmakuSlimeTackleBullet.TryGetFeetFieldPoint(visuals, out startFeet)
            || !DanmakuSlimeTackleBullet.TryGetBodyCenterFieldPoint(visuals, out startCenter))
            return;

        var landFeet = new Vector2(landX, ResolveFloorY(bounds));
        var landCenter = startCenter + (landFeet - startFeet);
        var midX = Mathf.Lerp((startCenter.X + landCenter.X) * 0.5f, soulField.X, hop.SoulLean);
        var floorY = Mathf.Min(startCenter.Y, landCenter.Y);
        // 二次贝塞尔 t=0.5 的实际顶点只有控制点高度的一半，控制点按 2× 顶点抬。
        var apexY = Mathf.Max(bounds.Position.Y + 20f, floorY - hop.ApexPx * 2f);
        var control = new Vector2(midX, apexY);
        var centerLocal = DanmakuSlimeTackleBullet.GetBodyCenterLocal(visuals);

        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
        _ = CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f);

        var elapsed = 0f;
        while (elapsed < hop.JumpSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead || !GodotObject.IsInstanceValid(visuals))
                break;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
            var t = SlamEase(Mathf.Clamp(elapsed / hop.JumpSeconds, 0f, 1f));
            MoveVisualsSoLocalPointAt(visuals, centerLocal, SampleQuadratic(startCenter, control, landCenter, t));
        }

        if (GodotObject.IsInstanceValid(visuals))
            MoveVisualsSoLocalPointAt(visuals, Vector2.Zero, landFeet);

        if (IsFieldActive(field) && !enemy.Creature.IsDead)
            DanmakuCombatSounds.PlayPhrogLandImpact();
    }

    private static void AttachVisualsToArenaInterior(NCreatureVisuals visuals, Control interior)
    {
        if (!GodotObject.IsInstanceValid(visuals) || !GodotObject.IsInstanceValid(interior))
            return;

        if (visuals.GetParent() == interior)
            return;

        var global = visuals.GlobalPosition;
        visuals.GetParent()?.RemoveChild(visuals);
        interior.AddChild(visuals);
        visuals.ZAsRelative = true;
        visuals.ZIndex = 1;
        visuals.GlobalPosition = global;
    }

    private static void RestoreVisualsParent(
        NCreatureVisuals visuals,
        Node? homeParent,
        int homeChildIndex,
        int homeZIndex,
        bool homeZAsRelative)
    {
        if (!GodotObject.IsInstanceValid(visuals) || homeParent == null || !GodotObject.IsInstanceValid(homeParent))
            return;

        var global = visuals.GlobalPosition;
        var current = visuals.GetParent();
        if (current != homeParent)
        {
            current?.RemoveChild(visuals);
            homeParent.AddChild(visuals);
            if (homeChildIndex >= 0 && homeChildIndex < homeParent.GetChildCount())
                homeParent.MoveChild(visuals, homeChildIndex);
        }

        visuals.ZIndex = homeZIndex;
        visuals.ZAsRelative = homeZAsRelative;
        visuals.GlobalPosition = global;
    }

    private static async Task SlideToFloorAsync(
        NCreature? creatureNode,
        NCreatureVisuals? visuals,
        Rect2 bounds,
        MonsterModel enemy,
        SlimeHopProfile hop)
    {
        if (creatureNode == null || visuals == null
            || !GodotObject.IsInstanceValid(creatureNode)
            || !GodotObject.IsInstanceValid(visuals)
            || !DanmakuSlimeTackleBullet.TryGetBodyFieldRect(visuals, out var body))
            return;

        var minX = FloorMinX(bounds, body);
        var maxX = FloorMaxX(bounds, body);
        var lanes = Mathf.Max(1, hop.LaneCount);
        var lane = Mathf.Clamp(hop.LaneIndex, 0, lanes - 1);
        var laneSpan = (maxX - minX) / lanes;
        var laneMin = minX + lane * laneSpan;
        var pad = laneSpan * 0.14f;
        var x = Mathf.Lerp(laneMin + pad, laneMin + laneSpan - pad, enemy.Rng.NextFloat());
        var feet = new Vector2(x, ResolveFloorY(bounds));
        if (!TryGetLocalPositionForLocalPoint(visuals, Vector2.Zero, feet, out var targetLocal))
            return;

        await SlideVisualsToLocalAsync(visuals, targetLocal, SlideSeconds);
    }

    private static async Task SlideVisualsToLocalAsync(NCreatureVisuals visuals, Vector2 targetLocal, float seconds)
    {
        if (!GodotObject.IsInstanceValid(visuals))
            return;

        if (seconds <= 0f)
        {
            visuals.Position = targetLocal;
            return;
        }

        var tween = visuals.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.SetEase(Tween.EaseType.InOut);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(visuals, "position", targetLocal, seconds);
        await DanmakuFrameWait.WaitSecondsAsync(seconds);

        if (!GodotObject.IsInstanceValid(visuals))
            return;

        if (tween.IsRunning())
            tween.Kill();
        visuals.Position = targetLocal;
    }

    private static void MoveVisualsSoLocalPointAt(NCreatureVisuals visuals, Vector2 localPoint, Vector2 fieldTarget)
    {
        if (!GodotObject.IsInstanceValid(visuals))
            return;

        var targetGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldTarget);
        if (targetGlobal == null)
            return;

        var currentGlobal = visuals.GetGlobalTransformWithCanvas() * localPoint;
        visuals.GlobalPosition += targetGlobal.Value - currentGlobal;
    }

    private static bool TryGetLocalPositionForLocalPoint(
        NCreatureVisuals visuals,
        Vector2 localPoint,
        Vector2 fieldTarget,
        out Vector2 local)
    {
        local = default;
        var targetGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldTarget);
        if (targetGlobal == null)
            return false;

        var currentGlobal = visuals.GetGlobalTransformWithCanvas() * localPoint;
        var newGlobal = visuals.GlobalPosition + (targetGlobal.Value - currentGlobal);
        if (visuals.GetParent() is CanvasItem parent
            && GodotObject.IsInstanceValid(parent)
            && parent.IsInsideTree())
        {
            local = parent.GetGlobalTransformWithCanvas().AffineInverse() * newGlobal;
            return true;
        }

        local = visuals.Position;
        return false;
    }

    private static Vector2? PickSoulFieldPoint(DanmakuArena arena, MonsterModel enemy)
    {
        var candidates = new List<DanmakuSoul>();
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                continue;
            candidates.Add(soul);
        }

        if (candidates.Count == 0)
            return null;

        var pick = candidates[enemy.Rng.NextInt(0, candidates.Count)];
        return DanmakuCoordBridge.TryGlobalToBulletField(pick.GetGlobalHitboxCenter());
    }

    private static float ResolveFloorY(Rect2 bounds) =>
        bounds.End.Y - FloorInsetPx;

    private static float ClampFloorX(Rect2 bounds, NCreatureVisuals visuals, float x)
    {
        if (!DanmakuSlimeTackleBullet.TryGetBodyFieldRect(visuals, out var body))
            return Mathf.Clamp(x, bounds.Position.X + SideMarginPx, bounds.End.X - SideMarginPx);

        return Mathf.Clamp(x, FloorMinX(bounds, body), FloorMaxX(bounds, body));
    }

    private static float FloorMinX(Rect2 bounds, Rect2 bodyFieldRect) =>
        bounds.Position.X + FloorPadX(bodyFieldRect);

    private static float FloorMaxX(Rect2 bounds, Rect2 bodyFieldRect) =>
        bounds.End.X - FloorPadX(bodyFieldRect);

    private static float FloorPadX(Rect2 bodyFieldRect) =>
        Mathf.Max(SideMarginPx, bodyFieldRect.Size.X * 0.5f + 4f);

    private static Vector2 SampleQuadratic(Vector2 p0, Vector2 p1, Vector2 p2, float t)
    {
        var u = 1f - t;
        return u * u * p0 + 2f * u * t * p1 + t * t * p2;
    }

    /// <summary>前半段快起到顶点，后半段加速砸地。</summary>
    private static float SlamEase(float t)
    {
        if (t <= 0.42f)
        {
            var u = t / 0.42f;
            var easeOut = 1f - (1f - u) * (1f - u);
            return easeOut * 0.5f;
        }

        var v = (t - 0.42f) / 0.58f;
        return 0.5f + v * v * 0.5f;
    }

    private static void FaceToward(NCreatureVisuals visuals, float deltaX)
    {
        if (Mathf.Abs(deltaX) < 4f || !GodotObject.IsInstanceValid(visuals))
            return;

        var scale = visuals.Scale;
        var mag = Mathf.Abs(scale.X) < 0.01f ? 1f : Mathf.Abs(scale.X);
        visuals.Scale = new Vector2(deltaX < 0f ? -mag : mag, scale.Y);
    }

    private static async Task WaitSecondsBounded(
        float seconds,
        DanmakuBulletField field,
        MonsterModel enemy,
        ulong startMsec,
        float durationSeconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;
            if (ElapsedSeconds(startMsec) >= durationSeconds)
                return;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private static float ElapsedSeconds(ulong startMsec) =>
        (Time.GetTicksMsec() - startMsec) / 1000f;

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
