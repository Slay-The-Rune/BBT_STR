using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal record struct DanmakuNetworkPhaseId(RunLocation Location, int Round, uint Sequence) : IPacketSerializable
{
    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteInt(Round);
        writer.WriteUInt(Sequence, 32);
    }

    public void Deserialize(PacketReader reader) =>
        this = new(reader.Read<RunLocation>(), reader.ReadInt(), reader.ReadUInt(32));
}

/// <summary>同一弹幕阶段共用一个编号。遮罩显隐和网络服务重绑不重置编号。</summary>
internal sealed class DanmakuNetworkPhase(RunState run, ICombatState combat, DanmakuNetworkPhaseId id)
{
    private static readonly ConditionalWeakTable<RunState, Dictionary<(RunLocation, int), uint>> NextPhases = new();
    private static DanmakuNetworkPhase? _current;

    internal static DanmakuNetworkPhase? Current => _current is { } phase
        && ReferenceEquals(RunManager.Instance?.DebugOnlyGetState(), phase.Run)
        && DanmakuPhase.IsCurrentCombat(phase.Combat)
        && phase.Run.RunLocation == phase.Id.Location && phase.Combat.RoundNumber == phase.Id.Round
        ? phase : null;

    internal RunState Run { get; } = run;
    internal ICombatState Combat { get; } = combat;
    internal DanmakuNetworkPhaseId Id { get; } = id;
    internal DanmakuArena? Arena { get; set; }
    internal bool TimeStopAccepted { get; set; }
    internal ulong? LastPositionSentMsec { get; set; }
    internal uint NextPositionSequence { get; set; }
    internal Dictionary<ulong, uint> ReceivedPositionSequences { get; } = [];

    internal static void Begin(ICombatState? combat)
    {
        End();
        if (combat == null || !DanmakuPhase.IsCurrentCombat(combat)
            || RunManager.Instance?.DebugOnlyGetState() is not { } run)
            return;

        var key = (run.RunLocation, combat.RoundNumber);
        var phases = NextPhases.GetOrCreateValue(run);
        var sequence = phases.GetValueOrDefault(key);
        phases[key] = sequence + 1;
        _current = new DanmakuNetworkPhase(run, combat, new(key.RunLocation, key.RoundNumber, sequence));
    }

    internal static bool CanReceiveNext(ICombatState combat, DanmakuNetworkPhaseId id)
    {
        return DanmakuPhase.IsCurrentCombat(combat)
            && RunManager.Instance?.DebugOnlyGetState() is { } run
            && id.Location == run.RunLocation
            && (id.Round == combat.RoundNumber || id.Round == combat.RoundNumber + 1)
            && id.Sequence == NextPhases.GetOrCreateValue(run).GetValueOrDefault((id.Location, id.Round));
    }

    internal static void End(ICombatState? combat = null)
    {
        if (_current is not { } phase || (combat != null && !ReferenceEquals(phase.Combat, combat)))
            return;

        _current = null;
        DanmakuTimeStopController.OnPhaseEnded(phase);
    }
}
