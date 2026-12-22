using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>客户端向主机请求。主机确认当前阶段的唯一一次公共时停。</summary>
internal struct DanmakuTimeStopBeginMessage : INetMessage, IPacketSerializable
{
    internal DanmakuNetworkPhaseId Phase;
    internal bool Confirmed;

    public readonly bool ShouldBroadcast => false;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteBool(Confirmed);
    }

    public void Deserialize(PacketReader reader)
    {
        Phase = reader.Read<DanmakuNetworkPhaseId>();
        Confirmed = reader.ReadBool();
    }
}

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

    private sealed class Clock
    {
        internal Phase Phase;
        internal float Remaining;
    }

    private static Clock Timer => SoulSimulation.State<Clock>();
    private static ulong _lastTickMsec;
    private static Callable? _processFrameCallable;
    private static Binding? _binding;
    private static PendingActivation? _pending;
    private static DanmakuNetworkPhase? _owner;
    private static DanmakuArena? _frozenArena;
    private static SceneTree? _pausedTree;
    private static bool _changedTreePause;
    private static readonly List<(Control Node, Node.ProcessModeEnum Mode)> SoulModes = [];

    internal static bool IsActive => Timer.Phase != Phase.None;

    /// <summary>仅 Freedom 阶段允许青魂移动。</summary>
    internal static bool AllowsSoulMovement => Timer.Phase == Phase.Freedom;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += room =>
        {
            if (room.CombatState is { } combat)
                DanmakuNetworkPhase.End(combat);
        };
        EnsureNetHandlerRegistered();
    }

    internal static void EnsureNetHandlerRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(_binding?.Service, service))
            return;

        if (_binding != null)
            ClearNetHandlerBinding();
        if (service is not { IsConnected: true } || !service.Type.IsMultiplayer())
            return;

        var binding = new Binding(service);
        _binding = binding;
        service.RegisterMessageHandler<DanmakuTimeStopBeginMessage>(binding.OnMessage);
        service.Disconnected += binding.OnDisconnected;
    }

    internal static void ClearNetHandlerBinding()
    {
        if (_binding is { } binding)
        {
            _binding = null;
            binding.Service.UnregisterMessageHandler<DanmakuTimeStopBeginMessage>(binding.OnMessage);
            binding.Service.Disconnected -= binding.OnDisconnected;
        }

        _pending = null;
        ForceEnd();
    }

    internal static void OnArenaReady(DanmakuArena arena)
    {
        if (DanmakuNetworkPhase.Current is not { } phase)
            return;

        phase.Arena = arena;
        EnsureNetHandlerRegistered();
        TryApplyPending(phase);
    }

    internal static void OnArenaDetached(DanmakuArena arena)
    {
        if (ReferenceEquals(_frozenArena, arena))
            ForceEnd();
    }

    internal static void OnPhaseEnded(DanmakuNetworkPhase phase)
    {
        if (_pending is { } pending && ReferenceEquals(phase.Combat, pending.Combat) && phase.Id == pending.Id)
            _pending = null;
        if (ReferenceEquals(_owner, phase))
            ForceEnd();
    }

    internal static void TryBeginFromLocal()
    {
        if (SoulSimulation.Practice is { } preview)
        {
            // Local presentation only. Never change SceneTree.Paused, the network
            // phase or process modes of the players in the paused fight.
            DanmakuCyanSoulGameplay.ApplyTimeStopCharge();
            StartIntro(preview.Soul.GetGlobalHitboxCenter());
            return;
        }

        if (DanmakuNetworkPhase.Current is not { } phase || !CanStart(phase) || DanmakuArenaHost.IsOverlayBlocking())
            return;

        EnsureNetHandlerRegistered();
        var service = RunManager.Instance?.NetService;
        if (service?.Type.IsMultiplayer() != true)
        {
            StartConfirmed(phase);
        }
        else if (_binding?.Service is { IsConnected: true } connected)
        {
            if (connected.Type == NetGameType.Host)
                ConfirmOnHost(phase, connected, connected.NetId);
            else
                connected.SendMessage(new DanmakuTimeStopBeginMessage { Phase = phase.Id });
        }
    }

    private static bool CanStart(DanmakuNetworkPhase phase) =>
        !IsActive && !phase.TimeStopAccepted && DanmakuCyanSoulGameplay.IsActive
        && !DanmakuDeathPresentationGate.IsBlocking && !DanmakuDeathHandler.IsAwaitingAllDeathDecision
        && phase.Arena is { } arena && DanmakuArenaHost.IsArenaOpen(arena)
        && Engine.GetMainLoop() is SceneTree;

    private static void OnBeginMessage(INetGameService service, DanmakuTimeStopBeginMessage message, ulong sender)
    {
        if (message.Confirmed)
        {
            if (service is not INetClientGameService { NetClient: { } client } || sender != client.HostNetId)
                return;
        }
        else if (service.Type != NetGameType.Host)
        {
            return;
        }

        if (CombatManager.Instance?.DebugOnlyGetState() is not { } combat
            || (!message.Confirmed && !IsEligiblePlayer(combat, sender)))
            return;

        var phase = DanmakuNetworkPhase.Current;
        var matches = phase != null && phase.Id == message.Phase;
        if (!matches && !DanmakuNetworkPhase.CanReceiveNext(combat, message.Phase))
            return;
        if (matches && phase!.TimeStopAccepted)
            return;

        // 允许同一阶段的合法消息先于本机开框。只保留当前或紧接着的阶段。
        if (_pending is not { } pending || pending.Id != message.Phase || !ReferenceEquals(pending.Combat, combat))
            _pending = new PendingActivation(combat, message.Phase, sender, message.Confirmed);

        if (matches)
            TryApplyPending(phase!);
    }

    private static void TryApplyPending(DanmakuNetworkPhase phase)
    {
        if (_pending is not { } pending || pending.Id != phase.Id || !ReferenceEquals(pending.Combat, phase.Combat)
            || phase.Arena == null || _binding?.Service is not { IsConnected: true } service)
            return;

        _pending = null;
        if (!CanStart(phase))
            return;

        if (pending.Confirmed)
            StartConfirmed(phase);
        else
            ConfirmOnHost(phase, service, pending.Sender);
    }

    private static bool IsEligiblePlayer(ICombatState combat, ulong playerId) =>
        combat.Players.Any(player => player.NetId == playerId && !player.Creature.IsDead);

    private static void ConfirmOnHost(DanmakuNetworkPhase phase, INetGameService service, ulong caster)
    {
        if (!IsEligiblePlayer(phase.Combat, caster)
            || (caster != service.NetId && RunManager.Instance?.RunLobby is { } lobby && !lobby.PlayerIds.Contains(caster))
            || phase.Arena?.TryGetSoulForPlayer(phase.Combat.Players.FirstOrDefault(player => player.NetId == caster))
                is not { ParticipatesInDanmaku: true }
            || !CanStart(phase))
            return;

        StartConfirmed(phase);
        service.SendMessage(new DanmakuTimeStopBeginMessage { Phase = phase.Id, Confirmed = true });
    }

    private static void StartConfirmed(DanmakuNetworkPhase phase)
    {
        if (Engine.GetMainLoop() is not SceneTree tree || phase.Arena is not { } arena)
            return;

        phase.TimeStopAccepted = true;
        DanmakuCyanSoulGameplay.ApplyTimeStopCharge();
        _owner = phase;
        _frozenArena = arena;
        _lastTickMsec = 0;
        _pausedTree = tree;
        _changedTreePause = !tree.Paused;
        if (_changedTreePause)
            tree.Paused = true;

        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            SoulModes.Add((soul.Node, soul.Node.ProcessMode));
            soul.Node.ProcessMode = Node.ProcessModeEnum.Always;
        }

        SetFrameSignalConnected(tree, true);
        StartIntro(arena.LocalSoul?.GetGlobalHitboxCenter() ?? tree.Root.GetVisibleRect().Size * 0.5f);
    }

    private static void StartIntro(Vector2 center)
    {
        Timer.Phase = Phase.Intro;
        Timer.Remaining = DanmakuTimeStopFx.IntroSeconds;
        try
        {
            DanmakuTimeStopSounds.PlayTimeStop();
            DanmakuTimeStopFx.BeginIntro(center);
            DanmakuCyanSoulGameplay.BeginTimeStopIntroGhosts();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"时停演出启动失败：{ex}");
        }
    }

    internal static void ForceEnd()
    {
        if (IsActive)
            EndInternal();
    }

    private static void EnterFreedom()
    {
        if (Timer.Phase != Phase.Intro)
            return;

        Timer.Phase = Phase.Freedom;
        Timer.Remaining = DefaultDurationSeconds;
        DanmakuCyanSoulGameplay.ClearTimeStopIntroGhosts();
        DanmakuTimeStopFx.EnterHoldGray();
    }

    private static void EndInternal()
    {
        Timer.Phase = Phase.None;
        Timer.Remaining = 0f;
        if (!SoulSimulation.IsPractice) RestoreBattle();
        DanmakuCyanSoulGameplay.ClearTimeStopIntroGhosts();
        DanmakuTimeStopFx.End();
    }

    private static void RestoreBattle()
    {
        var tree = _pausedTree;
        _pausedTree = null;
        _owner = null;
        _frozenArena = null;
        if (GodotObject.IsInstanceValid(tree))
        {
            SetFrameSignalConnected(tree!, false);
            if (_changedTreePause)
                tree!.Paused = false;
        }
        _changedTreePause = false;

        foreach (var (node, mode) in SoulModes)
        {
            if (GodotObject.IsInstanceValid(node) && node.ProcessMode == Node.ProcessModeEnum.Always)
                node.ProcessMode = mode;
        }
        SoulModes.Clear();
    }

    private static void OnProcessFrameSignal()
    {
        if (!IsActive)
            return;
        if (!ReferenceEquals(_owner, DanmakuNetworkPhase.Current)
            || _frozenArena is not { } arena || !DanmakuArenaHost.IsArenaOpen(arena))
        {
            ForceEnd();
            return;
        }

        EnsureNetHandlerRegistered();
        if (!IsActive)
            return;

        var now = Time.GetTicksMsec();
        var delta = _lastTickMsec == 0
            ? 1.0 / 60.0
            : Math.Min(0.1, (now - _lastTickMsec) / 1000.0);
        _lastTickMsec = now;
        if (StrControlsPanel.IsOpen && RunManager.Instance?.IsPaused == true) return;
        Advance(arena, delta);
    }

    internal static void Advance(DanmakuArena arena, double delta)
    {
        try
        {
            DanmakuTimeStopFx.Tick((float)delta);
            if (SoulSimulation.IsPractice || !StrControlsPanel.IsOpen)
                TickSoulsDuringTimeStop(arena, delta);
            Timer.Remaining -= (float)delta;
            if (Timer.Phase == Phase.Intro)
            {
                DanmakuCyanSoulGameplay.TickTimeStopIntroGhosts((float)delta);
                if (Timer.Remaining <= 0f)
                    EnterFreedom();
            }
            else
            {
                if (!SoulSimulation.IsPractice) DanmakuSoulPositionSync.TickWhileTimeStopped(delta);
                if (Timer.Remaining <= 0f)
                    EndInternal();
            }
        }
        catch (Exception ex)
        {
            ForceEnd();
            MainFile.Logger.Error($"时停提前结束：{ex}");
        }
    }

    private static void TickSoulsDuringTimeStop(DanmakuArena arena, double delta)
    {
        foreach (var soul in arena.Souls)
        {
            if (!soul.ParticipatesInDanmaku || !soul.IsBoundToLocalPlayer())
                continue;

            if (DanmakuGreenSoulGameplay.IsActive)
                soul.SnapToPlayableCenter();
            else if (DanmakuBlueSoulGameplay.IsActive)
                DanmakuBlueSoulGameplay.Tick(soul, delta);
            else if (DanmakuCyanSoulGameplay.IsActive)
                DanmakuCyanSoulGameplay.Tick(soul, delta);
            else if (DanmakuOrangeSoulGameplay.IsActive)
                DanmakuOrangeSoulGameplay.Tick(soul, delta);
            else
                soul.TickMovementDuringTimeStop(delta);
        }
    }

    private static void SetFrameSignalConnected(SceneTree tree, bool connected)
    {
        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

        if (connected)
        {
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
        }
        else if (tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
        {
            tree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
        }
    }

    private readonly record struct PendingActivation(ICombatState Combat, DanmakuNetworkPhaseId Id, ulong Sender, bool Confirmed);

    private sealed class Binding(INetGameService service)
    {
        internal INetGameService Service { get; } = service;

        internal void OnMessage(DanmakuTimeStopBeginMessage message, ulong sender)
        {
            if (ReferenceEquals(_binding, this) && ReferenceEquals(RunManager.Instance?.NetService, Service)
                && Service.IsConnected)
                OnBeginMessage(Service, message, sender);
        }

        internal void OnDisconnected(NetErrorInfo _)
        {
            if (ReferenceEquals(_binding, this))
                ClearNetHandlerBinding();
        }
    }
}
