using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal record struct DanmakuBulletCastKey(
    RunLocation Location, int Round, uint Caster, int Pattern, int Difficulty, uint Sequence) : IPacketSerializable
{
    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteInt(Round);
        writer.WriteUInt(Caster, 32);
        writer.WriteInt(Pattern);
        writer.WriteInt(Difficulty);
        writer.WriteUInt(Sequence, 32);
    }

    public void Deserialize(PacketReader reader) => this = new(
        reader.Read<RunLocation>(), reader.ReadInt(), reader.ReadUInt(32),
        reader.ReadInt(), reader.ReadInt(), reader.ReadUInt(32));
}

internal record struct DanmakuBulletKey(
    DanmakuBulletCastKey Cast, ulong Stream, uint Ordinal, byte Child = 0, uint Restoration = 0) : IPacketSerializable
{
    private const ulong HashPrime = 1099511628211UL;

    internal readonly DanmakuBulletKey ForChild(string site, uint ordinal)
    {
        // A child keeps its parent's cast and remains identifiable if its siblings never spawn.
        var parent = Mix(Mix(Stream, Ordinal), Child);
        return new(Cast, HashText(parent, site), ordinal, Restoration: Restoration);
    }

    internal readonly Random CreateRandom(string purpose, ulong runSeed)
    {
        var hash = HashText(Stream ^ runSeed, purpose);
        hash = Mix(hash, (uint)Cast.Round);
        hash = Mix(hash, Cast.Caster);
        hash = Mix(hash, (uint)Cast.Pattern);
        hash = Mix(hash, (uint)Cast.Difficulty);
        hash = Mix(hash, Cast.Sequence);
        hash = Mix(Mix(Mix(hash, Ordinal), Child), Restoration);
        return new Random(unchecked((int)(hash ^ (hash >> 32))));
    }

    internal static ulong HashText(ulong hash, ReadOnlySpan<char> text)
    {
        foreach (var character in text)
            hash = Mix(hash, character);
        return hash;
    }

    internal static ulong Mix(ulong hash, uint value) => unchecked((hash ^ value) * HashPrime);

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Cast);
        writer.WriteULong(Stream, 64);
        writer.WriteUInt(Ordinal, 32);
        writer.WriteByte(Child);
        writer.WriteUInt(Restoration, 32);
    }

    public void Deserialize(PacketReader reader) => this = new(
        reader.Read<DanmakuBulletCastKey>(), reader.ReadULong(64), reader.ReadUInt(32),
        reader.ReadByte(), reader.ReadUInt(32));
}

/// <summary>战斗内的弹幕身份与命中账本。弹体渲染可替换，已经接受的命中跨清框保留。</summary>
internal sealed class DanmakuBulletNetworkState
{
    private static readonly ConditionalWeakTable<ICombatState, DanmakuBulletNetworkState> ByCombat = new();
    private static readonly AsyncLocal<Emission?> CurrentEmission = new();

    private readonly Dictionary<(int Round, uint Caster, int Pattern, int Difficulty), uint> _castSequences = [];
    private readonly Dictionary<uint, MonsterModel> _sources = [];
    private readonly HashSet<DanmakuBulletKey> _consumed = [];
    private readonly HashSet<(DanmakuBulletKey Bullet, int Round, ulong Player)> _applied = [];
    private readonly Dictionary<(DanmakuBulletKey Bullet, ulong Player), bool> _thefts = [];

    private readonly HashSet<(DanmakuBulletKey Bullet, int Round, ulong Player)> _requested = [];
    private readonly Dictionary<DanmakuBulletKey, int> _safeConsumes = [];
    private readonly Dictionary<DanmakuBulletKey, int> _accepted = [];

    private DanmakuBulletNetworkState(ICombatState combat)
    {
        foreach (var enemy in combat.Enemies)
            if (enemy.Monster is { } monster)
                RememberSource(monster);
    }

    internal static DanmakuBulletNetworkState For(ICombatState combat) =>
        ByCombat.GetValue(combat, static state => new DanmakuBulletNetworkState(state));

    internal static bool HasPending(ICombatState? combat) => combat != null
        && ByCombat.TryGetValue(combat, out var state) && (state._requested.Count > 0 || state._accepted.Count > 0);

    internal static void EndCombat(ICombatState? combat)
    {
        if (combat != null)
            ByCombat.Remove(combat);
    }

    internal static Task RunPatternAsync(
        MonsterModel monster, int pattern, int difficulty, int damage, DanmakuPatternRunner runner) =>
        RunWithEmissionAsync(BeginEmission(monster, pattern, difficulty), () => runner(monster, damage));

    internal static async Task RunWithEmissionAsync(Emission? emission, Func<Task> run)
    {
        var previous = CurrentEmission.Value;
        CurrentEmission.Value = emission;
        try
        {
            await run();
        }
        finally
        {
            CurrentEmission.Value = previous;
        }
    }

    internal static Emission? PatternEmission => CurrentEmission.Value;

    internal static Emission? BeginEmission(MonsterModel monster, int pattern, int difficulty)
    {
        if (monster.Creature.CombatState is not { } combat || monster.Creature.CombatId is not uint caster
            || RunManager.Instance?.DebugOnlyGetState()?.RunLocation is not { } location)
            return null;

        var state = For(combat);
        state._sources[caster] = monster;
        var key = (combat.RoundNumber, caster, pattern, difficulty);
        var sequence = state._castSequences.GetValueOrDefault(key);
        state._castSequences[key] = sequence + 1;
        return new Emission(monster, new DanmakuBulletCastKey(location, key.RoundNumber, caster, pattern, difficulty, sequence));
    }

    internal void RememberSource(MonsterModel monster)
    {
        if (monster.Creature.CombatId is uint id)
            _sources[id] = monster;
    }

    internal MonsterModel? FindSource(ICombatState combat, uint id) =>
        _sources.GetValueOrDefault(id)
        ?? combat.Enemies.FirstOrDefault(enemy => enemy.CombatId == id)?.Monster;

    internal bool IsConsumed(DanmakuBulletKey bullet) => _consumed.Contains(bullet);

    // A host-confirmed cut has no owner hit, damage, graze or on-hit effects.
    // A replica can spawn late, so the tombstone must outlive the visual node.
    internal void Cut(DanmakuBulletKey bullet) => _consumed.Add(bullet);

    internal bool CanCut(DanmakuBulletKey bullet) =>
        !_consumed.Contains(bullet) && !_accepted.ContainsKey(bullet);

    internal bool WasApplied(DanmakuBulletKey bullet, int round, ulong player) =>
        _applied.Contains((bullet, round, player));

    // Animate the catch as soon as the host accepts it, even if a previous Swipe is still playing.
    // Only the ordered game action is allowed to remove a card or deal damage.
    internal bool TryGetTheft(DanmakuBulletKey bullet, ulong player, out bool caught) =>
        _thefts.TryGetValue((bullet, player), out caught);

    internal bool HasSettled(DanmakuBulletKey bullet, int round, ulong player) =>
        WasApplied(bullet, round, player) && !_accepted.ContainsKey(bullet);

    internal bool TryApply(DanmakuBulletKey bullet, int round, ulong player, bool consumes)
    {
        if (IsConsumed(bullet) || !_applied.Add((bullet, round, player)))
            return false;
        if (consumes)
            _consumed.Add(bullet);
        return true;
    }

    internal bool TryRequest(DanmakuBulletKey bullet, int round, ulong player, bool applyDamage) =>
        !IsConsumed(bullet) && !WasApplied(bullet, round, player)
        && (!applyDamage || !_safeConsumes.ContainsKey(bullet))
        && _requested.Add((bullet, round, player));

    internal void ClearRequest(DanmakuBulletKey bullet, int round, ulong player) =>
        _requested.Remove((bullet, round, player));

    internal void Accept(DanmakuBulletResolveNetAction hit, ulong player)
    {
        var bullet = hit.Bullet;
        if (hit.Effect == DanmakuHitEffect.HopperTheft)
            _thefts.TryAdd((bullet, player), hit.ApplyDamage);
        _accepted[bullet] = _accepted.GetValueOrDefault(bullet) + 1;
        if (hit.SafeConsume)
            _safeConsumes[bullet] = _safeConsumes.GetValueOrDefault(bullet) + 1;
    }

    internal void Finish(DanmakuBulletKey bullet, bool safeConsume)
    {
        if (_accepted[bullet] == 1)
            _accepted.Remove(bullet);
        else
            _accepted[bullet]--;
        if (!safeConsume)
            return;

        var count = _safeConsumes.GetValueOrDefault(bullet);
        if (count <= 1)
            _safeConsumes.Remove(bullet);
        else
            _safeConsumes[bullet] = count - 1;
    }

    internal sealed class Emission(MonsterModel source, DanmakuBulletCastKey cast)
    {
        private const ulong Offset = 14695981039346656037UL;
        private readonly Dictionary<ulong, uint> _ordinals = [];
        internal MonsterModel Source { get; } = source;
        internal uint Sequence => cast.Sequence;

        internal Random CreateRandom(string purpose, ulong runSeed) =>
            new DanmakuBulletKey(cast, Offset, 0).CreateRandom(purpose, runSeed);

        /// <summary>对连续发射流按尝试顺序编号。能预先确定弹号的招式应使用 At。</summary>
        internal DanmakuBulletKey Next(string site, DanmakuBullet bullet)
        {
            var origin = DanmakuBulletKey.Mix(DanmakuBulletKey.HashText(Offset, site), 0u);
            var stream = HashBullet(origin, bullet);
            var ordinal = _ordinals.GetValueOrDefault(stream);
            _ordinals[stream] = ordinal + 1;
            return new DanmakuBulletKey(cast, stream, ordinal);
        }

        /// <summary>发射点名称和计划里的编号属于联机身份，移动代码时保留。</summary>
        internal DanmakuBulletKey At(string site, uint ordinal, DanmakuBullet bullet)
        {
            var origin = DanmakuBulletKey.Mix(DanmakuBulletKey.HashText(Offset, site), uint.MaxValue);
            return new DanmakuBulletKey(cast, HashBullet(origin, bullet), ordinal);
        }

        internal DanmakuBulletKey Contact(string site, uint ordinal) =>
            new(cast, DanmakuBulletKey.Mix(DanmakuBulletKey.HashText(Offset, site), 1u), ordinal);

        private static ulong HashBullet(ulong origin, DanmakuBullet bullet)
        {
            var hash = DanmakuBulletKey.HashText(origin, bullet.TypeId);
            hash = DanmakuBulletKey.Mix(hash, bullet.DamageSource?.Creature.CombatId ?? 0);
            return DanmakuBulletKey.Mix(hash, (byte)DanmakuBulletResolveNetAction.EffectFor(bullet));
        }
    }
}
