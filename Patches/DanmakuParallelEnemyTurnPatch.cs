using System.Reflection;
using System.Reflection.Emit;
using BBT_STR.Combat;
using BBT_STR.Compatibility;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Patches;

/// <summary>只替换原版状态机的敌人快照、出招和校验收尾三个位置。</summary>
[HarmonyPatch]
internal static class DanmakuParallelEnemyTurnPatch
{
    private static readonly MethodInfo Snapshot = AccessTools.Method(typeof(Enumerable), nameof(Enumerable.ToList),
        generics: [typeof(Creature)]);
    private static readonly MethodInfo TakeTurn = AccessTools.Method(typeof(Creature), nameof(Creature.TakeTurn), []);
    private static readonly MethodInfo RunManagerGetter = AccessTools.PropertyGetter(typeof(RunManager), nameof(RunManager.Instance));
    private static readonly MethodInfo TrackerGetter = AccessTools.PropertyGetter(typeof(RunManager), nameof(RunManager.ChecksumTracker));
    private static readonly MethodInfo Checksum = AccessTools.Method(typeof(ChecksumTracker), nameof(ChecksumTracker.GenerateChecksum),
        [typeof(string), typeof(GameAction)]);

    internal static bool Supported { get; } = EnemyTurnApi.Current is { } api
        && FindSites(PatchProcessor.GetOriginalInstructions(api.MoveNext), api) != null;

    private static bool Prepare() => Supported;
    private static MethodBase TargetMethod() => EnemyTurnApi.Current!.MoveNext;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var api = EnemyTurnApi.Current!;
        if (FindSites(code, api) is not { } sites)
        {
            MainFile.Logger.Warn("敌人回合的补丁位置已变化，已保留原版流程。");
            return code;
        }

        // 保留原版 EndEnemyTurn 的 await 槽，把校验移入同一个异步收尾。
        for (var index = sites.ChecksumStart; index < sites.ChecksumStart + 6; index++)
        {
            code[index].opcode = OpCodes.Nop;
            code[index].operand = null;
        }
        ReplaceCall(code[sites.End], nameof(DanmakuParallelEnemyTurn.FinishAsync));

        AddTurnArgument(code, sites.TakeTurn, api.Turn, nameof(DanmakuParallelEnemyTurn.TakeTurnAsync));
        AddTurnArgument(code, sites.Snapshot, api.Turn, nameof(DanmakuParallelEnemyTurn.Snapshot));
        return code;
    }

    private static TurnSites? FindSites(List<CodeInstruction> code, EnemyTurnApi api)
    {
        var snapshot = FindUniqueCall(code, Snapshot);
        var move = FindUniqueCall(code, TakeTurn);
        var checksum = FindUniqueCall(code, Checksum);
        var end = FindUniqueCall(code, api.End);
        if (snapshot < 0 || move <= snapshot || checksum < 4 || checksum - 4 <= move
            || end != checksum + 5 || end + 1 >= code.Count || code[end + 1].operand is not MethodInfo awaiter
            || awaiter.DeclaringType != typeof(Task) || awaiter.Name != nameof(Task.GetAwaiter)
            || !code[checksum - 4].Calls(RunManagerGetter) || !code[checksum - 3].Calls(TrackerGetter)
            || !Equals(code[checksum - 2].operand, DanmakuParallelEnemyTurn.ChecksumContext)
            || code[checksum - 1].opcode != OpCodes.Ldnull || code[checksum + 1].opcode != OpCodes.Pop
            || code[end - 2].opcode != OpCodes.Ldarg_0 || !Equals(code[end - 1].operand, api.Turn)
            || code.Skip(checksum - 3).Take(5).Any(instruction => instruction.labels.Count != 0 || instruction.blocks.Count != 0))
            return null;

        return new(snapshot, move, checksum - 4, end);
    }

    private static int FindUniqueCall(List<CodeInstruction> code, MethodInfo method)
    {
        var index = code.FindIndex(instruction => instruction.Calls(method));
        return index >= 0 && code.FindLastIndex(instruction => instruction.Calls(method)) == index ? index : -1;
    }

    private static void AddTurnArgument(List<CodeInstruction> code, int index, FieldInfo turn, string name)
    {
        var call = code[index];
        var load = new CodeInstruction(OpCodes.Ldarg_0);
        load.labels.AddRange(call.labels);
        load.blocks.AddRange(call.blocks);
        call.labels.Clear();
        call.blocks.Clear();
        ReplaceCall(call, name);
        code.InsertRange(index, [load, new CodeInstruction(OpCodes.Ldfld, turn)]);
    }

    private static void ReplaceCall(CodeInstruction call, string name)
    {
        call.opcode = OpCodes.Call;
        call.operand = AccessTools.Method(typeof(DanmakuParallelEnemyTurn), name);
    }

    private sealed record TurnSites(int Snapshot, int TakeTurn, int ChecksumStart, int End);
}
