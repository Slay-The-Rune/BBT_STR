using System.Reflection;
using System.Runtime.CompilerServices;
using BBT_STR.Combat;
using BBT_STR.Combat.Patterns;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Patches;

[HarmonyPatch(typeof(DevotedSculptor), "SavageMove")]
internal static class DevotedSculptorPatch
{
    private static readonly PropertyInfo? Damage = AccessTools.DeclaredProperty(typeof(DevotedSculptor), "SavageDamage");
    internal static readonly bool Supported = Damage is { CanRead: true, PropertyType: var type } && type == typeof(int) &&
        AccessTools.DeclaredMethod(typeof(DevotedSculptor), "SavageMove", [typeof(IReadOnlyList<Creature>)])?.ReturnType == typeof(Task);
    private static bool Prepare() => Supported;

    private sealed class Lesson
    {
        internal int Completed;
        internal int PreviousDesign = -1;
        internal SculptureStage? Current;
    }
    private static readonly ConditionalWeakTable<MonsterMoveStateMachine, Lesson> Lessons = new();
    internal static SculptureStage? Active(DevotedSculptor sculptor) =>
        sculptor.MoveStateMachine is { } machine && Lessons.TryGetValue(machine, out var lesson) ? lesson.Current : null;

    // Leave the opening incantation, its RitualPower and the attack intent untouched.
    private static bool Prefix(DevotedSculptor __instance, ref Task __result)
    {
        if (__instance is not { CombatState.Encounter: DevotedSculptorWeak, MoveStateMachine: { } machine,
                NextMove: { Id: "SAVAGE_MOVE", Intents: [SingleAttackIntent] } } ||
            !DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(__instance) || Damage!.GetValue(__instance) is not int damage)
            return true;
        __result = Run(__instance, Lessons.GetOrCreateValue(machine), damage);
        return false;
    }

    private static async Task Run(DevotedSculptor sculptor, Lesson lesson, int damage)
    {
        using var stage = new SculptureStage(sculptor, lesson.Completed == 0, lesson.PreviousDesign);
        lesson.Current = stage;
        try
        {
            await DanmakuPhase.RunAsync(() =>
            {
                int tier = SculptureRules.Tier(lesson.Completed);
                if (DanmakuDebugOverride.TryPeekConsumed(out var pattern, out var forced) && pattern == SculptureRules.PatternId)
                {
                    DanmakuDebugOverride.TryTakeConsumed(out _, out _);
                    tier = forced;
                }
                return DanmakuPatternResolver.ResolveRunner(SculptureRules.PatternId, tier)(sculptor, damage);
            }, stage.Opening());
            if (stage.Completed)
            {
                lesson.Completed++;
                lesson.PreviousDesign = stage.Design;
            }
        }
        finally { lesson.Current = null; }
    }
}
