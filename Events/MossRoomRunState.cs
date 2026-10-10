using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using STS2RitsuLib;
using STS2RitsuLib.RunData;

namespace BBT_STR.Events;

internal static class MossRoomRunState
{
    internal const string DataKey = "moss_room";

    private static RunSavedData<MossRoomRunDataDto>? _data;
    private static ModelId? _mossRoomEventId;
    private static ModelId? _eggTreeEventId;

    internal static void Register()
    {
        _data = RunSavedDataStore.For(MainFile.ModId)
            .Register<MossRoomRunDataDto>(DataKey, () => new MossRoomRunDataDto());

        RitsuLibFramework.SubscribeLifecycle<RunSavingEvent>(OnRunSaving, replayCurrentState: false);
    }

    internal static bool ShouldShowEggTree(IRunState runState) =>
        runState is RunState state && Get(state).EggTreeUnlocked;

    internal static bool IsEggTreePianoBgmLocked(RunState state) =>
        Get(state).EggTreePianoBgmLocked;

    internal static int GetEggTreeBgmRollIndex(RunState state) =>
        Get(state).EggTreeBgmRollIndex;

    internal static void LockEggTreePianoBgm(RunState state) =>
        _data!.Modify(state, dto => dto.EggTreePianoBgmLocked = true);

    internal static void SetAwaitingChoice(RunState state, bool awaiting) =>
        _data!.Modify(state, dto => dto.AwaitingChoice = awaiting);

    internal static void ClearAwaitingChoice(RunState state) =>
        SetAwaitingChoice(state, awaiting: false);

    /// <summary>
    /// 保存并退出前异步写跑局存档（须在主线程 await，不可在 CleanUp 中同步阻塞）。
    /// </summary>
    internal static async Task TrySaveMossRoomBeforeQuitAsync()
    {
        var runManager = RunManager.Instance;
        if (!runManager.ShouldSave)
            return;

        var state = runManager.DebugOnlyGetState();
        if (state is null || !IsAwaitingMossRoomChoice(runManager, state))
            return;

        if (state.CurrentRoom is not EventRoom eventRoom)
            return;

        try
        {
            await SaveManager.Instance.SaveRun(eventRoom);
        }
        catch (System.Exception ex)
        {
            MainFile.Logger.Error($"Moss room save-and-quit persistence failed: {ex}");
        }
    }

    private static MossRoomRunDataDto Get(RunState state) => _data!.Get(state);

    private static ModelId MossRoomEventId =>
        _mossRoomEventId ??= ModelDb.GetId<MossRoom>();

    private static ModelId EggTreeEventId =>
        _eggTreeEventId ??= ModelDb.GetId<MossEggTree>();

    private static void OnRunSaving(RunSavingEvent _)
    {
        var runManager = RunManager.Instance;
        var state = runManager.DebugOnlyGetState();
        if (state is null)
            return;

        if (IsAwaitingMossRoomChoice(runManager, state))
            _data!.Modify(state, dto => dto.EggTreeUnlocked = true);

        // 未锁定钢琴曲时，在蛋树中保存（含保存退出）递增代数，加载后全体玩家用同一新种子重 roll。
        if (IsInEggTreeEvent(runManager, state) && !Get(state).EggTreePianoBgmLocked)
            _data!.Modify(state, dto => dto.EggTreeBgmRollIndex++);
    }

    private static bool IsAwaitingMossRoomChoice(RunManager runManager, RunState state)
    {
        if (state.CurrentRoom is not EventRoom { CanonicalEvent.Id: var eventId })
            return false;

        if (eventId != MossRoomEventId)
            return false;

        var localEvent = runManager.EventSynchronizer.GetLocalEvent();
        if (localEvent.Id != MossRoomEventId || localEvent.IsFinished)
            return false;

        return Get(state).AwaitingChoice;
    }

    private static bool IsInEggTreeEvent(RunManager runManager, RunState state)
    {
        if (state.CurrentRoom is not EventRoom { CanonicalEvent.Id: var eventId })
            return false;

        if (eventId != EggTreeEventId)
            return false;

        var localEvent = runManager.EventSynchronizer.GetLocalEvent();
        return localEvent.Id == EggTreeEventId && !localEvent.IsFinished;
    }
}
