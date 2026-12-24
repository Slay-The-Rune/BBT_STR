using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>客户端向主机请求。主机确认当前阶段的唯一一次公共时停。</summary>
internal struct DanmakuTimeStopBeginMessage : INetMessage, IPacketSerializable
{
    internal DanmakuNetworkPhaseId Phase;
    internal bool Confirmed;
    internal float PearlFrame;

    public readonly bool ShouldBroadcast => false;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Phase);
        writer.WriteBool(Confirmed);
        writer.WriteFloat(PearlFrame);
    }

    public void Deserialize(PacketReader reader)
    {
        Phase = reader.Read<DanmakuNetworkPhaseId>();
        Confirmed = reader.ReadBool();
        PearlFrame = reader.ReadFloat();
    }
}

/// <summary>
/// 时停两段：
/// 1) Intro：播冲击特效，魂不可动，世界已冻；
/// 2) Freedom：可自由移动和斩击 <see cref="DefaultDurationSeconds"/> 秒。
/// <para>
/// 驱动用 <see cref="SceneTree.ProcessFrame"/>（暂停时仍会发），
/// 避免自定义 Node 子类在 mod 程序集触发 Godot/MonoMod JIT 异常。
/// </para>
/// </summary>
internal static class DanmakuTimeStopController
{
    internal const float DefaultDurationSeconds = 4f;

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
        internal Patterns.KnowledgeIaido? Lesson;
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
    private static ulong? _worldStoppedAt;
    private static double _worldPausedMs;
    private static readonly List<(Control Node, Node.ProcessModeEnum Mode)> SoulModes = [];

    internal static bool IsActive => Timer.Phase != Phase.None;

    // Absolute-time pattern schedules and invulnerability need the same pause as
    // delta-based motion. Input, effects, the transport and the editor use real time.
    internal static ulong WorldMsec => WorldTime(Time.GetTicksMsec());
    internal static ulong WorldTime(ulong ticks)
    {
        var now = _worldStoppedAt ?? ticks;
        return now - Math.Min(now, (ulong)_worldPausedMs);
    }

    // Keep absolute schedules and invulnerability aligned with the partial
    // deltas consumed by cyan hitstop, without pausing the scene or transport.
    internal static void HoldWorldTime(float seconds) => _worldPausedMs += seconds * 1000d;

    /// <summary>仅 Freedom 阶段允许青魂移动。</summary>
    internal static bool AllowsSoulMovement => Timer.Phase == Phase.Freedom && Timer.Lesson == null;
    internal static float SecondsLeft => AllowsSoulMovement ? Timer.Remaining : 0;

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
        service.RegisterMessageHandler<CyanCutMessage>(binding.OnCut);
        service.Disconnected += binding.OnDisconnected;
    }

    internal static void ClearNetHandlerBinding()
    {
        if (_binding is { } binding)
        {
            _binding = null;
            binding.Service.UnregisterMessageHandler<DanmakuTimeStopBeginMessage>(binding.OnMessage);
            binding.Service.UnregisterMessageHandler<CyanCutMessage>(binding.OnCut);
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

    internal static void OnPracticeTargetsReady(DanmakuArena arena)
    {
        if (DanmakuNetworkPhase.Current is { } phase && ReferenceEquals(phase.Arena, arena))
            TryApplyPending(phase);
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
            StartIntro(preview.Arena, preview.Soul.GetGlobalHitboxCenter());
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
                connected.SendMessage(new DanmakuTimeStopBeginMessage
                    { Phase = phase.Id, PearlFrame = phase.Arena?.BulletField.PracticeTargets?.Frame ?? -1 });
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
            _pending = new PendingActivation(combat, message.Phase, sender, message.Confirmed, message.PearlFrame);

        if (matches)
            TryApplyPending(phase!);
    }

    private static void TryApplyPending(DanmakuNetworkPhase phase)
    {
        if (_pending is not { } pending || pending.Id != phase.Id || !ReferenceEquals(pending.Combat, phase.Combat)
            || phase.Arena == null || _binding?.Service is not { IsConnected: true } service)
            return;

        // A fast peer can be in the attack while this arena is still playing its
        // opening. Wait for all pearl IDs before freezing the authoritative frame.
        if (pending.PearlFrame >= 0 && phase.Arena.BulletField.PracticeTargets == null) return;
        _pending = null;
        if (!CanStart(phase))
            return;

        if (pending.Confirmed)
            StartConfirmed(phase, pending.PearlFrame);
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

        var frame = phase.Arena.BulletField.PracticeTargets?.Frame ?? -1;
        StartConfirmed(phase, frame);
        service.SendMessage(new DanmakuTimeStopBeginMessage { Phase = phase.Id, Confirmed = true, PearlFrame = frame });
    }

    internal static bool BeginLesson(DanmakuArena arena, Patterns.KnowledgeIaido lesson)
    {
        if (IsActive || SoulSimulation.IsPractice || DanmakuNetworkPhase.Current is not { } phase ||
            phase.TimeStopAccepted || !ReferenceEquals(phase.Arena, arena) || !DanmakuArenaHost.IsArenaOpen(arena))
            return false;
        Timer.Lesson = lesson;
        DanmakuSoulColorOverride.Activate(DanmakuSoulColor.Cyan);
        BBT_STR.Achievements.StrAchievementTracker.NotifySoulColorInUse();
        StartConfirmed(phase);
        return IsActive;
    }

    internal static void CancelLesson(Patterns.KnowledgeIaido lesson)
    {
        if (ReferenceEquals(Timer.Lesson,lesson)) ForceEnd();
    }

    private static void StartConfirmed(DanmakuNetworkPhase phase, float pearlFrame = -1)
    {
        if (Engine.GetMainLoop() is not SceneTree tree || phase.Arena is not { } arena)
            return;

        phase.TimeStopAccepted = true;
        arena.BulletField.SamplePracticeTargets(pearlFrame, freeze: true);
        _owner = phase;
        _frozenArena = arena;
        _lastTickMsec = 0;
        _pausedTree = tree;
        _worldStoppedAt = Time.GetTicksMsec();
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

        tree.Root.FocusExited += DanmakuCyanSoulGameplay.CancelAim;
        SetFrameSignalConnected(tree, true);
        StartIntro(arena, arena.LocalSoul?.GetGlobalHitboxCenter() ?? tree.Root.GetVisibleRect().Size * 0.5f);
    }

    private static void StartIntro(DanmakuArena arena, Vector2 center)
    {
        Timer.Phase = Phase.Intro;
        Timer.Remaining = DanmakuTimeStopFx.IntroSeconds;
        try
        {
            if (Timer.Lesson is { } lesson)
            {
                lesson.Begin();
                DanmakuTimeStopSounds.Begin();
                DanmakuTimeStopFx.BeginIntro(center, timed:false);
                return;
            }
            DanmakuCyanSoulGameplay.Begin(arena);
            DanmakuTimeStopSounds.Begin();
            DanmakuTimeStopFx.BeginIntro(center);
            DanmakuCyanSoulGameplay.TickFrozen(arena, 0, false, 0, 1);
        }
        catch (Exception ex)
        {
            ForceEnd();
            MainFile.Logger.Error($"时停演出启动失败：{ex}");
        }
    }

    internal static void ForceEnd()
    {
        if (IsActive)
            EndInternal(cancelled: true);
    }

    private static void EnterFreedom()
    {
        if (Timer.Phase != Phase.Intro)
            return;

        Timer.Phase = Phase.Freedom;
        Timer.Remaining = DefaultDurationSeconds;
        DanmakuTimeStopFx.EnterHoldGray();
    }

    private static void EndInternal(bool cancelled = false)
    {
        Timer.Phase = Phase.None;
        Timer.Remaining = 0f;
        if (!SoulSimulation.IsPractice) RestoreBattle();
        DanmakuTimeStopSounds.End();
        if (Timer.Lesson is { } lesson)
        {
            Timer.Lesson = null;
            lesson.End(cancelled);
        }
        else DanmakuCyanSoulGameplay.End(cancelled);
        DanmakuTimeStopFx.End();
    }

    private static void RestoreBattle()
    {
        if (_worldStoppedAt is ulong start)
        {
            _worldPausedMs += Time.GetTicksMsec() - start;
            _worldStoppedAt = null;
        }
        var tree = _pausedTree;
        _pausedTree = null;
        _owner = null;
        _frozenArena = null;
        if (GodotObject.IsInstanceValid(tree))
        {
            tree!.Root.FocusExited -= DanmakuCyanSoulGameplay.CancelAim;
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
        // Pausing the scene can suspend NRun._Process, which normally pumps transport.
        // Keep reliable cut requests, confirmations and disconnects flowing exactly once.
        if (_binding?.Service is { IsConnected: true } service && NRun.Instance is { } run && !run.CanProcess())
        {
            try { service.Update(); }
            catch
            {
                ForceEnd();
                throw;
            }
        }
        if (!IsActive) return;
        Advance(arena, delta);
    }

    internal static void Advance(DanmakuArena arena, double delta)
    {
        try
        {
            var blocked = !SoulSimulation.IsPractice && (StrControlsPanel.IsOpen ||
                DanmakuArenaHost.IsOverlayBlocking() || RunManager.Instance?.IsPaused == true);
            if (blocked && (_binding == null || Timer.Lesson != null)) delta = 0;
            DanmakuTimeStopFx.Tick((float)delta, blocked);
            var intro = Timer.Phase == Phase.Intro ? 1 - Timer.Remaining / DanmakuTimeStopFx.IntroSeconds : 1;
            if (Timer.Lesson is { } lesson)
            {
                if (Timer.Phase == Phase.Intro)
                {
                    Timer.Remaining -= (float)delta;
                    if (Timer.Remaining <= 0)
                    {
                        Timer.Phase = Phase.Freedom;
                        Timer.Remaining = 0;
                        DanmakuTimeStopFx.EnterHoldGray();
                    }
                }
                // An unanswered tutorial has no deadline. Pause the charge with
                // the menu, but keep pumping reliable messages from the party.
                if (lesson.Tick((float)delta,blocked,intro)) EndInternal();
                return;
            }
            var left = Timer.Phase == Phase.Intro ? 1 : Timer.Remaining / DefaultDurationSeconds;
            DanmakuCyanSoulGameplay.TickFrozen(arena, (float)delta, blocked, intro, left);
            if (blocked && _binding == null) return;
            Timer.Remaining -= (float)delta;
            if (Timer.Phase == Phase.Intro)
            {
                if (Timer.Remaining <= 0.00001f)
                    EnterFreedom();
            }
            else if (Timer.Remaining <= 0.00001f)
                EndInternal();
            else
                DanmakuCyanSoulGameplay.Cuts?.Sounds.Countdown(Timer.Remaining);
        }
        catch (Exception ex)
        {
            ForceEnd();
            MainFile.Logger.Error($"时停提前结束：{ex}");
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

    private readonly record struct PendingActivation(ICombatState Combat, DanmakuNetworkPhaseId Id, ulong Sender,
        bool Confirmed, float PearlFrame);

    private sealed class Binding(INetGameService service)
    {
        internal INetGameService Service { get; } = service;

        internal void OnCut(CyanCutMessage message, ulong sender)
        {
            if (ReferenceEquals(_binding, this) && ReferenceEquals(RunManager.Instance?.NetService, Service)
                && !SoulSimulation.IsPractice)
                DanmakuCyanSoulGameplay.Cuts?.Receive(Service, message, sender);
        }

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
