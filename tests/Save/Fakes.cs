using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

namespace Godot
{
    public class GodotObject
    {
        public bool Valid { get; set; } = true;
        public static bool IsInstanceValid(GodotObject? node) => node?.Valid == true;
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch(Type type, string method) : Attribute
    {
        public HarmonyPatch() : this(typeof(object), "") { }
        public Type Target { get; } = type;
        public string Method { get; } = method;
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string method) =>
            type.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!;
    }
}

namespace MegaCrit.Sts2.Core.Helpers
{
    public static class TaskHelper
    {
        public static Task LastTask { get; private set; } = Task.CompletedTask;
        public static void RunSafely(Task task) => LastTask = task;
    }
}

namespace MegaCrit.Sts2.Core.Hooks
{
    public class Hook { public void ModifyNextEvent() { } }
}

namespace MegaCrit.Sts2.Core.Odds
{
    public class UnknownMapPointOdds { public void Roll() { } }
}

namespace MegaCrit.Sts2.Core.Models
{
    public sealed record ModelId(string Entry);
    public class EventModel(ModelId id)
    {
        public ModelId Id { get; } = id;
        public bool IsFinished { get; set; }
    }
    public static class ModelDb
    {
        public static ModelId GetId<T>() => new(typeof(T).Name);
        public static EventModel Event<T>() => new(GetId<T>());
    }
}

namespace MegaCrit.Sts2.Core.Rooms
{
    public enum RoomType { Event }
    public class AbstractRoom { }
    public class EventRoom(EventModel model) : AbstractRoom
    {
        public EventModel CanonicalEvent { get; } = model;
    }
}

namespace MegaCrit.Sts2.Core.Runs
{
    public interface IRunState { }
    public class RunState : IRunState
    {
        public AbstractRoom? CurrentRoom { get; set; }
    }
    public class RunManager
    {
        public static RunManager Instance { get; } = new();
        public RunState? CurrentState { get; set; }
        public bool ShouldSave { get; set; } = true;
        public NetService NetService { get; } = new();
        public EventSynchronizer EventSynchronizer { get; } = new();
        public RunState? DebugOnlyGetState() => CurrentState;
    }
}

namespace MegaCrit.Sts2.Core.Multiplayer.Game
{
    public enum NetGameType { Singleplayer, Host, Client }
    public class NetService { public NetGameType Type { get; set; } }
    public class EventSynchronizer
    {
        public List<EventModel> Events { get; } = [];
        public EventModel GetLocalEvent() => Events[0];
        public void BeginEvent() { }
    }
}

namespace MegaCrit.Sts2.Core.Localization
{
    public sealed class LocManager
    {
        public static LocManager Instance { get; } = new();
        public string Language { get; set; } = "zhs";
    }
}

namespace MegaCrit.Sts2.Core.Nodes.CommonUi
{
    public class NErrorPopup
    {
        public string Title { get; private init; } = "";
        public static NErrorPopup Create(string title, string body, bool showReportBugButton) => new() { Title = title };
    }
    public class NModalContainer
    {
        public static NModalContainer Instance { get; } = new();
        public NErrorPopup? OpenModal { get; set; }
        public void Add(NErrorPopup popup) => OpenModal = popup;
    }
}

namespace MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu
{
    public class NPauseMenu : Godot.GodotObject
    {
        public int CloseCount { get; private set; }
        private void OnSaveAndQuitButtonPressed(GodotExtensions.NButton button) { }
        private Task CloseToMenu()
        {
            CloseCount++;
            return Task.CompletedTask;
        }
    }
}

namespace MegaCrit.Sts2.Core.Nodes.GodotExtensions
{
    public class NButton;
}

namespace MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext
{
    public class ActiveScreenContext
    {
        public static ActiveScreenContext Instance { get; } = new();
        public object? Current { get; set; }
        public bool IsCurrent(object context) => ReferenceEquals(context, Current);
    }
}

namespace MegaCrit.Sts2.Core.Nodes.Screens
{
    public class NCapstoneSubmenuStack
    {
        public Stack<object> Stack { get; } = new();
    }
}

namespace MegaCrit.Sts2.Core.Nodes.Screens.Capstones
{
    public class NCapstoneContainer
    {
        public static NCapstoneContainer Instance { get; } = new();
        public object? CurrentCapstoneScreen { get; set; }
    }
}

namespace MegaCrit.Sts2.Core.Saves
{
    public class SaveManager
    {
        public static SaveManager Instance { get; } = new();
        private Action? _saved;
        public event Action? Saved { add => _saved += value; remove => _saved -= value; }
        public int SubscriberCount => _saved?.GetInvocationList().Length ?? 0;
        public Task? CurrentRunSaveTask { get; set; }
        public Func<Task> Write { get; set; } = () => Task.CompletedTask;
        public bool SuppressWrite { get; set; }
        public int WriteCalls { get; private set; }
        public bool LastSerializedEggTree { get; private set; }
        public async Task SaveRun(EventRoom room)
        {
            if (CurrentRunSaveTask != null)
                await CurrentRunSaveTask;
            if (SuppressWrite)
                return;
            try
            {
                CurrentRunSaveTask = WriteRun();
                await CurrentRunSaveTask;
            }
            catch (IOException) { }
            finally
            {
                CurrentRunSaveTask = null;
            }
        }
        public void ConfirmPreviousWrite() => _saved?.Invoke();
        private async Task WriteRun()
        {
            STS2RitsuLib.RitsuLibFramework.NotifySave();
            LastSerializedEggTree = BBT_STR.Events.MossRoomRunState.ShouldShowEggTree(RunManager.Instance.CurrentState!);
            WriteCalls++;
            await Write();
            _saved?.Invoke();
        }
    }
}

namespace STS2RitsuLib
{
    public class RunSavingEvent { }
    public static class RitsuLibFramework
    {
        private static Action? _notify;
        public static void SubscribeLifecycle<T>(Action<T> listener, bool replayCurrentState) where T : new() =>
            _notify = () => listener(new T());
        public static void NotifySave() => _notify?.Invoke();
    }
}

namespace STS2RitsuLib.RunData
{
    public class RunSavedDataStore
    {
        public static RunSavedDataStore For(string id) => new();
        public RunSavedData<T> Register<T>(string key, Func<T> factory) => new(factory);
    }
    public class RunSavedData<T>(Func<T> factory)
    {
        private readonly Dictionary<RunState, T> _data = [];
        public T Get(RunState state)
        {
            if (!_data.TryGetValue(state, out var value))
                _data[state] = value = factory();
            return value;
        }
        public void Modify(RunState state, Action<T> set) => set(Get(state));
    }
}

namespace BBT_STR
{
    public static class MainFile
    {
        public const string ModId = "BBT_STR";
        public static Log Logger { get; } = new();
        public class Log
        {
            public void Warn(string message) { }
            public void Error(string message) { }
        }
    }
}

namespace BBT_STR.Events
{
    public class MossRoom { }
    public class MossEggTree { }
    public static class MossRoomEventTrigger
    {
        public static bool ShouldForceMossEvent(IRunState state) => false;
        public static EventModel ResolveForcedEvent(IRunState state) => throw new NotSupportedException();
    }
}
