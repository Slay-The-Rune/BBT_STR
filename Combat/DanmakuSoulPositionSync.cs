using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>广播本地魂坐标，供当前弹幕阶段的远端显示插值。</summary>
internal static class DanmakuSoulPositionSync
{
    internal const float InterpolationSpeed = 18f;

    private static readonly Dictionary<ulong, uint> ReceivedSequences = [];
    private static INetGameService? _registeredNetService;
    private static DanmakuArena? _arena;
    private static DanmakuPhaseId? _phase;
    private static DanmakuSoulPositionSendWindow _sendWindow;
    private static ulong _lastFrameTickMsec;
    private static SceneTree? _tree;
    private static Callable? _processFrameCallable;

    internal static void Register() =>
        CombatManager.Instance!.CombatEnded += _ => Reset();

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_registeredNetService, service))
            return;

        ClearNetHandlerBinding();
        if (service == null || !service.Type.IsMultiplayer())
            return;

        service.RegisterMessageHandler<DanmakuSoulPositionMessage>(OnMessageReceived);
        _registeredNetService = service;
    }

    internal static void ClearNetHandlerBinding()
    {
        _registeredNetService?.UnregisterMessageHandler<DanmakuSoulPositionMessage>(OnMessageReceived);
        _registeredNetService = null;
        Reset();
    }

    internal static void Begin(DanmakuArena arena)
    {
        EnsureNetHandlerRegistered();
        if (_registeredNetService == null || DanmakuPhase.CurrentId is not { } phase)
            return;

        if (_phase != phase || !ReferenceEquals(_arena, arena))
        {
            Reset();
            _arena = arena;
            _phase = phase;
        }

        if (_tree != null || Engine.GetMainLoop() is not SceneTree tree)
            return;

        _tree = tree;
        _lastFrameTickMsec = Time.GetTicksMsec();
        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);
        tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
        BroadcastLocalPosition(arena, phase, _lastFrameTickMsec);
    }

    internal static void End()
    {
        if (GodotObject.IsInstanceValid(_tree) && _processFrameCallable is { } callback)
            _tree!.Disconnect(SceneTree.SignalName.ProcessFrame, callback);
        _tree = null;
    }

    private static void Reset()
    {
        End();
        _arena = null;
        _phase = null;
        _sendWindow = default;
        ReceivedSequences.Clear();
    }

    private static void OnProcessFrameSignal()
    {
        if (_arena is not { } arena || _phase is not { } phase
            || phase != DanmakuPhase.CurrentId || !ReferenceEquals(arena, DanmakuArenaHost.Arena))
        {
            End();
            return;
        }

        var now = Time.GetTicksMsec();
        var delta = Math.Min(0.1, (now - _lastFrameTickMsec) / 1000.0);
        _lastFrameTickMsec = now;
        foreach (var soul in arena.Souls)
        {
            if (soul.IsNetworkDisplayEnabled)
                soul.TickRemoteFrame(delta);
        }

        BroadcastLocalPosition(arena, phase, now);
    }

    private static void BroadcastLocalPosition(DanmakuArena arena, DanmakuPhaseId phase, ulong now)
    {
        if (_registeredNetService is not { IsConnected: true } service
            || arena.LocalSoul is not { ParticipatesInDanmaku: true } soul
            || !GodotObject.IsInstanceValid(soul.Node)
            || !_sendWindow.TryStart(now, out var sequence))
            return;

        var position = soul.Node.Position;
        service.SendMessage(new DanmakuSoulPositionMessage
        {
            Phase = phase,
            Sequence = sequence,
            PositionX = position.X,
            PositionY = position.Y,
            ShrinkHundredths = DanmakuShrinkPowerScaling.QuantizeHundredths(soul.ArenaShrinkFraction),
        });
    }

    private static void OnMessageReceived(DanmakuSoulPositionMessage message, ulong senderId)
    {
        if (_tree == null || _arena is not { } arena || _phase != message.Phase
            || DanmakuPhase.CurrentId != message.Phase || !ReferenceEquals(arena, DanmakuArenaHost.Arena)
            || _registeredNetService?.NetId == senderId
            || message.Sequence <= ReceivedSequences.GetValueOrDefault(senderId)
            || !float.IsFinite(message.PositionX) || !float.IsFinite(message.PositionY))
            return;

        var player = CombatManager.Instance?.DebugOnlyGetState()?.Players.FirstOrDefault(p => p.NetId == senderId);
        var soul = arena.TryGetSoulForPlayer(player);
        if (soul is not { IsNetworkDisplayEnabled: true } || !GodotObject.IsInstanceValid(soul.Node))
            return;

        ReceivedSequences[senderId] = message.Sequence;
        soul.SetNetworkTargetPosition(new Vector2(message.PositionX, message.PositionY));
        soul.SetNetworkDisplayShrinkFraction(message.ShrinkHundredths / 100f);
    }
}
