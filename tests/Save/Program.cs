using System.Reflection;
using BBT_STR.Events;
using BBT_STR.Patches;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

var run = RunManager.Instance;
var saves = SaveManager.Instance;
var modal = NModalContainer.Instance;
var capstone = NCapstoneContainer.Instance;
var screen = ActiveScreenContext.Instance;
var prefix = typeof(MossRoomSaveAndQuitPatch).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!;
var assertions = 0;
RunProgressScenarios.Run(Check);

Check(Press(new()), "outside a run delegates to base");
var (state, menu) = Start();
var room = (EventRoom)state.CurrentRoom!;
state.CurrentRoom = new EventRoom(ModelDb.Event<object>());
Check(Press(menu), "other events delegate to base");
state.CurrentRoom = room;
run.NetService.Type = NetGameType.Client;
Check(Press(menu), "client delegates to base");
MossRoomRunState.OnRunSaving();
Check(!MossRoomRunState.ShouldShowEggTree(state), "client cannot publish a save unlock");
run.NetService.Type = NetGameType.Singleplayer;
run.ShouldSave = false;
Check(Press(menu), "unsavable run delegates to base");
MossRoomRunState.OnRunSaving();
Check(!MossRoomRunState.ShouldShowEggTree(state), "disabled saves do not mutate run data");
run.ShouldSave = true;
run.EventSynchronizer.Events[0].IsFinished = true;
Check(Press(menu), "finished event delegates to base");
run.EventSynchronizer.Events.Clear();
Check(Press(menu), "event startup delegates to base");
room.CanonicalEvent.IsFinished = false;
run.EventSynchronizer.Events.Add(room.CanonicalEvent);

saves.SuppressWrite = true;
Check(!Press(menu), "intercepts waiting Moss event");
await TaskHelper.LastTask;
Check(menu.CloseCount == 0 && modal.OpenModal != null, "no write confirmation stays in menu and reports failure");
Check(modal.OpenModal?.Title == "保存失败", "Chinese failure text comes from DLL without PCK");
Check(saves.SubscriberCount == 0, "no-write path releases callback");
foreach (var (language, title) in new[]
         {
             ("jpn", "セーブできませんでした"),
             ("zht", "儲存失敗"),
             ("fra", "Could not save the run"),
         })
{
    LocManager.Instance.Language = language;
    modal.OpenModal = null;
    Check(!Press(menu), $"intercepts the Moss event in {language}");
    await TaskHelper.LastTask;
    Check(modal.OpenModal?.Title == title, $"shows the embedded failure text in {language}");
}
saves.SuppressWrite = false;

var failingWrite = new TaskCompletionSource();
LocManager.Instance.Language = "eng";
saves.Write = () => failingWrite.Task;
modal.OpenModal = null;
var startCount = saves.WriteCalls;
Check(!Press(menu), "intercepts retry");
Check(saves.LastSerializedEggTree, "save serializes the unlock flag");
Check(!Press(menu) && saves.WriteCalls == startCount + 1, "duplicate click does not repeat save");
Check(menu.CloseCount == 0, "exit waits for write");
failingWrite.SetException(new IOException("simulated write failure"));
await TaskHelper.LastTask;
Check(menu.CloseCount == 0 && modal.OpenModal != null, "swallowed I/O exception prevents exit");
Check(modal.OpenModal?.Title == "Could not save the run", "English failure text comes from DLL without PCK");
Check(!MossRoomRunState.ShouldShowEggTree(state), "failed save restores prior unlock state");
Check(saves.SubscriberCount == 0, "failed save releases callback");
modal.OpenModal = null;
saves.Write = () => Task.CompletedTask;
Check(!Press(menu), "retry is enabled after failed save");
await TaskHelper.LastTask;
Check(menu.CloseCount == 1 && modal.OpenModal == null, "confirmation triggers one close");
Check(MossRoomRunState.ShouldShowEggTree(state), "success keeps unlock");
Check(saves.SubscriberCount == 0, "success releases callback");

(state, menu) = Start();
MossRoomRunState.OnRunSaving();
saves.Write = () => Task.FromException(new IOException());
Press(menu);
await TaskHelper.LastTask;
Check(MossRoomRunState.ShouldShowEggTree(state), "failed write keeps preexisting unlock");

(state, menu) = Start(NetGameType.Host);
var previous = new TaskCompletionSource();
saves.CurrentRunSaveTask = previous.Task;
startCount = saves.WriteCalls;
Press(menu);
Check(saves.SubscriberCount == 0 && saves.WriteCalls == startCount, "prior write is awaited before listening");
saves.ConfirmPreviousWrite();
saves.CurrentRunSaveTask = null;
previous.SetResult();
await TaskHelper.LastTask;
Check(saves.WriteCalls == startCount + 1 && menu.CloseCount == 0 && modal.OpenModal != null,
    "previous confirmation cannot approve failed host write");

(state, menu) = Start(NetGameType.Host);
var current = new TaskCompletionSource();
saves.Write = () => current.Task;
Press(menu);
screen.Current = null;
capstone.CurrentCapstoneScreen = null;
current.SetResult();
await TaskHelper.LastTask;
Check(menu.CloseCount == 0 && modal.OpenModal == null, "leaving the pause menu prevents a late exit");

(state, menu) = Start();
current = new TaskCompletionSource();
saves.Write = () => current.Task;
Press(menu);
((NCapstoneSubmenuStack)capstone.CurrentCapstoneScreen!).Stack.Push(new object());
current.SetResult();
await TaskHelper.LastTask;
Check(menu.CloseCount == 0 && modal.OpenModal == null, "opening a submenu prevents a late exit");

(state, menu) = Start();
current = new TaskCompletionSource();
saves.Write = () => current.Task;
Press(menu);
run.CurrentState = new();
current.SetResult();
await TaskHelper.LastTask;
Check(menu.CloseCount == 0 && modal.OpenModal == null, "replacing the run prevents a late exit");
(state, menu) = Start();
var tree = ModelDb.Event<MossEggTree>();
state.CurrentRoom = new EventRoom(tree);
run.EventSynchronizer.Events.Clear();
run.EventSynchronizer.Events.Add(tree);
var rollback = MossRoomRunState.OnRunSaving();
Check(MossRoomRunState.GetEggTreeBgmRollIndex(state) == 1, "advance music exactly once before serialization");
rollback!();
Check(MossRoomRunState.GetEggTreeBgmRollIndex(state) == 0, "failed writes restore the music index");
MossRoomRunState.LockEggTreePianoBgm(state);
Check(MossRoomRunState.OnRunSaving() == null && MossRoomRunState.GetEggTreeBgmRollIndex(state) == 0,
    "locked piano survives saves without another roll");
Console.WriteLine($"Moss save probe passed {assertions} assertions.");

(RunState, NPauseMenu) Start(NetGameType netType = NetGameType.Singleplayer)
{
    var ev = ModelDb.Event<MossRoom>();
    var state = new RunState { CurrentRoom = new EventRoom(ev) };
    run.CurrentState = state;
    run.NetService.Type = netType;
    run.EventSynchronizer.Events.Clear();
    run.EventSynchronizer.Events.Add(ev);
    MossRoomRunState.SetAwaitingChoice(state, awaiting: true);
    modal.OpenModal = null;
    var menu = new NPauseMenu();
    var stack = new NCapstoneSubmenuStack();
    stack.Stack.Push(menu);
    capstone.CurrentCapstoneScreen = stack;
    screen.Current = stack;
    return (state, menu);
}

bool Press(NPauseMenu menu) => (bool)prefix.Invoke(null, [menu])!;

void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
    assertions++;
}
