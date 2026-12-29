using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal record struct DanmakuTunnelerAimMessage(DanmakuNetworkPhaseId Phase, int Pattern, uint Wave, Vector2 Target)
    : INetMessage, IPacketSerializable
{
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => false;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteInt(Pattern);
        writer.WriteUInt(Wave, WaveBits(Pattern));
        writer.WriteFloat(Target.X);
        writer.WriteFloat(Target.Y);
    }

    public void Deserialize(PacketReader reader)
    {
        var phase = reader.Read<DanmakuNetworkPhaseId>();
        var pattern = reader.ReadInt();
        this = new(phase, pattern, reader.ReadUInt(WaveBits(pattern)), new Vector2(reader.ReadFloat(), reader.ReadFloat()));
    }

    private static int WaveBits(int pattern) => pattern switch
    {
        DanmakuMyteToxicPattern.PatternId => 4,
        DanmakuHopperNabPattern.PatternId or DanmakuBowlbugBitePattern.PatternId or DanmakuLousePouncePattern.PatternId => 3,
        _ => 2,
    };
}

/// <summary>Clients may interpolate the chase locally. The host fixes the displayed warning and hitbox together.</summary>
internal static class DanmakuTunnelerAimSync
{
    private static readonly Dictionary<(DanmakuNetworkPhaseId Phase, int Pattern, uint Wave), Vector2> Targets = [];
    private static INetGameService? _service;

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_service, service))
            return;

        ClearNetHandlerBinding();
        if (service?.Type.IsMultiplayer() != true)
            return;

        _service = service;
        service.RegisterMessageHandler<DanmakuTunnelerAimMessage>(Receive);
    }

    internal static void ClearNetHandlerBinding()
    {
        _service?.UnregisterMessageHandler<DanmakuTunnelerAimMessage>(Receive);
        _service = null;
        Targets.Clear();
    }

    // Each mite gets eight waves. The two airborne red bubbles may never detonate,
    // so clients poll 6–7 without blocking the simulation or waiting past the turn.
    internal static bool TryArmMyteMine(Rect2 bounds, Vector2 center, bool inRange, uint wave, out Vector2 locked)
    {
        locked = center;
        if (_service is not { } service || DanmakuNetworkPhase.Current is not { } phase)
            return inRange;

        const int pattern = DanmakuMyteToxicPattern.PatternId;
        Vector2 normalized;
        if (service.Type == NetGameType.Host)
        {
            if (!inRange || !service.IsConnected)
                return false;
            normalized = ((center - bounds.Position) / bounds.Size).Clamp(Vector2.Zero, Vector2.One);
            service.SendMessage(new DanmakuTunnelerAimMessage(phase.Id, pattern, wave, normalized));
        }
        else if (!Targets.Remove((phase.Id, pattern, wave), out normalized))
            return false;

        locked = bounds.Position + normalized * bounds.Size;
        return true;
    }

    internal static async Task<Vector2> LockAsync(MonsterModel enemy, Rect2 bounds, Vector2 target, int pattern, int wave)
    {
        EnsureNetHandlerRegistered();
        if (_service is not { } service || DanmakuNetworkPhase.Current is not { } phase)
            return target;

        var key = (Phase: phase.Id, Pattern: pattern, Wave: (uint)wave);
        if (service.Type == NetGameType.Host)
        {
            var normalized = ((target - bounds.Position) / bounds.Size).Clamp(Vector2.Zero, Vector2.One);
            service.SendMessage(new DanmakuTunnelerAimMessage(key.Phase, key.Pattern, key.Wave, normalized));
            return bounds.Position + normalized * bounds.Size;
        }

        var elapsed = 0f;
        while (ReferenceEquals(_service, service) && ReferenceEquals(DanmakuNetworkPhase.Current, phase) && service.IsConnected)
        {
            DanmakuTunnelerPattern.ThrowIfAttackerDied(enemy);
            if (Targets.Remove(key, out var normalized))
                return bounds.Position + normalized * bounds.Size;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
            if (elapsed >= 8f)
                throw new TimeoutException($"No aim received for pattern {pattern}, strike {wave + 1}.");
        }

        throw new OperationCanceledException("The network phase ended before aim was locked.");
    }

    private static void Receive(DanmakuTunnelerAimMessage message, ulong sender)
    {
        if (_service is not INetClientGameService { NetClient: { } client } || sender != client.HostNetId
            || CombatManager.Instance?.DebugOnlyGetState() is not { } combat
            || !IsValidWave(message.Pattern, message.Wave) || !message.Target.IsFinite()
            || message.Target.X is < 0f or > 1f || message.Target.Y is < 0f or > 1f
            || (DanmakuNetworkPhase.Current?.Id != message.Phase && !DanmakuNetworkPhase.CanReceiveNext(combat, message.Phase)))
            return;

        var current = DanmakuNetworkPhase.Current?.Id;
        foreach (var key in Targets.Keys.Where(key => key.Phase != current && key.Phase != message.Phase).ToArray())
            Targets.Remove(key);
        Targets.TryAdd((message.Phase, message.Pattern, message.Wave), message.Target);
    }

    private static bool IsValidWave(int pattern, uint wave) => pattern switch
    {
        DanmakuTunnelerBitePattern.PatternId or DanmakuTunnelerFromBelowPattern.PatternId
            or DanmakuHopperHatPattern.PatternId or DanmakuBowlbugHeadbuttPattern.PatternId
            or DanmakuLouseWebPattern.PatternId => wave < 3,
        SpinnerPath.Slam => wave == 0,
        SpinnerPath.Rage => wave < 3,
        DanmakuSlumberingBeetleRollPattern.PatternId => wave < 2,
        DanmakuBowlbugHoneyPattern.PatternId => wave < 4,
        DanmakuMyteToxicPattern.PatternId => wave < 16,
        DanmakuHopperNabPattern.PatternId or DanmakuBowlbugBitePattern.PatternId => wave < 8,
        DanmakuLousePouncePattern.PatternId => wave < 8,
        DanmakuSpinyToadLickPattern.PatternId => wave < 4,
        _ => false,
    };
}
