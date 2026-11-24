using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat;

/// <summary>雾菇指定回合。每只怪物单独计数，强化计数不参与档位选择。</summary>
internal static class DanmakuFogmogSchedule
{
    private sealed class Progress
    {
        internal int Turn;
        internal bool FogCueLight;
    }

    // 状态随怪物实例回收；新战斗（含再战）不会继承上一场的回合。
    private static readonly ConditionalWeakTable<Fogmog, Progress> ProgressByMonster = new();

    internal static (int Id, int Difficulty) TakeNext(Fogmog fogmog)
    {
        var turn = ProgressByMonster.GetValue(fogmog, static _ => new Progress()).Turn++;
        return SlotForTurn(turn, turn >= 8 ? fogmog.Rng.NextInt(0, 4) : 0);
    }

    /// <summary>28 号浓雾回合受击过多后，本场此后的浓雾回合都给方向提示附带绿光。</summary>
    internal static bool HasFogCueLight(Fogmog fogmog) =>
        ProgressByMonster.GetValue(fogmog, static _ => new Progress()).FogCueLight;

    internal static void EnableFogCueLight(Fogmog fogmog) =>
        ProgressByMonster.GetValue(fogmog, static _ => new Progress()).FogCueLight = true;

    internal static (int Id, int Difficulty) SlotForTurn(int turn, int lateChoice)
    {
        if (turn < 0)
            throw new ArgumentOutOfRangeException(nameof(turn));
        if (lateChoice is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(lateChoice));

        return turn < 8
            ? (turn < 4 ? 27 : 28, turn % 4)
            : (lateChoice < 2 ? 27 : 28, 2 + lateChoice % 2);
    }
}
