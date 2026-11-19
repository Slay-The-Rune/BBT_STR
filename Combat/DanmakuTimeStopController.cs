using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 时停两段：
/// 1) Intro：播冲击特效，魂不可动，世界已冻；
/// 2) Freedom：灰滤（挖洞除外）保留，魂可自由活动 <see cref="DefaultDurationSeconds"/>。
/// <para>
/// 驱动用 <see cref="SceneTree.ProcessFrame"/>（暂停时仍会发），
/// 避免自定义 Node 子类在 mod 程序集触发 Godot/MonoMod JIT 异常。
/// </para>
/// </summary>
internal static class DanmakuTimeStopController
{
    internal const float DefaultDurationSeconds = 1.8f;

    private enum Phase
    {
        None,
        Intro,
        Freedom,
    }

    private static Phase _phase;
    private static bool _treeWasPaused;
    private static bool _fieldWasPaused;
    private static float _freedomRemaining;
    private static ulong _lastTickMsec;
    private static Callable? _processFrameCallable;
    private static INetGameService? _registeredNetService;
    private static SceneTree? _pausedTree;
    private static DanmakuArena? _arena;
    private static DanmakuPhaseId? _activeId;
    private static DanmakuTimeStopBeginMessage? _pendingStart;
    private static readonly Dictionary<Control, Node.ProcessModeEnum> OriginalProcessModes = [];

    internal static bool IsActive => _phase != Phase.None;

    /// <summary>仅 Freedom 阶段允许青魂移动。</summary>
    internal static bool AllowsSoulMovement => _phase == Phase.Freedom;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += _ => ClearPhase();
        EnsureNetHandlerRegistered();
    }

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _registeredNetService))
            return;

        ClearNetHandlerBinding();
        if (service == null || !service.Type.IsMultiplayer())
            return;

        service.RegisterMessageHandler<DanmakuTimeStopBeginMessage>(OnBeginMessage);
        service.Disconnected += OnDisconnected;
        _registeredNetService = service;
    }

    internal static void ClearNetHandlerBinding()
    {
        if (_registeredNetService is { } service)
        {
            service.UnregisterMessageHandler<DanmakuTimeStopBeginMessage>(OnBeginMessage);
            service.Disconnected -= OnDisconnected;
            _registeredNetService = null;
        }
        ClearPhase();
    }

    internal static void RequestFromLocal(DanmakuSoul soul)
    {
        if (DanmakuPhase.CurrentId is not { } phase || !soul.IsBoundToLocalPlayer()
            || soul.BoundPlayerNetId is not ulong netId || !CanActivate(phase, netId))
            return;

        var message = new DanmakuTimeStopBeginMessage { PhaseId = phase, Activator = netId };
        if (RunManager.Instance?.NetService.Type.IsMultiplayer() != true)
        {
            BeginAccepted(message, soul.GetGlobalHitboxCenter());
            return;
        }

        EnsureNetHandlerRegistered();
        if (_registeredNetService is not { IsConnected: true } service || service.NetId != netId)
            return;

        if (service.Type == NetGameType.Host)
            AcceptAsHost(service, message);
        else if (service.Type == NetGameType.Client)
            service.SendMessage(message);
    }

    private static void OnBeginMessage(DanmakuTimeStopBeginMessage message, ulong senderId)
    {
        if (_registeredNetService is not { IsConnected: true } service)
            return;

        var fromHost = service is INetClientGameService client && client.NetClient?.HostNetId == senderId;
        var fromPlayer = service.Type == NetGameType.Host && senderId == message.Activator;
        if ((fromHost || fromPlayer) && DanmakuPhase.CanReceive(message.PhaseId)
            && CombatManager.Instance?.DebugOnlyGetState()?.Players.Any(p => p.NetId == message.Activator && !p.Creature.IsDead) == true
            && _pendingStart?.PhaseId != message.PhaseId)
        {
            _pendingStart = message;
            OnArenaReady();
        }
    }

    internal static void OnArenaReady()
    {
        if (_pendingStart is not { } message)
            return;

        if (!DanmakuPhase.CanReceive(message.PhaseId))
        {
            _pendingStart = null;
            return;
        }

        if (CanActivate(message.PhaseId, message.Activator))
        {
            _pendingStart = null;
            if (_registeredNetService is { Type: NetGameType.Host } host)
                AcceptAsHost(host, message);
            else
                BeginAccepted(message);
        }
    }

    private static void AcceptAsHost(INetGameService service, DanmakuTimeStopBeginMessage message)
    {
        if (!CanActivate(message.PhaseId, message.Activator))
            return;

        BeginAccepted(message);
        service.SendMessage(message);
    }

    private static bool CanActivate(DanmakuPhaseId phase, ulong netId)
    {
        if (IsActive || DanmakuPhase.CurrentId != phase || !DanmakuCyanSoulGameplay.IsActive
            || DanmakuCyanSoulGameplay.Charges <= 0 || DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            return false;

        var combat = CombatManager.Instance?.DebugOnlyGetState();
        return combat?.Players.Any(p => p.NetId == netId && !p.Creature.IsDead) == true
            && DanmakuArenaHost.AreSoulsReady && Engine.GetMainLoop() is SceneTree;
    }

    private static void BeginAccepted(DanmakuTimeStopBeginMessage message, Vector2? centerOverride = null)
    {
        if (DanmakuArenaHost.Arena is not { } arena || Engine.GetMainLoop() is not SceneTree tree)
            return;

        var centerGlobal = centerOverride ?? arena.LocalSoul?.GetGlobalHitboxCenter()
            ?? (NGame.Instance?.GetViewportRect().Size * 0.5f ?? new Vector2(960f, 540f));
        _arena = arena;
        _pausedTree = tree;
        _activeId = message.PhaseId;
        _phase = Phase.Intro;
        _freedomRemaining = DefaultDurationSeconds;
        _lastTickMsec = 0;
        _treeWasPaused = tree.Paused;
        _fieldWasPaused = arena.BulletField.IsSimulationPaused;
        try
        {
            arena.BulletField.PauseSimulation();
            DanmakuTimeStopSounds.PlayTimeStop();
            DanmakuTimeStopFx.BeginIntro(centerGlobal);
            DanmakuCyanSoulGameplay.BeginTimeStopIntroGhosts();

            foreach (var soul in arena.Souls)
            {
                if (!GodotObject.IsInstanceValid(soul.Node))
                    continue;

                OriginalProcessModes[soul.Node] = soul.Node.ProcessMode;
                soul.Node.ProcessMode = Node.ProcessModeEnum.Always;
            }

            _processFrameCallable ??= Callable.From(OnProcessFrameSignal);
            tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
            tree.Paused = true;
            DanmakuCyanSoulGameplay.ConsumeTimeStop();
        }
        catch
        {
            EndInternal();
            throw;
        }
    }

    private static void OnDisconnected(NetErrorInfo _) => ClearPhase();

    internal static void ClearPhase()
    {
        _pendingStart = null;
        ForceEnd();
    }

    internal static void ForceEnd()
    {
        if (IsActive)
            EndInternal();
    }

    private static void EnterFreedom()
    {
        if (_phase != Phase.Intro)
            return;

        _phase = Phase.Freedom;
        DanmakuCyanSoulGameplay.ClearTimeStopIntroGhosts();
        DanmakuTimeStopFx.EnterHoldGray();
    }

    private static void EndInternal()
    {
        if (!IsActive)
            return;

        _phase = Phase.None;
        _freedomRemaining = 0f;
        _activeId = null;
        DanmakuCyanSoulGameplay.ClearTimeStopIntroGhosts();

        if (_pausedTree is { } tree && GodotObject.IsInstanceValid(tree))
        {
            if (_processFrameCallable is { } callback && tree.IsConnected(SceneTree.SignalName.ProcessFrame, callback))
                tree.Disconnect(SceneTree.SignalName.ProcessFrame, callback);
            tree.Paused = _treeWasPaused;
        }
        _pausedTree = null;

        foreach (var (node, mode) in OriginalProcessModes)
        {
            if (GodotObject.IsInstanceValid(node))
                node.ProcessMode = mode;
        }
        OriginalProcessModes.Clear();
        if (!_fieldWasPaused && !DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            _arena?.BulletField.ResumeSimulation();
        _arena = null;
        DanmakuTimeStopFx.End();
    }

    private static void OnProcessFrameSignal()
    {
        if (!IsActive)
            return;

        if (_activeId is not { } id || !DanmakuPhase.OwnsPhase(id)
            || !ReferenceEquals(_arena, DanmakuArenaHost.Arena))
        {
            EndInternal();
            return;
        }

        var now = Time.GetTicksMsec();
        var delta = _lastTickMsec == 0
            ? 1.0 / 60.0
            : Math.Min(0.1, (now - _lastTickMsec) / 1000.0);
        _lastTickMsec = now;

        DanmakuTimeStopFx.Tick((float)delta);
        TickSoulsDuringTimeStop(delta);

        if (_phase == Phase.Intro)
        {
            DanmakuCyanSoulGameplay.TickTimeStopIntroGhosts((float)delta);
            if (DanmakuTimeStopFx.IsIntroComplete)
                EnterFreedom();
            return;
        }

        _freedomRemaining -= (float)delta;
        if (_freedomRemaining <= 0f)
            EndInternal();
    }

    private static void TickSoulsDuringTimeStop(double delta)
    {
        var arena = _arena;
        if (arena == null)
            return;

        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer()
                || !GodotObject.IsInstanceValid(soul.Node))
                continue;

            if (DanmakuGreenSoulGameplay.IsActive)
                soul.SnapToPlayableCenter();
            else if (DanmakuBlueSoulGameplay.IsActive)
                DanmakuBlueSoulGameplay.Tick(soul, delta);
            else if (DanmakuCyanSoulGameplay.IsActive)
                DanmakuCyanSoulGameplay.Tick(soul, delta);
            else
                soul.TickMovementDuringTimeStop(delta);
        }
    }

}
