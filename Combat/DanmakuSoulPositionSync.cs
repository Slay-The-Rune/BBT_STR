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
        service.RegisterMessageHandler<DanmakuRoomExitMessage>(binding.OnRoomExit);
        service.RegisterMessageHandler<DanmakuParkedSoulSwitchMessage>(binding.OnParkedSwitch);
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
        binding.Service.UnregisterMessageHandler<DanmakuRoomExitMessage>(binding.OnRoomExit);
        binding.Service.UnregisterMessageHandler<DanmakuParkedSoulSwitchMessage>(binding.OnParkedSwitch);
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

    // Menus stop the visual position stream. Reliable room exits still belong to the combat phase.
    internal static void SendRoomExit(DanmakuArena arena, Vector2 roomPoint)
    {
        if (DanmakuNetworkPhase.Current is { } phase && ReferenceEquals(GetActiveArena(phase), arena)
            && _binding?.Service is { IsConnected: true } service)
            service.SendMessage(new DanmakuRoomExitMessage(phase.Id, roomPoint.X, roomPoint.Y));
    }

    internal static void ApplyRoomExits(DanmakuCelesteRoomHost room)
    {
        if (_binding is { } binding && DanmakuNetworkPhase.Current is { } phase)
            binding.ApplyRoomExits(room, phase);
    }

    internal static void BroadcastParkedSwitch(bool controlsRightHalf)
    {
        EnsureNetHandlerRegistered();
        if (_binding?.Service is { IsConnected: true } service
            && RunManager.Instance.DebugOnlyGetState() is { } run)
            service.SendMessage(new DanmakuParkedSoulSwitchMessage(run.RunLocation, controlsRightHalf));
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

        var position = DanmakuCelesteRoomHost.Active is { } room
            ? localSoul.GetTrailSampleCenter() / room.Scale
            : localSoul.PositionForNetwork();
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
            ControlsRightHalf = localSoul.ControlsRightHalf,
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
        if (DanmakuCelesteRoomHost.Active is { } room)
            position = position * room.Scale - (soul.GetTrailSampleCenter() - soul.Node.Position);
        soul.SetNetworkTargetPosition(position);
        soul.SetControlledHalf(message.ControlsRightHalf);
        soul.SetNetworkDisplayShrinkFraction(message.ShrinkHundredths / 100f);
    }

    private sealed class Binding(INetGameService service)
    {
        internal INetGameService Service { get; } = service;
        private readonly Dictionary<ulong, (ICombatState Combat, DanmakuRoomExitMessage Exit)> _roomExits = [];

        internal void OnMessage(DanmakuSoulPositionMessage message, ulong sender)
        {
            if (IsCurrent())
                OnMessageReceived(message, sender);
        }

        internal void OnRoomExit(DanmakuRoomExitMessage message, ulong sender)
        {
            if (!IsCurrent() || sender == Service.NetId
                || CombatManager.Instance?.DebugOnlyGetState() is not { } combat
                || !combat.Players.Any(p => p.NetId == sender && p.Creature.IsAlive)
                || (DanmakuNetworkPhase.Current?.Id != message.Phase
                    && !DanmakuNetworkPhase.CanReceiveNext(combat, message.Phase)))
                return;

            _roomExits[sender] = (combat, message);
        }

        internal void ApplyRoomExits(DanmakuCelesteRoomHost room, DanmakuNetworkPhase phase)
        {
            if (_roomExits.Count == 0) return;
            foreach (var (sender, pending) in _roomExits.ToArray())
            {
                var exit = pending.Exit;
                if (ReferenceEquals(pending.Combat, phase.Combat))
                {
                    if (exit.Phase == phase.Id)
                        room.ConfirmPeerExit(sender, new Vector2(exit.X, exit.Y));
                    else if (DanmakuNetworkPhase.CanReceiveNext(phase.Combat, exit.Phase))
                        continue;
                }
                _roomExits.Remove(sender);
            }
        }

        internal void OnParkedSwitch(DanmakuParkedSoulSwitchMessage message, ulong sender)
        {
            if (!IsCurrent() || sender == Service.NetId || RunManager.Instance.DebugOnlyGetState()?.RunLocation != message.Location
                || DanmakuArenaHost.Arena is not { SplitSouls: { DeathPlayback: null } } arena
                || arena.TryGetSoulForNetId(sender) is not { ParticipatesInDanmaku: true } soul)
                return;

            soul.SetControlledHalf(message.ControlsRightHalf);
        }

        private bool IsCurrent() => ReferenceEquals(_binding, this)
            && ReferenceEquals(RunManager.Instance?.NetService, Service) && Service.IsConnected;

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
