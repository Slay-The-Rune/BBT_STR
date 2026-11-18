using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 多人弹幕阶段：本地 soul 广播位置，他人 soul 插值显示（不参与碰撞）。
/// </summary>
internal static class DanmakuSoulPositionSync
{
    internal const float BroadcastIntervalSeconds = 1f / 20f;

    internal const float BroadcastPositionEpsilonPx = 0.5f;

    internal const float InterpolationSpeed = 18f;

    private static INetGameService? _registeredNetService;

    private static bool _active;

    private static DanmakuArena? _arena;

    private static Callable? _processFrameCallable;

    private static ulong _lastBroadcastMsec;

    private static Vector2? _lastBroadcastPosition;

    private static uint _lastBroadcastShrinkHundredths;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        EnsureNetHandlerRegistered();
    }

    internal static void EnsureNetHandlerRegistered() => TryRegisterNetHandler(force: false);

    internal static void ClearNetHandlerBinding() => _registeredNetService = null;

    internal static void Begin(DanmakuArena arena)
    {
        if (!IsMultiplayer())
            return;

        EnsureNetHandlerRegistered();
        _arena = arena;
        _active = true;
        _lastBroadcastMsec = 0;
        _lastBroadcastPosition = null;
        _lastBroadcastShrinkHundredths = uint.MaxValue;
        SetFrameSignalConnected(true);
        BroadcastLocalPosition(force: true);
    }

    internal static void End()
    {
        _active = false;
        _arena = null;
        _lastBroadcastPosition = null;
        SetFrameSignalConnected(false);
    }

    private static void OnCombatEnded(MegaCrit.Sts2.Core.Rooms.CombatRoom _) => End();

    private static void TryRegisterNetHandler(bool force)
    {
        var netService = RunManager.Instance?.NetService;
        if (netService == null)
            return;

        if (!force && ReferenceEquals(_registeredNetService, netService))
            return;

        netService.RegisterMessageHandler<DanmakuSoulPositionMessage>(OnMessageReceived);
        _registeredNetService = netService;
    }

    private static bool IsMultiplayer() =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    private static void OnProcessFrameSignal()
    {
        TryRegisterNetHandler(force: false);

        if (!_active || _arena == null)
            return;

        TickFrame();
    }

    /// <summary>时停期间 SceneTree 暂停时由 Always 宿主调用。</summary>
    internal static void TickWhileTimeStopped(double delta)
    {
        if (!_active || _arena == null)
            return;

        _lastFrameTickMsec = Time.GetTicksMsec();

        foreach (var soul in _arena.Souls)
        {
            if (soul.IsNetworkDisplayEnabled)
                soul.TickRemoteFrame(delta);
        }

        BroadcastLocalPosition(force: false);
    }

    private static void TickFrame()
    {
        var now = Time.GetTicksMsec();
        var delta = _lastFrameTickMsec == 0
            ? 1.0 / 60.0
            : Math.Min(0.1, (now - _lastFrameTickMsec) / 1000.0);
        _lastFrameTickMsec = now;

        foreach (var soul in _arena!.Souls)
        {
            if (soul.IsNetworkDisplayEnabled)
                soul.TickRemoteFrame(delta);
        }

        BroadcastLocalPosition(force: false);
    }

    private static ulong _lastFrameTickMsec;

    private static void BroadcastLocalPosition(bool force)
    {
        var localSoul = _arena?.LocalSoul;
        if (localSoul == null || !localSoul.ParticipatesInDanmaku)
            return;

        // 分裂时左半只有 X 可变，右半只有 Y 可变。沿用同一个位置包。
        var position = localSoul.RightHalf is { } right
            ? new Vector2(localSoul.Node.Position.X, right.Node.Position.Y)
            : localSoul.Node.Position;
        var now = Time.GetTicksMsec();
        var shrinkHundredths = (uint)Mathf.RoundToInt(
            Mathf.Clamp(localSoul.ArenaShrinkFraction, 0f, DanmakuSoul.MaxArenaShrinkFraction) * 100f);

        if (!force
            && _lastBroadcastPosition is Vector2 last
            && position.DistanceTo(last) < BroadcastPositionEpsilonPx
            && shrinkHundredths == _lastBroadcastShrinkHundredths
            && now - _lastBroadcastMsec < (ulong)(BroadcastIntervalSeconds * 1000f))
            return;

        _lastBroadcastPosition = position;
        _lastBroadcastShrinkHundredths = shrinkHundredths;
        _lastBroadcastMsec = now;

        var netService = RunManager.Instance?.NetService;
        if (netService is not { IsConnected: true })
            return;

        netService.SendMessage(new DanmakuSoulPositionMessage
        {
            PositionTenthsX = QuantizePosition(position.X),
            PositionTenthsY = QuantizePosition(position.Y),
            ShrinkHundredths = shrinkHundredths,
        });
    }

    private static void OnMessageReceived(DanmakuSoulPositionMessage message, ulong senderId)
    {
        if (!_active || _arena == null)
            return;

        if (LocalContext.NetId == senderId)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        var player = combatState?.Players.FirstOrDefault(p => p.NetId == senderId);
        var soul = _arena.TryGetSoulForPlayer(player);
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var position = DequantizePosition(message.PositionTenthsX, message.PositionTenthsY);
        if (soul.RightHalf is { } right)
        {
            var leftRange = soul.GetAllowedNodePositionRectFor(soul.GetPlayableClampBoundsInNode());
            var rightRange = right.GetAllowedNodePositionRectFor(right.GetPlayableClampBoundsInNode());
            soul.SetNetworkTargetPosition(new Vector2(
                Mathf.Clamp(position.X, leftRange.Position.X, leftRange.End.X), soul.Node.Position.Y));
            right.SetNetworkTargetPosition(new Vector2(
                right.Node.Position.X, Mathf.Clamp(position.Y, rightRange.Position.Y, rightRange.End.Y)));
        }
        else
        {
            soul.SetNetworkTargetPosition(position);
        }
        soul.SetNetworkDisplayShrinkFraction(message.ShrinkHundredths / 100f);
    }

    private static ushort QuantizePosition(float value)
    {
        var tenths = Mathf.RoundToInt(value * 10f);
        return (ushort)Mathf.Clamp(tenths, 0, (int)((1 << DanmakuSoulPositionMessage.PositionBits) - 1));
    }

    private static Vector2 DequantizePosition(ushort tenthsX, ushort tenthsY) =>
        new(tenthsX / 10f, tenthsY / 10f);

    private static void SetFrameSignalConnected(bool connected)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree == null)
            return;

        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

        if (connected)
        {
            _lastFrameTickMsec = 0;
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
            return;
        }

        if (tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            tree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }
}
