using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=13</c>：三带抓痕。
/// 双只：前排右侧横扫 / 后排上方纵扫。
/// 单只：首击横/纵随机；每完成一次攻击后，切换轴向概率 +25%。
/// </summary>
internal static class DanmakuNibbitButtPattern
{
    private const int BandCount = DanmakuNibbitScratchBullet.BandCount;

    private const float SlideSeconds = 0.4f;

    /// <summary>首击在常规前摇之外再多等的时间。</summary>
    private const float FirstAttackExtraWindupSeconds = 0.3f;

    private const float ScratchActiveSeconds = 0.75f;

    private const float SoulBandWeightMultiplier = 2.5f;

    /// <summary>框缘外侧偏移（弹场局部 px）。</summary>
    private const float OutsideMarginFieldPx = 72f;

    /// <summary>纵扫就位时再右移，减轻「对准哪一列」的视觉迷惑。</summary>
    private const float VerticalRestOffsetXPx = 20f;

    /// <summary>上方就位时 Visuals 逆时针 90°（弧度）。</summary>
    private const float VerticalAttackRotationRadians = -Mathf.Pi * 0.5f;

    private enum Axis
    {
        /// <summary>三行；停在框右侧。</summary>
        Horizontal,

        /// <summary>三列；停在框上方并旋转。</summary>
        Vertical,
    }

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, attackCount: 4, windupSeconds: 0.45f, durationSeconds: 6f);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, attackCount: 7, windupSeconds: 0.36f, durationSeconds: 10f);

    private static async Task RunCoreAsync(
        MonsterModel enemy,
        int damagePerBullet,
        int attackCount,
        float windupSeconds,
        float durationSeconds)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature);
        var visuals = creatureNode?.Visuals as Node2D;
        var homeVisualLocal = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.Position
            : (Vector2?)null;
        var homeRotation = visuals != null && GodotObject.IsInstanceValid(visuals)
            ? visuals.Rotation
            : 0f;

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        var startMsec = DanmakuTimeStopController.WorldMsec;
        var currentBand = -1;
        var solo = CountAliveNibbits(enemy) < 2;
        var rng = DanmakuPatternRandom.Create("nibbit.scratch");
        var axis = ResolveInitialAxis(enemy, solo, rng);
        // 单只：每次攻击完成后切换横纵的概率 +25%（首击前为 0）。
        var axisSwitchChance = 0f;

        try
        {
            for (var attack = 0; attack < attackCount; attack++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                if (ElapsedSeconds(startMsec) >= durationSeconds)
                    break;

                var nextBand = PickBand(axis, currentBand, bounds, arena.LocalSoul, rng);
                await SlideVisualsToBandAsync(
                    creatureNode,
                    visuals,
                    axis,
                    nextBand,
                    bounds,
                    SlideSeconds,
                    attackRotation: axis == Axis.Vertical ? VerticalAttackRotationRadians : homeRotation);
                currentBand = nextBand;

                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                var attackWindup = windupSeconds + (attack == 0 ? FirstAttackExtraWindupSeconds : 0f);
                await WaitSecondsBounded(attackWindup, field, enemy, startMsec, durationSeconds);

                if (!IsFieldActive(field) || enemy.Creature.IsDead || ElapsedSeconds(startMsec) >= durationSeconds)
                    break;

                await PerformBandAttackAsync(
                    enemy,
                    field,
                    bounds,
                    axis,
                    nextBand,
                    (uint)attack,
                    damagePerBullet,
                    startMsec,
                    durationSeconds);

                if (solo)
                {
                    axisSwitchChance = Math.Min(1f, axisSwitchChance + 0.25f);
                    if (rng.NextDouble() < axisSwitchChance)
                    {
                        axis = axis == Axis.Horizontal ? Axis.Vertical : Axis.Horizontal;
                        currentBand = -1;
                    }
                }
            }
        }
        finally
        {
            // 只挪 Visuals，血条 / 意图留在 NCreature 根节点原位；旋转一并复位。
            if (homeVisualLocal != null && visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                await SlideVisualsToLocalAsync(
                    visuals,
                    homeVisualLocal.Value,
                    SlideSeconds,
                    homeRotation);
            }

            var remaining = durationSeconds - ElapsedSeconds(startMsec);
            while (remaining > 0f && IsFieldActive(field) && !enemy.Creature.IsDead)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field))
                    break;

                remaining = durationSeconds - ElapsedSeconds(startMsec);
                if (remaining <= 0f)
                    break;

                _ = await DanmakuFrameWait.NextClampedDeltaAsync();
                remaining = durationSeconds - ElapsedSeconds(startMsec);
            }

            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    /// <summary>
    /// 双只：前排横扫、后排纵扫。单只：本回合首击横/纵 50/50。
    /// </summary>
    private static Axis ResolveInitialAxis(MonsterModel enemy, bool solo, Random rng)
    {
        if (solo)
            return rng.Next(2) == 0 ? Axis.Horizontal : Axis.Vertical;

        if (enemy is Nibbit { IsFront: false })
            return Axis.Vertical;

        return Axis.Horizontal;
    }

    private static int CountAliveNibbits(MonsterModel enemy)
    {
        var combatState = enemy.CombatState;
        if (combatState == null)
            return 1;

        var count = 0;
        foreach (var creature in combatState.Enemies)
        {
            if (creature.IsAlive && creature.Monster is Nibbit)
                count++;
        }

        return count;
    }

    private static async Task PerformBandAttackAsync(
        MonsterModel enemy,
        DanmakuBulletField field,
        Rect2 bounds,
        Axis axis,
        int bandIndex,
        uint attack,
        int damagePerBullet,
        ulong startMsec,
        float durationSeconds)
    {
        var entry = enemy.Id.Entry.ToLowerInvariant();
        SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_attack");
        DanmakuCombatSounds.PlayScratch();

        await CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.15f);

        if (IsFieldActive(field))
        {
            var bullet = axis == Axis.Vertical
                ? DanmakuNibbitScratchBullet.CreateColumn(bounds, bandIndex, damagePerBullet, ScratchActiveSeconds)
                : DanmakuNibbitScratchBullet.CreateLane(bounds, bandIndex, damagePerBullet, ScratchActiveSeconds);
            field.SpawnAt(bullet, enemy, "nibbit.scratch", attack);
        }

        await WaitSecondsBounded(ScratchActiveSeconds, field, enemy, startMsec, durationSeconds);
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
            if (!IsFieldActive(field) || enemy.Creature.IsDead || ElapsedSeconds(startMsec) >= durationSeconds)
                return;

            var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            elapsed += dt;
        }
    }

    private static int PickBand(Axis axis, int currentBand, Rect2 bounds, DanmakuSoul? soul, Random rng)
    {
        var soulBand = -1;
        if (soul != null && GodotObject.IsInstanceValid(soul.Node))
        {
            var center = soul.GetHitbox().GetCenter();
            soulBand = axis == Axis.Vertical
                ? DanmakuNibbitScratchBullet.GetColumnIndexForX(bounds, center.X)
                : DanmakuNibbitScratchBullet.GetLaneIndexForY(bounds, center.Y);
        }

        var weights = new float[BandCount];
        var total = 0f;
        for (var i = 0; i < BandCount; i++)
        {
            if (i == currentBand)
            {
                weights[i] = 0f;
                continue;
            }

            weights[i] = i == soulBand ? SoulBandWeightMultiplier : 1f;
            total += weights[i];
        }

        if (total <= 0f)
            return currentBand < 0 ? rng.Next(BandCount) : (currentBand + 1) % BandCount;

        var roll = (float)rng.NextDouble() * total;
        for (var i = 0; i < BandCount; i++)
        {
            roll -= weights[i];
            if (roll <= 0f)
                return i;
        }

        for (var i = BandCount - 1; i >= 0; i--)
        {
            if (weights[i] > 0f)
                return i;
        }

        return 0;
    }

    /// <summary>
    /// 只平移 / 旋转 <see cref="NCreature.Visuals"/>（Spine 外观），血条与意图挂在根节点上不跟着走。
    /// </summary>
    private static async Task SlideVisualsToBandAsync(
        NCreature? creatureNode,
        Node2D? visuals,
        Axis axis,
        int bandIndex,
        Rect2 bounds,
        float seconds,
        float attackRotation)
    {
        if (creatureNode == null || visuals == null
            || !GodotObject.IsInstanceValid(creatureNode)
            || !GodotObject.IsInstanceValid(visuals))
            return;

        Vector2 fieldPoint;
        if (axis == Axis.Vertical)
        {
            var fieldX = DanmakuNibbitScratchBullet.GetColumnCenterX(bounds, bandIndex) + VerticalRestOffsetXPx;
            var fieldY = bounds.Position.Y - OutsideMarginFieldPx;
            fieldPoint = new Vector2(fieldX, fieldY);
        }
        else
        {
            var fieldX = bounds.Position.X + bounds.Size.X + OutsideMarginFieldPx;
            var fieldY = DanmakuNibbitScratchBullet.GetLaneCenterY(bounds, bandIndex);
            fieldPoint = new Vector2(fieldX, fieldY);
        }

        var targetGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint);
        if (targetGlobal == null)
            return;

        Vector2 alignedGlobal;
        if (axis == Axis.Vertical)
        {
            var visualHalfW = creatureNode.Visuals?.Bounds.Size.X * 0.35f ?? 40f;
            alignedGlobal = new Vector2(targetGlobal.Value.X, targetGlobal.Value.Y - visualHalfW);
        }
        else
        {
            var visualHalfH = creatureNode.Visuals?.Bounds.Size.Y * 0.35f ?? 40f;
            alignedGlobal = new Vector2(targetGlobal.Value.X, targetGlobal.Value.Y + visualHalfH);
        }

        var targetLocal = creatureNode.GetGlobalTransformWithCanvas().AffineInverse() * alignedGlobal;
        await SlideVisualsToLocalAsync(visuals, targetLocal, seconds, attackRotation);
    }

    private static async Task SlideVisualsToLocalAsync(
        Node2D visuals,
        Vector2 targetLocal,
        float seconds,
        float? targetRotation = null)
    {
        if (!GodotObject.IsInstanceValid(visuals))
            return;

        if (seconds <= 0f)
        {
            visuals.Position = targetLocal;
            if (targetRotation.HasValue)
                visuals.Rotation = targetRotation.Value;
            return;
        }

        var tween = visuals.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.SetEase(Tween.EaseType.InOut);
        tween.SetTrans(Tween.TransitionType.Cubic);
        tween.SetParallel(true);
        tween.TweenProperty(visuals, "position", targetLocal, seconds);
        if (targetRotation.HasValue)
            tween.TweenProperty(visuals, "rotation", targetRotation.Value, seconds);

        await DanmakuFrameWait.WaitSecondsAsync(seconds);

        if (!GodotObject.IsInstanceValid(visuals))
            return;

        // 强制落到目标，避免加速导致滑动/旋转未完成就进入前摇。
        if (tween.IsRunning())
            tween.Kill();
        visuals.Position = targetLocal;
        if (targetRotation.HasValue)
            visuals.Rotation = targetRotation.Value;
    }

    private static float ElapsedSeconds(ulong startMsec) =>
        (DanmakuTimeStopController.WorldMsec - startMsec) / 1000f;

    private static bool IsFieldActive(DanmakuBulletField field) =>
        DanmakuArenaHost.Arena?.BulletField == field;
}
