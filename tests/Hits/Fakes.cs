using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace MegaCrit.Sts2.Core.Combat {
    public interface ICombatState { List<Creature> Enemies { get; } int RoundNumber { get; } }
    public sealed class State : ICombatState { public List<Creature> Enemies { get; } = []; public int RoundNumber { get; set; } = 1; }
    public sealed class CombatManager {
        public static CombatManager Instance { get; } = new();
        public ICombatState? State;
        public bool IsInProgress;
        public event Action<Rooms.CombatRoom>? CombatEnded;
        public event Action<ICombatState>? CombatSetUp;
        public void SetUp(ICombatState state) { State = state; CombatSetUp?.Invoke(state); }
        public ICombatState? DebugOnlyGetState() => State;
        public void End() { IsInProgress = false; CombatEnded?.Invoke(new(State!)); }
    }
}
namespace MegaCrit.Sts2.Core.Rooms { public sealed record CombatRoom(ICombatState CombatState); }
namespace MegaCrit.Sts2.Core.Entities.Creatures {
    public sealed class Creature {
        public uint? CombatId;
        public ICombatState? CombatState;
        public Player? Player;
        public MonsterModel? Monster;
        public bool IsDead;
    }
}
namespace MegaCrit.Sts2.Core.Entities.Players { public sealed record Player(ulong NetId, Creature Creature); }
namespace MegaCrit.Sts2.Core.Models { public sealed record MonsterModel(Creature Creature); }
namespace MegaCrit.Sts2.Core.Models.Powers { public sealed class WeakPower { } }
namespace MegaCrit.Sts2.Core.Commands {
    public static class PowerCmd {
        public static readonly List<(Type Power, Creature Target, decimal Amount, Creature? Source)> Applied = [];
        public static Task Apply<T>(GameActions.Multiplayer.ThrowingPlayerChoiceContext context,
            Creature target, decimal amount, Creature? source, object? card) {
            Applied.Add((typeof(T), target, amount, source));
            return Task.CompletedTask;
        }
    }
}
namespace MegaCrit.Sts2.Core.Context { public static class LocalContext { public static ulong? NetId => 20; public static bool IsMe(Player player) => player.NetId == 20; } }
namespace MegaCrit.Sts2.Core.Multiplayer.Game {
    public enum NetGameType { Host, Singleplayer }
    public static class Extensions { public static bool IsMultiplayer(this NetGameType type) => type == NetGameType.Host; }
    public sealed class Network { public NetGameType Type { get; set; } = NetGameType.Host; public bool IsConnected => true; }
}
namespace MegaCrit.Sts2.Core.Runs {
    public record struct RunLocation(int Id) : IPacketSerializable {
        public readonly void Serialize(PacketWriter writer) => writer.WriteInt(Id);
        public void Deserialize(PacketReader reader) => Id = reader.ReadInt();
    }
    public sealed record RunState(RunLocation RunLocation);
    public sealed class RunManager {
        public static RunManager Instance { get; } = new();
        public RunLocation Location;
        public Network NetService { get; } = new();
        public GameActions.Multiplayer.ActionQueueSet ActionQueueSet { get; } = new();
        public GameActions.Multiplayer.ActionQueueSynchronizer ActionQueueSynchronizer { get; }
        private RunManager() => ActionQueueSynchronizer = new(ActionQueueSet);
        public RunState DebugOnlyGetState() => new(Location);
    }
}
namespace MegaCrit.Sts2.Core.Entities.Multiplayer { public enum GameActionType { Combat } }
namespace MegaCrit.Sts2.Core.GameActions {
    public abstract class GameAction {
        public abstract ulong OwnerId { get; }
        public abstract Entities.Multiplayer.GameActionType ActionType { get; }
        public abstract Multiplayer.INetAction ToNetAction();
        protected abstract Task ExecuteAction();
        protected virtual void CancelAction() { }
        public Task ExecuteForTest() => ExecuteAction();
        public void CancelForTest() => CancelAction();
    }
}
namespace MegaCrit.Sts2.Core.GameActions.Multiplayer {
    public sealed class ThrowingPlayerChoiceContext { }
    public interface INetAction { GameAction ToGameAction(Player player); }
    public sealed class ActionQueueSet {
        public event Action<GameAction>? ActionEnqueued;
        public List<GameAction> Actions { get; } = [];
        public void Enqueue(GameAction action) { Actions.Add(action); ActionEnqueued?.Invoke(action); }
    }
    public sealed class ActionQueueSynchronizer(ActionQueueSet actionQueue) { public void RequestEnqueue(GameAction action) => actionQueue.Enqueue(action); }
}
namespace MegaCrit.Sts2.Core.Multiplayer.Serialization {
    public interface IPacketSerializable { void Serialize(PacketWriter writer); void Deserialize(PacketReader reader); }
    public sealed class PacketWriter {
        public Queue<object> Parts { get; } = new();
        public void Write<T>(T value) where T : IPacketSerializable => value.Serialize(this);
        public void WriteInt(int value) => Parts.Enqueue(value);
        public void WriteUInt(uint value, int bits) => Parts.Enqueue(value);
        public void WriteULong(ulong value, int bits) => Parts.Enqueue(value);
        public void WriteByte(byte value) => Parts.Enqueue(value);
        public void WriteBool(bool value) => Parts.Enqueue(value);
    }
    public sealed class PacketReader(Queue<object> parts) {
        public T Read<T>() where T : IPacketSerializable, new() { var value = new T(); value.Deserialize(this); return value; }
        public int ReadInt() => (int)parts.Dequeue();
        public uint ReadUInt(int bits) => (uint)parts.Dequeue();
        public ulong ReadULong(int bits) => (ulong)parts.Dequeue();
        public byte ReadByte() => (byte)parts.Dequeue();
        public bool ReadBool() => (bool)parts.Dequeue();
    }
}
namespace MegaCrit.Sts2.Core.Helpers { public static class TaskHelper { public static Task RunSafely(Task task) => task; } }
namespace BBT_STR {
    internal static class MainFile { internal static TestLogger Logger { get; } = new(); }
    internal sealed class TestLogger { internal void Warn(string msg) { } internal void Error(string msg) => throw new Exception(msg); }
}
namespace BBT_STR.Achievements { internal static class StrAchievementService { internal static void NoteTpPercent(int value) { } } }
namespace BBT_STR.Achievements { internal static class StrAchievementTracker { internal static void NotifyBulletCollision(ulong player) { } } }
namespace BBT_STR.Combat.Patterns {
    internal static class DanmakuHopperTheftPattern {
        internal const int PatternId = 107;
        internal const string Site = "hopper.coil";
        internal static readonly List<(ulong Owner, int DamageCount)> Thefts = [];
        internal static Task StealAsync(MonsterModel enemy, Player owner)
        {
            Thefts.Add((owner.NetId, DanmakuBulletHit.Damage.Count));
            return Task.CompletedTask;
        }
    }
    internal static class DanmakuCelesteMapPattern {
        internal static bool IsMapPattern(int pattern) => pattern is 56 or 998;
    }
    // The queue tests observe the grant boundary. Combat/MyteScenarios covers the real per-caster cooldown and cap.
    internal static class DanmakuMyteProjectiles {
        internal const string BubbleTypeId = "myte_bubble";
        internal const string DropTypeId = "myte_drop";
        internal const string PuddleTypeId = "myte_puddle";
        internal const string BiteTypeId = "myte_bite";
        internal const string DebrisTypeId = "myte_debris";
        internal static readonly List<(MonsterModel Source, Creature Target)> Grants = [];
        internal static bool IsToxic(string type) => type is BubbleTypeId or DropTypeId or PuddleTypeId;
        internal static void Grant(MonsterModel source, Creature target) => Grants.Add((source, target));
    }
}
namespace BBT_STR.Combat {
    internal static class DanmakuCelesteSession {
        internal static readonly List<int> Walls = [];
        internal static void ConfirmDashWall(int id) => Walls.Add(id);
        internal static readonly List<(Creature Target, int Egg)> Rewards = [];
        internal static Task AwardEggAsync(Creature target, int entityId) {
            Rewards.Add((target, entityId));
            return Task.CompletedTask;
        }
    }
    internal delegate Task DanmakuPatternRunner(MonsterModel monster, int damage);
    internal sealed class DanmakuBullet {
        internal string TypeId { get; init; } = "plain";
        internal DanmakuBulletKey? NetworkKey { get; set; }
        internal MonsterModel? DamageSource { get; init; }
        internal int Damage { get; set; }
        internal bool Consumed { get; set; }
        internal bool Indestructible { get; set; }
        internal HashSet<ulong> HitPlayerNetIds { get; } = [];
        internal HashSet<ulong>? SharedHitPlayers { get; init; }
        internal FakeContact? FogmogContact => null;
        internal FakeVines? GraspingVinesRuntime { get; init; }
        internal FakeSpore? FlyconidSporeRuntime { get; init; }
        internal FakeKnightTooth? KnightToothRuntime { get; init; }
    }
    internal sealed record FakeVines(int ConstrictOnHit);
    internal sealed record FakeSpore(DanmakuFlyconidSporeKind Kind);
    internal sealed record FakeKnightTooth(bool PreviewWound);
    internal sealed class FakeContact { internal void TryAccept(DanmakuBullet bullet, ulong player, Creature creature) { } }
    internal static class DanmakuArenaHost { internal static FakeArena? Arena { get; set; } }
    internal sealed class FakeArena { internal FakeField BulletField { get; } = new(); }
    internal sealed class FakeField {
        internal readonly Dictionary<DanmakuBulletKey, DanmakuBullet> Replicas = [];
        internal DanmakuBullet? TryGetReplica(DanmakuBulletKey key) => Replicas.GetValueOrDefault(key);
    }
    internal static class DanmakuBulletHit {
        internal static void NotifyNetworkContact(MonsterModel attacker) { }
        internal static readonly List<(Creature Target, MonsterModel Source, int Damage)> Damage = [];
        internal static Task<bool> TryApplyHitAsync(Creature target, MonsterModel attacker, int amount, bool trustNetworkApplyDamage = false, bool ignoreInvulnerability = false)
        {
            if (!trustNetworkApplyDamage && !ignoreInvulnerability && DanmakuInvulnerability.IsInvulnerable(target))
                return Task.FromResult(false);
            Damage.Add((target, attacker, amount));
            return Task.FromResult(true);
        }
    }
    internal static class DanmakuInvulnerability
    {
        internal static bool Invulnerable;
        internal static bool IsInvulnerable(Creature c) => Invulnerable;
        internal static void BeginAfterHit(Creature c) { }
    }
    internal static class DanmakuRubyRaiderBullets {
        internal const string FistTypeId = "fist";
        internal static void OnSoulHit(DanmakuBullet b, ulong player) { }
        internal static bool PersistsOnSoulHit(DanmakuBullet b) => b.TypeId == "bolt";
    }
    internal static class DanmakuMaggotBullet {
        internal const string TypeId = "maggot";
        internal static Func<Task> Effect = () => Task.CompletedTask;
        internal static Task ApplyInfectionAsync(Creature target) => Effect();
    }
    internal static class DanmakuSlimeGoopBullet { internal const string TypeId = "goop"; internal static bool IsStatus(DanmakuBullet b) => true; internal static Task ApplySlimedAsync(Creature c) => Task.CompletedTask; }
    internal static class DanmakuAcidGoopBullet { internal const string TypeId = "acid"; internal static void OnHitPlayer(ulong player) { } }
    internal static class DanmakuKnightToothBullet
    {
        internal const string TypeId = "tooth";
        internal static readonly List<(Creature Target, bool Preview)> Wounds = [];
        internal static void GiveWoundOnHit(Creature target, bool preview = true) { }
        internal static Task ApplyWoundAsync(Creature target, bool preview = true)
        {
            Wounds.Add((target, preview));
            return Task.CompletedTask;
        }
    }
    internal enum DanmakuFlyconidSporeKind { Frail, Vulnerable }
    internal static class DanmakuFlyconidSporeBullet {
        internal const string TypeId = "spore";
        internal static void OnHitPlayer(DanmakuBullet bullet, Creature target) { }
        internal static Task ApplySporeAsync(DanmakuFlyconidSporeKind kind, Creature target, Creature? source) => Task.CompletedTask;
    }
    internal static class DanmakuLouseWebHit {
        internal const string TypeId = "louse_web_impact";
        internal static Task ApplyAsync(Creature target, Creature? source) => Task.CompletedTask;
    }
    internal static class DanmakuSlitheringStrangler {
        internal static void TryApplyContact(DanmakuBullet? bullet, Creature target, bool alreadyConsumed) { }
        internal static Task ApplyContactAsync(Creature target, Creature? source, int amount) => Task.CompletedTask;
    }
}

namespace BBT_STR.Combat {
    internal static class DanmakuDeathGraceController { internal static bool IsFinalizingVanillaLoss => false; }
    internal static class DanmakuDeathPresentationGate { internal static bool IsBlocking => false; }
    internal static class DanmakuDeathHandler { internal static bool IsAwaitingAllDeathDecision => false; }
    internal static class DanmakuVanillaAudioGate { internal static bool IsDanmakuCombat() => true; }
}
