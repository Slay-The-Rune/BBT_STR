using BBT_STR.Combat.Patterns;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>主机 <c>sc</c> 的 pending 颜色同步到各端，保证绿魂独战座位环一致。</summary>
internal struct DanmakuSoulColorPendingMessage : INetMessage, IPacketSerializable
{
    internal byte Color;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer) => writer.WriteByte(Color);

    public void Deserialize(PacketReader reader) => Color = reader.ReadByte();
}

/// <summary>
/// <c>sc</c> 一次性灵魂颜色覆盖：pending 在下次进入弹幕阶段时生效，阶段结束清除。
/// </summary>
internal static class DanmakuSoulColorOverride
{
    private static DanmakuSoulColor? _pending;

    private static DanmakuSoulColor? _active;

    private static INetGameService? _registeredNetService;

    internal static bool HasPending => _pending.HasValue;

    internal static bool HasActive => _active.HasValue;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        EnsureNetHandlerRegistered();
    }

    internal static void EnsureNetHandlerRegistered() => TryRegisterNetHandler(force: false);

    internal static void ClearNetHandlerBinding()
    {
        var service = _registeredNetService;
        _registeredNetService = null;
        service?.UnregisterMessageHandler<DanmakuSoulColorPendingMessage>(OnPendingMessage);
    }

    internal static void TrySet(DanmakuSoulColor color)
    {
        _pending = color;
        BroadcastPending(color);
    }

    /// <summary>弹幕阶段开始：将 pending 移交为本次阶段生效颜色。</summary>
    internal static void OnDanmakuPhaseEntering(DanmakuSoulColor? requestedColor = null)
    {
        if (DanmakuDebugOverride.TryPeekConsumed(out var patternId, out var difficulty)
            && patternId == DanmakuFogmogChargePattern.PatternId && difficulty == 0)
        {
            _active = DanmakuSoulColor.Red;
            return;
        }

        if (DanmakuDebugOverride.TryPeekConsumed(out patternId, out difficulty)
            && (patternId == DanmakuGreenSoulTestPattern.PatternId
                || patternId == DanmakuGreenSoulTestPattern.SquarePatternId
                || (patternId == DanmakuFogmogChargePattern.PatternId && difficulty is >= 1 and <= 3)
                || (patternId == 28 && difficulty is >= 0 and <= 3)))
        {
            _active = DanmakuSoulColor.Green;
            return;
        }

        if (DanmakuDebugOverride.TryPeekConsumed(out patternId, out _)
            && DanmakuCelesteMapPattern.IsMapPattern(patternId))
        {
            _active = DanmakuSoulColor.Blue;
            return;
        }

        if (DanmakuDebugOverride.TryPeekConsumed(out patternId, out _)
            && patternId == DanmakuOrangeSoulTestPattern.PatternId)
        {
            _active = DanmakuSoulColor.Orange;
            return;
        }

        if (DanmakuDebugOverride.TryPeekConsumed(out patternId, out _)
            && patternId is DanmakuPurpleSoulGameplay.RailsPatternId or DanmakuPurpleSoulGameplay.GridPatternId)
        {
            _active = DanmakuSoulColor.Purple;
            return;
        }

        _active = requestedColor ?? _pending;
        _pending = null;
    }

    internal static bool TryGetActive(out DanmakuSoulColor color)
    {
        if (SoulSimulation.Practice is { } preview)
        {
            color = preview.Color;
            return true;
        }

        if (_active is { } active)
        {
            color = active;
            return true;
        }

        color = default;
        return false;
    }

    /// <summary>弹幕回合中途改本阶段生效的魂色。仪式兽开局红魂在放慢时变橙魂用；阶段结束照常清掉。</summary>
    internal static void Activate(DanmakuSoulColor color) => _active = color;

    internal static void ClearActive() => _active = null;

    internal static void Clear()
    {
        _pending = null;
        _active = null;
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        Clear();
    }

    private static void BroadcastPending(DanmakuSoulColor color)
    {
        if (RunManager.Instance?.NetService.Type.IsMultiplayer() != true)
            return;

        EnsureNetHandlerRegistered();
        var netService = RunManager.Instance?.NetService;
        if (netService is not { IsConnected: true })
            return;

        netService.SendMessage(new DanmakuSoulColorPendingMessage { Color = (byte)color });
    }

    private static void OnPendingMessage(DanmakuSoulColorPendingMessage message, ulong senderId)
    {
        if (senderId == MegaCrit.Sts2.Core.Context.LocalContext.NetId)
            return;

        if (message.Color > (byte)DanmakuSoulColor.Yellow)
            return;

        _pending = (DanmakuSoulColor)message.Color;
    }

    private static void TryRegisterNetHandler(bool force)
    {
        var netService = RunManager.Instance?.NetService;
        if (!force && ReferenceEquals(_registeredNetService, netService))
            return;

        ClearNetHandlerBinding();
        if (netService == null)
            return;

        netService.RegisterMessageHandler<DanmakuSoulColorPendingMessage>(OnPendingMessage);
        _registeredNetService = netService;
    }
}
