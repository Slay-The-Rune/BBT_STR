using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal record struct DanmakuCombatId(RunLocation Location, ulong RunSeed) : IPacketSerializable
{
    internal static DanmakuCombatId From(ICombatState state) =>
        new(state.RunState.RunLocation, state.RunState.Rng.Seed);

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteULong(RunSeed);
    }

    public void Deserialize(PacketReader reader)
    {
        Location = reader.Read<RunLocation>();
        RunSeed = reader.ReadULong();
    }
}

internal record struct DanmakuPhaseId(DanmakuCombatId Combat, int Round, uint Number) : IPacketSerializable
{
    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Combat);
        writer.WriteInt(Round);
        writer.WriteUInt(Number);
    }

    public void Deserialize(PacketReader reader)
    {
        Combat = reader.Read<DanmakuCombatId>();
        Round = reader.ReadInt();
        Number = reader.ReadUInt();
    }
}

internal record struct DanmakuCastId(DanmakuCombatId Combat, int Round, uint Attacker, uint Number) : IPacketSerializable
{
    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Combat);
        writer.WriteInt(Round);
        writer.WriteUInt(Attacker);
        writer.WriteUInt(Number);
    }

    public void Deserialize(PacketReader reader)
    {
        Combat = reader.Read<DanmakuCombatId>();
        Round = reader.ReadInt();
        Attacker = reader.ReadUInt();
        Number = reader.ReadUInt();
    }
}

internal sealed class DanmakuCombatSession
{
    private static readonly ConditionalWeakTable<ICombatState, DanmakuCombatSession> Sessions = new();

    private readonly Dictionary<(int Round, uint Attacker), uint> _casts = [];
    private readonly Dictionary<uint, MonsterModel> _attackers = [];
    private uint _phaseNumber;

    internal static DanmakuCombatSession For(ICombatState state) =>
        Sessions.GetValue(state, static _ => new DanmakuCombatSession());

    internal DanmakuHitLedger Hits { get; } = new();

    internal void RememberAttackers(ICombatState state)
    {
        foreach (var enemy in state.Enemies)
        {
            if (enemy.CombatId is uint id && enemy.Monster is { } model)
                _attackers.TryAdd(id, model);
        }
    }

    internal MonsterModel? FindAttacker(ICombatState state, uint id)
    {
        if (!_attackers.TryGetValue(id, out var attacker))
            attacker = state.Creatures.FirstOrDefault(c => c.CombatId == id)?.Monster;
        return attacker;
    }

    internal DanmakuPhaseId PeekPhase(ICombatState state) =>
        new(DanmakuCombatId.From(state), state.RoundNumber, _phaseNumber + 1);

    internal DanmakuPhaseId BeginPhase(ICombatState state)
    {
        var id = PeekPhase(state);
        _phaseNumber = id.Number;
        return id;
    }

    internal DanmakuCastId PeekCast(ICombatState state, uint attacker) =>
        new(DanmakuCombatId.From(state), state.RoundNumber, attacker,
            _casts.GetValueOrDefault((state.RoundNumber, attacker)) + 1);

    internal DanmakuCastId? BeginCast(ICombatState state, Creature attacker)
    {
        if (attacker.CombatId is not uint attackerId)
            return null;

        var id = PeekCast(state, attackerId);
        _casts[(id.Round, id.Attacker)] = id.Number;
        if (attacker.Monster is { } model)
            _attackers.TryAdd(attackerId, model);
        return id;
    }
}
