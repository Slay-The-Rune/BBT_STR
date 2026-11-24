using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=11 difficulty=0</c>：大啃 / 践踏 — 灵魂留轨迹，甲虫沿逻辑轨迹追逐并碰伤。
/// </summary>
internal static class DanmakuShrinkerEaterPattern
{
    internal const float EaterSpeedPxPerSec = 310f;

    internal const float PatternDurationSeconds = 6f;

    private const float ChaseDelaySeconds = 0.4f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        var soul = arena?.LocalSoul;
        if (arena == null || soul == null || !soul.ParticipatesInDanmaku)
            return;

        var bounds = arena.BulletCoordinateBounds;
        var arenaCenter = bounds.GetCenter();
        var field = arena.BulletField;
        var recorder = new DanmakuSoulTrailRecorder();
        var eater = DanmakuShrinkerEaterProp.Create();

        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        arena.Interior.AddChildSafely(eater.Node);
        eater.PlaceAtArenaCenter(bounds);
        recorder.Begin(soul, arena.Interior, arenaCenter);
        field.RegisterGrazeTarget(eater.GrazeTarget);
        var hitBullet = field.SpawnAt(
            DanmakuShrinkerEaterBullet.Create(eater.Node.Position, eater.GetHitbox().Size, damagePerBullet),
            enemy, "shrinker.eater.body", 0);

        if (soul.BoundPlayerNetId is not ulong netId)
        {
            field.UnregisterGrazeTarget(eater.GrazeTarget);
            field.EndSimulation();
            eater.Dispose();
            recorder.Clear();
            return;
        }

        DanmakuInvulnerability.GrantAtPatternStart(netId);

        var creature = TryGetCreature(netId);
        if (creature == null || creature.IsDead)
        {
            field.UnregisterGrazeTarget(eater.GrazeTarget);
            field.EndSimulation();
            eater.Dispose();
            recorder.Clear();
            return;
        }

        var beetleDistance = 0f;
        var patternElapsed = 0f;

        try
        {
            while (patternElapsed < PatternDurationSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();

                if (!IsArenaActive(arena) || creature.IsDead)
                    break;

                var dt = await DanmakuFrameWait.NextClampedDeltaAsync();

                recorder.Tick(soul, arena.Interior);

                if (patternElapsed >= ChaseDelaySeconds)
                    beetleDistance += EaterSpeedPxPerSec * dt;

                var beetlePath = recorder.BuildBeetlePath(arenaCenter);
                var eaterCenter = DanmakuPolylinePath.Sample(beetlePath, beetleDistance);
                var tangent = patternElapsed >= ChaseDelaySeconds
                    ? DanmakuPolylinePath.SampleTangent(beetlePath, beetleDistance)
                    : DanmakuPolylinePath.SampleTangent(beetlePath, 0f);
                eater.SetPose(eaterCenter, tangent);
                if (hitBullet != null)
                    hitBullet.Position = eater.Node.Position;
                recorder.ConsumeVisualsPassed(beetleDistance);

                patternElapsed += dt;
            }
        }
        finally
        {
            field.UnregisterGrazeTarget(eater.GrazeTarget);
            if (IsBulletFieldActive(field))
                field.EndSimulation();
            eater.Dispose();
            recorder.Clear();
        }
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }

    private static Creature? TryGetCreature(ulong playerNetId)
    {
        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        return combatState?.Players.FirstOrDefault(p => p.NetId == playerNetId)?.Creature;
    }

    private static bool IsArenaActive(DanmakuArena arena)
    {
        if (DanmakuArenaHost.Arena != arena)
            return false;

        return GodotObject.IsInstanceValid(arena.Node) && arena.Node.IsInsideTree();
    }
}
