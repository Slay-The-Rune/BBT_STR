using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace HarmonyLib {
    public static class AccessTools {
        public static MethodInfo? DeclaredMethod(Type type, string name) => type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        public static MethodInfo? PropertyGetter(Type type, string name) => type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);
    }
}
namespace MegaCrit.Sts2.Core.Combat {
    public interface ICombatState { int RoundNumber { get; } List<Creature> Enemies { get; } List<Player> Players { get; } bool ContainsCreature(Creature creature); }
    public sealed class State : ICombatState {
        public int RoundNumber { get; set; } = 1;
        public List<Creature> Enemies { get; } = [];
        public List<Player> Players { get; } = [];
        public bool ContainsCreature(Creature creature) => Enemies.Contains(creature);
    }
    public sealed record CombatTurnState(ICombatState State, CancellationToken Ct);
    public sealed class CombatManager {
        public static CombatManager Instance { get; } = new();
        public ICombatState? State { get; set; }
        public bool IsInProgress { get; set; }
        public int EndedTurns { get; private set; }
        public Action? CheckWin { get; set; }
        public event Action<ICombatState>? CombatSetUp;
        public event Action<Rooms.CombatRoom>? CombatEnded;
        public ICombatState? DebugOnlyGetState() => State;
        public Task WaitForUnpause() => Task.CompletedTask;
        public Task CheckWinCondition() { CheckWin?.Invoke(); return Task.CompletedTask; }
        public Task RunEnemyTurnAsync(CancellationToken cancellation = default, Func<Task>? action = null) =>
            ExecuteEnemyTurn(new(State!, cancellation), action);
        private async Task ExecuteEnemyTurn(CombatTurnState turnState, Func<Task>? action)
        {
            turnState.Ct.ThrowIfCancellationRequested();
            if (action != null)
                await action();
            turnState.Ct.ThrowIfCancellationRequested();
            foreach (var enemy in BBT_STR.Combat.DanmakuParallelEnemyTurn.Snapshot(turnState.State.Enemies, turnState))
            {
                if (!turnState.State.ContainsCreature(enemy))
                    continue;
                await BBT_STR.Combat.DanmakuParallelEnemyTurn.TakeTurnAsync(enemy, turnState);
                turnState.Ct.ThrowIfCancellationRequested();
                await WaitForUnpause();
                await CheckWinCondition();
                if (!IsInProgress || !ReferenceEquals(turnState.State, State))
                    return;
            }
            await BBT_STR.Combat.DanmakuParallelEnemyTurn.FinishAsync(this, turnState);
        }
        private Task EndEnemyTurn(CombatTurnState turnState) { EndedTurns++; return Task.CompletedTask; }
        public void StartCombat(ICombatState state)
        {
            State = state;
            IsInProgress = true;
            CombatSetUp?.Invoke(state);
        }
        public void EndCombat()
        {
            IsInProgress = false;
            CombatEnded?.Invoke(new(State));
        }
    }
}
namespace MegaCrit.Sts2.Core.Helpers {
    internal static class TaskHelper { internal static Task RunSafely(Task work) => work; }
}
namespace MegaCrit.Sts2.Core.Entities.Creatures {
    public sealed class Creature {
        public uint? CombatId;
        public ICombatState? CombatState;
        public Player? Player;
        public object? Monster;
        public bool IsDead;
        public bool IsAlive => !IsDead;
        public Func<Task> Turn = () => Task.CompletedTask;
        public Task TakeTurn() => Turn();
    }
}
namespace MegaCrit.Sts2.Core.Entities.Players {
    public sealed record Player(ulong NetId, Creature Creature) {
        internal BBT_STR.Relics.CdBagel? Bagel { get; set; }
        public T? GetRelic<T>() where T : class => Bagel as T;
    }
}
namespace MegaCrit.Sts2.Core.Context {
    internal static partial class LocalContext {
        internal static bool IsMe(Player player) => player.NetId == RunManager.Instance?.NetService.NetId;
    }
}
namespace MegaCrit.Sts2.Core.Rooms { public sealed record CombatRoom(ICombatState? CombatState); }
namespace MegaCrit.Sts2.Core.Nodes.Rooms {
    public sealed partial class NCombatRoom {
        public static NCombatRoom? Instance { get; set; }
        public NCreature? GetCreatureNode(Creature creature) => null;
    }
    public sealed class NCreature : Godot.Control { public MegaCrit.Sts2.Core.Nodes.Visuals Visuals { get; } = new(); public Task PerformIntent() => Task.CompletedTask; }
}
namespace MegaCrit.Sts2.Core.Models.Monsters { public sealed class ShrinkerBeetle; }
namespace MegaCrit.Sts2.Core.Multiplayer.Game {
    public enum NetGameType { Host, Client, Singleplayer }
    public static class Extensions { public static bool IsMultiplayer(this NetGameType type) => type != NetGameType.Singleplayer; }
    public interface INetGameService {
        NetGameType Type { get; } ulong NetId { get; } bool IsConnected { get; }
        void RegisterMessageHandler<T>(Action<T, ulong> handler);
        void UnregisterMessageHandler<T>(Action<T, ulong> handler);
        void SendMessage<T>(T message) where T : INetMessage;
    }
    public interface INetClientGameService : INetGameService { Peer? NetClient { get; } }
    public sealed record Peer(ulong HostNetId);
    public class FakeNetwork(NetGameType type, ulong id) : INetGameService {
        private readonly Dictionary<Type, Delegate> _handlers = [];
        public NetGameType Type => type;
        public ulong NetId => id;
        public bool IsConnected => true;
        public List<INetMessage> Sent { get; } = [];
        public void RegisterMessageHandler<T>(Action<T, ulong> handler) => _handlers.Add(typeof(T), handler);
        public void UnregisterMessageHandler<T>(Action<T, ulong> handler) => _handlers.Remove(typeof(T));
        public void SendMessage<T>(T message) where T : INetMessage => Sent.Add(message);
        public void Receive<T>(T message, ulong sender) { if (_handlers.TryGetValue(typeof(T), out var handler)) ((Action<T, ulong>)handler)(message, sender); }
    }
    public sealed class Client() : FakeNetwork(NetGameType.Client, 20), INetClientGameService { public Peer? NetClient => new(10); }
}
namespace MegaCrit.Sts2.Core.Runs {
    public readonly record struct RunLocation(int Id);
    public sealed record RunState(RunLocation RunLocation) { public List<Player> Players { get; } = []; }
    public sealed class FakeRunLobby(params ulong[] players)
    {
        public HashSet<ulong> PlayerIds { get; } = [.. players];
        public event Action<ulong>? RemotePlayerDisconnected;
        public bool Listening => RemotePlayerDisconnected != null;
        public void Drop(ulong id)
        {
            PlayerIds.Remove(id);
            RemotePlayerDisconnected?.Invoke(id);
        }
    }
    public sealed class RunManager(INetGameService service, RunLocation location) {
        public FakeRunLobby? RunLobby { get; set; }
        private readonly RunState _state = new(location);
        public static RunManager? Instance { get; set; }
        public INetGameService NetService => service;
        public bool IsPaused { get; set; }
        public FakeChecksums ChecksumTracker { get; } = new();
        public RunState DebugOnlyGetState() => _state;
    }
    public sealed class FakeChecksums { public Action? OnChecksum; public int Count; public void GenerateChecksum(string name, object? data) { Count++; OnChecksum?.Invoke(); } }
}
namespace MegaCrit.Sts2.Core.Logging { public enum LogLevel { Debug } }
namespace MegaCrit.Sts2.Core.Multiplayer.Transport { public enum NetTransferMode { Reliable } }
namespace MegaCrit.Sts2.Core.Multiplayer.Serialization {
    public interface INetMessage;
    public interface IPacketSerializable;
    public sealed class PacketWriter {
        public Queue<object> Buffer { get; } = new();
        public void Write<T>(T value) where T : notnull => Buffer.Enqueue(value);
        public void WriteUInt(uint value, int bits) => Write(value);
        public void WriteULong(ulong value, int bits) => Write(value);
        public void WriteInt(int value) => Write(value);
        public void WriteBool(bool value) => Write(value);
        public void WriteByte(byte value) => Write(value);
    }
    public sealed class PacketReader(Queue<object> buffer) {
        public T Read<T>() => (T)buffer.Dequeue();
        public uint ReadUInt(int bits) => Read<uint>();
        public ulong ReadULong(int bits) => Read<ulong>();
        public int ReadInt() => Read<int>();
        public bool ReadBool() => Read<bool>();
        public byte ReadByte() => Read<byte>();
    }
}
namespace BBT_STR {
    internal static class MainFile { internal static Logger Logger { get; } = new(); }
    internal sealed class Logger { internal void Info(string message) { } internal void Warn(string message) { } internal void Error(string message) { } }
}
namespace BBT_STR.Achievements { internal static class StrAchievementTracker { internal static void NotifySoulColorInUse() { } } }
namespace BBT_STR.Relics {
    internal sealed class CdBagel {
        internal int PayoutIndex { get; init; }
        internal static int GoldFromMasterVolume() => 5;
    }
}
namespace BBT_STR.Monsters {
    internal static class DanmakuMonsterKinds {
        internal static bool NeedsOwnTurn(object? model) => false;
        internal static bool IsDanmakuMonster(object? model) => model != null;
        internal static bool IsBowlbugHeadbutt(object? model) => false;
        internal static bool IsSlumberingBeetle(object? model) => false;
    }
}
namespace BBT_STR.Combat {
    internal static class DanmakuCombatGate {
        internal static bool IsDanmakuCombat(ICombatState combat) =>
            combat.Enemies.Any(enemy => enemy.IsAlive && Monsters.DanmakuMonsterKinds.IsDanmakuMonster(enemy.Monster));
    }
    internal static class DanmakuShrinkApplyNetAction { internal const int HundredthsBits = 7; }
    internal static partial class DanmakuBulletResolveAction { internal static bool UsesActionQueue => true; }
    internal static class DanmakuShrinkPowerScaling {
        internal const uint MaxHundredths = 60;
        internal static readonly List<(ulong Player, uint Fraction, uint? Source)> Applied = [];
        internal static float TryGetArenaShrinkFraction(Creature target) => 0.1f;
        internal static uint QuantizeHundredths(float fraction) => (uint)Math.Round(fraction * 100f);
        internal static Task ApplyFromNetworkAsync(Player owner, uint hundredths, Creature applier) { Applied.Add((owner.NetId, hundredths, applier.CombatId)); return Task.CompletedTask; }
    }
    internal static class DanmakuDebugOverride {
        internal static (int Id, int Difficulty)? Pending;
        private static (int Id, int Difficulty)? _consumed;
        internal static void OnDanmakuPhaseEntering() { _consumed = Pending; Pending = null; }
        internal static bool TryPeekConsumed(out int id, out int difficulty) {
            (id, difficulty) = _consumed ?? default;
            return _consumed.HasValue;
        }
    }
    internal static class DanmakuSoulColorOverride {
        internal static DanmakuSoulColor? Active;
        internal static void OnDanmakuPhaseEntering(DanmakuSoulColor? requestedColor = null) {
            Active = requestedColor;
            if (DanmakuDebugOverride.TryPeekConsumed(out var id, out _) && id == 28)
                Active = DanmakuSoulColor.Green;
        }
        internal static bool TryGetActive(out DanmakuSoulColor color) { color = Active ?? default; return Active.HasValue; }
        internal static void Activate(DanmakuSoulColor color) => Active = color;
        internal static void ClearActive() => Active = null;
    }
    internal static class DanmakuGreenSoulTurn { internal static void OnDanmakuPhaseEntering() { } internal static void OnPhaseExited() { } }
    internal static class DanmakuShortcutSuppression { internal static void HoldFor(float seconds) { } }
    internal static class DanmakuCombatPerformance {
        internal static Func<Task>? OnIntro;
        internal static Task EnsureFirstDanmakuIntroAsync() => OnIntro?.Invoke() ?? Task.CompletedTask;
        internal static bool TryConsumeIntroArena() => false;
        internal static void ClearIntroArena() { }
    }
    internal static partial class DanmakuArenaHost {
        internal static DanmakuArenaOpenConfig? AppliedLayout { get; set; }
        internal static bool IsVisible { get; set; }
        internal static DanmakuArena Scene { get; } = new();
        internal static DanmakuArena? Arena => DanmakuPhase.CanAccessArena ? Scene : null;
        internal static int ShowCount { get; private set; }
        internal static int HideCount { get; private set; }
        internal static Func<Task>? OnShow { get; set; }
        internal static Func<Task>? OnHide { get; set; }

        internal static Task ShowWithSoulAppearAsync()
        {
            AppliedLayout = DanmakuPhase.WorkOpenConfig;
            DanmakuArenaOpenLayout.Apply(Scene, AppliedLayout!);
            ShowCount++;
            IsVisible = true;
            return OnShow?.Invoke() ?? Task.CompletedTask;
        }
        internal static Task HideWithSoulDisappearAndAwaitAsync()
        {
            Hide();
            return OnHide?.Invoke() ?? Task.CompletedTask;
        }
        internal static void Hide()
        {
            if (!DanmakuPhase.CanAccessArena)
                return;
            HideCount++;
            IsVisible = false;
        }
    }
    internal sealed partial class DanmakuArena {
        internal Godot.Vector2 OuterSize { get; private set; }
        internal Godot.Vector2 Offset { get; private set; }
        internal bool OrangeFrame { get; private set; }
        internal bool Thin { get; private set; }
        internal bool Tight { get; private set; }
        internal void ResetLayoutOffset() => Offset = default;
        internal void ClearFrameOverrides() { }
        internal void SetOrangeFrame(bool orange) => OrangeFrame = orange;
        internal void SetOuterSize(Godot.Vector2 size, bool allowThinHeight = false, bool allowTight = false)
            { OuterSize = size; Thin = allowThinHeight; Tight = allowTight; Node.Size = size; BulletField.ConfigureBounds(BulletCoordinateBounds); }
        internal void ApplyLayoutOffset(Godot.Vector2 offset) => Offset = offset;
        internal void ApplyVerticalOffset(float down) => Offset = new(0, Math.Clamp(down, -100, 100));
        internal Godot.Vector2 ComputeOrangeSoulOuterSize() => new(1920, 280);
        internal void ApplyOrangeSoulDownOffset() => Offset = new(0, 100);
        internal Godot.Vector2 ComputeBlueSoulTestOuterSize() => new(1800, 800);
        internal Godot.Vector2 ComputeCelesteMapOuterSize() => new(960, 540);
        internal void ResetOuterSize() => SetOuterSize(new(320, 320));
        internal DanmakuBulletField BulletField { get; } = new();
        internal List<DanmakuSoul> Souls { get; } = [];
    }
    internal sealed partial class DanmakuBulletField {
        internal int Cleared { get; private set; }
        internal bool IsSimulationActive { get; set; }
        internal void ForceEndSimulation() { Cleared++; IsSimulationActive = false; SimulationGeneration++; Leases = 0; Bullets.Clear(); }
    }
    internal sealed partial class DanmakuSoul { internal void StampActiveSoulColor() { } internal void ClearStackedSpeedMultiplier() { } }
    internal static partial class DanmakuFrameWait {
        internal static Action? OnFrame;
        internal static Func<Task<float>>? NextFrame;
        internal static Task<float> NextClampedProcessDeltaAsync()
        {
            OnFrame?.Invoke();
            return NextFrame?.Invoke() ?? Task.FromResult(0.05f);
        }
    }
    internal static partial class DanmakuDeathPresentationGate { internal static bool IsBlocking { get; set; } }
    internal static class DanmakuDeathHandler { internal static bool IsAwaitingAllDeathDecision { get; set; } }
    internal static class DanmakuTimeStopController
    {
        internal static bool IsActive => false;
        internal static void OnPhaseEnded(DanmakuNetworkPhase phase) { }
    }
    internal static class DanmakuFogmogHitSession {
        internal static Task WaitBeforeArenaExitAsync(ICombatState combat, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
    internal static partial class DanmakuOrangeSoulGameplay {
        internal static bool IsActive => DanmakuSoulColorOverride.Active == DanmakuSoulColor.Orange;
        internal static bool FreeFlight;
        internal static bool Dive;
        internal static float Parameter;
        internal static void BeginFreeFlight(float parameter) { FreeFlight = true; Parameter = parameter; }
        internal static void BeginDive(float parameter) { Dive = true; Parameter = parameter; }
        internal static void Reset() { FreeFlight = false; Dive = false; Parameter = 0; }
    }
    internal static class DanmakuBlueSoulGameplay { internal static bool IsDashFreezeActive => false; internal static void Reset() { } }
    internal static class DanmakuYellowSoulGameplay { internal static void Reset() { } }
    internal static class DanmakuCyanSoulGameplay { internal static void Reset() { } }
    internal static class DanmakuGreenSoulGameplay { internal static void Reset() { } }
    internal static class DanmakuPurpleSoulGameplay { internal static void Reset() { } }
    internal static class DanmakuKinTurn {
        internal static void Snapshot(ICombatState combat) { }
        internal static DanmakuArenaOpenConfig PreviewOpening(int id) => new() { SquareShield = true };
    }
    internal static class DanmakuInkletSlip { internal static void Clear() { } }
    internal static class DanmakuInvulnerability { internal static void ResetHitDuration() { } }
}

namespace BBT_STR.Combat { internal static class DanmakuBulletNetworkState { internal static bool Pending; internal static bool HasPending(ICombatState? combat) => Pending; } }
