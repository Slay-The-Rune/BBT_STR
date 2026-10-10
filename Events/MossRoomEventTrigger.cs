using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace BBT_STR.Events;

/// <summary>
/// 第一层第 4 个问号房间时强制触发苔藓事件。
/// </summary>
internal static class MossRoomEventTrigger
{
    private const int TargetUnknownEncounter = 4;

    internal static bool ShouldForceMossEvent(IRunState runState)
    {
        if (runState is not RunState state)
            return false;

        if (state.CurrentActIndex != 0)
            return false;

        if (state.VisitedEventIds.Contains(ModelDb.GetId<MossRoom>()))
            return false;

        return CountUnknownsInAct(state, actIndex: 0) == TargetUnknownEncounter - 1;
    }

    internal static EventModel ResolveForcedEvent(IRunState runState) =>
        MossRoomRunState.ShouldShowEggTree(runState)
            ? ModelDb.Event<MossEggTree>()
            : ModelDb.Event<MossRoom>();

    private static int CountUnknownsInAct(RunState runState, int actIndex)
    {
        if (actIndex >= runState.MapPointHistory.Count)
            return 0;

        return runState.MapPointHistory[actIndex]
            .Count(entry => entry.MapPointType == MapPointType.Unknown);
    }
}
