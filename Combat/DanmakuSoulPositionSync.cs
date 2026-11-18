using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 多人弹幕阶段：本地 soul 广播位置，他人 soul 插值显示（不参与碰撞）。
/// </summary>
internal static class DanmakuSoulPositionSync
{
    private const ulong BroadcastIntervalMsec = 50;

    internal const float InterpolationSpeed = 18f;

    private static Binding? _binding;
    private static DanmakuNetworkPhase? _phase;
    private static Callable? _processFrameCallable;
    private static ulong _lastFrameTickMsec;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        EnsureNetHandlerRegistered();
    }

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_binding?.Service, service))
            return;

        // 位置帧会观察到运行中的联机服务替换，也一起更新时停处理器。
        DanmakuTimeStopController.EnsureNetHandlerRegistered();
        Unbind();
        if (service is not { IsConnected: true } || !service.Type.IsMultiplayer())
            return;

        var binding = new Binding(service);
        _binding = binding;
        service.RegisterMessageHandler<DanmakuSoulPositionMessage>(binding.OnMessage);
        service.Disconnected += binding.OnDisconnected;
    }

    internal static void ClearNetHandlerBinding()
    {
        End();
        Unbind();
    }

    private static void Unbind()
    {
        if (_binding is not { } binding)
            return;

        _binding = null;
        binding.Service.UnregisterMessageHandler<DanmakuSoulPositionMessage>(binding.OnMessage);
        binding.Service.Disconnected -= binding.OnDisconnected;
    }

    internal static void Begin(DanmakuArena arena)
    {
        if (DanmakuNetworkPhase.Current is not { } phase || !ReferenceEquals(phase.Arena, arena)
            || RunManager.Instance?.NetService.Type.IsMultiplayer() != true)
            return;

        EnsureNetHandlerRegistered();
        if (ReferenceEquals(_phase, phase))
            return;

        _phase = phase;
        SetFrameSignalConnected(true);
        BroadcastLocalPosition(phase, arena);
    }

    internal static void End()
    {
        _phase = null;
        SetFrameSignalConnected(false);
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (_phase is { } phase && ReferenceEquals(phase.Combat, room.CombatState))
            End();
    }

    private static DanmakuArena? GetActiveArena(DanmakuNetworkPhase? phase) =>
        phase != null && ReferenceEquals(phase, DanmakuNetworkPhase.Current)
        && phase.Arena is { } arena && DanmakuArenaHost.IsCurrentArena(arena) ? arena : null;

    private static void OnProcessFrameSignal()
    {
        var phase = _phase;
        if (phase == null || GetActiveArena(phase) is not { } arena)
        {
            End();
            return;
        }

        var now = Time.GetTicksMsec();
        var delta = _lastFrameTickMsec == 0
            ? 1.0 / 60.0
            : Math.Min(0.1, (now - _lastFrameTickMsec) / 1000.0);
        Tick(phase, arena, delta);
    }

    /// <summary>时停期间 SceneTree 暂停时由 Always 宿主调用。</summary>
    internal static void TickWhileTimeStopped(double delta)
    {
        if (_phase is { } phase && GetActiveArena(phase) is { } arena)
            Tick(phase, arena, delta);
    }

    private static void Tick(DanmakuNetworkPhase phase, DanmakuArena arena, double delta)
    {
        EnsureNetHandlerRegistered();
        _lastFrameTickMsec = Time.GetTicksMsec();
        foreach (var soul in arena.Souls)
        {
            if (soul.IsNetworkDisplayEnabled)
                soul.TickRemoteFrame(delta);
        }

        BroadcastLocalPosition(phase, arena);
    }

    private static void BroadcastLocalPosition(DanmakuNetworkPhase phase, DanmakuArena arena)
    {
        var now = Time.GetTicksMsec();
        if (phase.LastPositionSentMsec is ulong last && now - last < BroadcastIntervalMsec)
            return;

        var localSoul = arena.LocalSoul;
        if (_binding?.Service is not { IsConnected: true } service
            || localSoul == null || !localSoul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(localSoul.Node))
            return;

        // 分魂时保持左半 X 和右半 Y 的轴约定。
        var position = localSoul.RightHalf is { } right
            ? new Vector2(localSoul.Node.Position.X, right.Node.Position.Y)
            : localSoul.Node.Position;
        if (!position.IsFinite())
            return;

        var shrinkHundredths = (uint)Mathf.RoundToInt(
            Mathf.Clamp(localSoul.ArenaShrinkFraction, 0f, DanmakuSoul.MaxArenaShrinkFraction) * 100f);

        service.SendMessage(new DanmakuSoulPositionMessage
        {
            Phase = phase.Id,
            Sequence = phase.NextPositionSequence++,
            PositionX = position.X,
            PositionY = position.Y,
            ShrinkHundredths = shrinkHundredths,
        });
        phase.LastPositionSentMsec = now;
    }

    private static void OnMessageReceived(DanmakuSoulPositionMessage message, ulong senderId)
    {
        if (_phase is not { } phase || message.Phase != phase.Id || GetActiveArena(phase) is not { } arena
            || (_binding is { } binding && binding.Service.NetId == senderId))
            return;

        if (phase.ReceivedPositionSequences.TryGetValue(senderId, out var latest) && message.Sequence <= latest)
            return;

        var position = new Vector2(message.PositionX, message.PositionY);
        if (!position.IsFinite())
            return;

        var player = phase.Combat.Players.FirstOrDefault(p => p.NetId == senderId);
        var soul = arena.TryGetSoulForPlayer(player);
        if (player == null || soul == null || !soul.IsNetworkDisplayEnabled || !GodotObject.IsInstanceValid(soul.Node))
            return;

        phase.ReceivedPositionSequences[senderId] = message.Sequence;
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

    private sealed class Binding(INetGameService service)
    {
        internal INetGameService Service { get; } = service;

        internal void OnMessage(DanmakuSoulPositionMessage message, ulong sender)
        {
            if (ReferenceEquals(_binding, this) && ReferenceEquals(RunManager.Instance?.NetService, Service)
                && Service.IsConnected)
                OnMessageReceived(message, sender);
        }

        internal void OnDisconnected(NetErrorInfo _)
        {
            if (ReferenceEquals(_binding, this))
                Unbind();
        }
    }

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
