using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 飞蝇菌子孢子幕：站在框右外侧 Cast 喷撒；纵向错落，不排成整齐竖列。
/// <c>id=23</c> 全红易伤；<c>id=24</c> 白伤为主 + 蓝脆弱；<c>id=25</c> 全白正弦。
/// </summary>
internal static class DanmakuFlyconidSporePattern
{
    internal const int VulnerablePatternId = 23;

    internal const int FrailPatternId = 24;

    internal const int SmashPatternId = 25;

    private const float SlideSeconds = 0.35f;

    private const float OutsideMarginFieldPx = 88f;

    private const float SpeedPxPerSec = 160f;

    private const float WaveIntervalSeconds = 1.2f;

    private const float DrainTimeoutSeconds = 2.8f;

    /// <summary>槽内 Y 抖动，相对槽高。保持错落，但不把空隙挤没。</summary>
    private const float SlotJitter = 0.22f;

    private const float SpawnXJitterPx = 14f;

    private const float SpeedJitter = 0.08f;

    private const float DriftYPxPerSec = 12f;

    internal static Task RunVulnerableAsync(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, Mode.Vulnerable);

    internal static Task RunFrailAsync(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, Mode.Frail);

    internal static Task RunSmashAsync(MonsterModel enemy, int damagePerBullet) =>
        RunCoreAsync(enemy, damagePerBullet, Mode.Smash);

    private enum Mode
    {
        Vulnerable,
        Frail,
        Smash,
    }

    private static async Task RunCoreAsync(MonsterModel enemy, int damagePerBullet, Mode mode)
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

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuFlyconidSporeBullet.IsSuppressingVanillaSpores = true;

        var (waves, perWave) = mode switch
        {
            Mode.Vulnerable => (7, 4),
            Mode.Frail => (5, 4),
            _ => (5, 4),
        };

        try
        {
            await SlideToArenaRightAsync(creatureNode, visuals, bounds);

            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            if (!enemy.Creature.IsDead)
            {
                var entry = enemy.Id.Entry.ToLowerInvariant();
                SfxCmd.Play($"event:/sfx/enemy/enemy_attacks/{entry}/{entry}_cast");
                _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0.5f);
            }

            var spawnX = ResolveSpawnX(visuals, bounds);
            var rng = DanmakuPatternRandom.Create("flyconid.spores");
            for (var wave = 0; wave < waves; wave++)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsFieldActive(field) || enemy.Creature.IsDead)
                    break;

                SpawnWave(field, bounds, spawnX, perWave, mode, damagePerBullet, enemy, rng, wave);

                if (wave < waves - 1)
                    await WaitSecondsAsync(WaveIntervalSeconds, field, enemy);
            }

            await WaitSecondsAsync(DrainTimeoutSeconds, field, enemy);
        }
        finally
        {
            if (homeVisualLocal != null && visuals != null && GodotObject.IsInstanceValid(visuals))
                await SlideVisualsToLocalAsync(visuals, homeVisualLocal.Value, SlideSeconds);

            DanmakuFlyconidSporeBullet.IsSuppressingVanillaSpores = false;
            if (IsFieldActive(field))
                field.EndSimulation();
        }
    }

    private static void SpawnWave(
        DanmakuBulletField field,
        Rect2 bounds,
        float spawnX,
        int perWave,
        Mode mode,
        int damagePerBullet,
        MonsterModel enemy,
        Random rng,
        int wave)
    {
        var sine = mode == Mode.Smash;
        var ys = ScatterYs(bounds, perWave, rng);
        var frailIndex = mode == Mode.Frail ? rng.Next(perWave) : -1;

        for (var i = 0; i < perWave; i++)
        {
            var kind = ResolveKind(mode, i, frailIndex);
            var x = spawnX + RandSigned(rng, SpawnXJitterPx);
            var speed = SpeedPxPerSec * (1f + RandSigned(rng, SpeedJitter));
            var amplitude = sine ? 18f + (float)rng.NextDouble() * 10f : 0f;
            var omega = sine ? Mathf.Tau * (0.45f + (float)rng.NextDouble() * 0.18f) : 0f;
            var phase = sine ? (float)rng.NextDouble() * Mathf.Tau : 0f;
            var driftY = sine ? 0f : RandSigned(rng, DriftYPxPerSec);
            field.SpawnAt(
                DanmakuFlyconidSporeBullet.Create(
                    new Vector2(x, ys[i]),
                    speed,
                    kind,
                    damagePerBullet,
                    amplitude,
                    omega,
                    phase,
                    driftY),
                enemy, "flyconid.spore", (uint)(wave * perWave + i));
        }
    }

    private static DanmakuFlyconidSporeKind ResolveKind(Mode mode, int index, int frailIndex) =>
        mode switch
        {
            Mode.Vulnerable => DanmakuFlyconidSporeKind.Vulnerable,
            Mode.Frail when index == frailIndex => DanmakuFlyconidSporeKind.Frail,
            Mode.Frail => DanmakuFlyconidSporeKind.White,
            _ => DanmakuFlyconidSporeKind.White,
        };

    private static float[] ScatterYs(Rect2 bounds, int count, Random rng)
    {
        var pad = DanmakuFlyconidSporeBullet.VisualSize.Y * 0.5f;
        var top = bounds.Position.Y + pad;
        var bottom = bounds.Position.Y + bounds.Size.Y - pad;
        var ys = new float[count];
        if (count <= 1)
        {
            ys[0] = (top + bottom) * 0.5f + RandSigned(rng, (bottom - top) * 0.18f);
            return ys;
        }

        var slot = (bottom - top) / count;
        var waveShift = RandSigned(rng, slot * 0.12f);
        var order = Enumerable.Range(0, count).ToArray();
        for (var i = count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        for (var i = 0; i < count; i++)
        {
            var center = top + (order[i] + 0.5f) * slot + waveShift;
            ys[i] = Mathf.Clamp(center + RandSigned(rng, slot * SlotJitter), top, bottom);
        }

        return ys;
    }

    private static float RandSigned(Random rng, float magnitude) =>
        ((float)rng.NextDouble() * 2f - 1f) * magnitude;

    private static float ResolveSpawnX(Node2D? visuals, Rect2 bounds)
    {
        var attach = visuals?.GetNodeOrNull<Node2D>("SporesAttach");
        if (attach != null && GodotObject.IsInstanceValid(attach))
        {
            var field = DanmakuCoordBridge.TryGlobalToBulletField(attach.GlobalPosition);
            if (field != null)
                return field.Value.X;
        }

        return bounds.Position.X + bounds.Size.X + 12f;
    }

    private static async Task SlideToArenaRightAsync(NCreature? creatureNode, Node2D? visuals, Rect2 bounds)
    {
        if (creatureNode == null || visuals == null
            || !GodotObject.IsInstanceValid(creatureNode)
            || !GodotObject.IsInstanceValid(visuals))
            return;

        var fieldPoint = new Vector2(
            bounds.Position.X + bounds.Size.X + OutsideMarginFieldPx,
            bounds.GetCenter().Y);
        var targetGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldPoint);
        if (targetGlobal == null)
            return;

        var visualHalfH = creatureNode.Visuals?.Bounds.Size.Y * 0.35f ?? 40f;
        var alignedGlobal = new Vector2(targetGlobal.Value.X, targetGlobal.Value.Y + visualHalfH);
        var targetLocal = creatureNode.GetGlobalTransformWithCanvas().AffineInverse() * alignedGlobal;
        await SlideVisualsToLocalAsync(visuals, targetLocal, SlideSeconds);
    }

    private static async Task SlideVisualsToLocalAsync(Node2D visuals, Vector2 targetLocal, float seconds)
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

    private static async Task WaitSecondsAsync(float seconds, DanmakuBulletField field, MonsterModel enemy)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!IsFieldActive(field) || enemy.Creature.IsDead)
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }

    private static bool IsFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
