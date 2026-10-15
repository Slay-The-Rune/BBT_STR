using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>时停网络广播：任一端触发后全体进入同一段冻结。</summary>
internal struct DanmakuTimeStopBeginMessage : INetMessage, IPacketSerializable
{
    internal float DurationSeconds;

    public readonly bool ShouldBroadcast => true;

    public readonly bool ShouldBuffer => false;

    public readonly NetTransferMode Mode => NetTransferMode.Reliable;

    public readonly LogLevel LogLevel => LogLevel.Debug;

    public readonly void Serialize(PacketWriter writer) =>
        writer.WriteFloat(DurationSeconds);

    public void Deserialize(PacketReader reader) =>
        DurationSeconds = reader.ReadFloat();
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

    private static Phase _phase;
    private static bool _treeWasPaused;
    private static float _freedomRemaining;
    private static ulong _lastTickMsec;
    private static Callable? _processFrameCallable;
    private static INetGameService? _registeredNetService;

    internal static bool IsActive => _phase != Phase.None;

    /// <summary>仅 Freedom 阶段允许青魂移动。</summary>
    internal static bool AllowsSoulMovement => _phase == Phase.Freedom;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += _ => ForceEnd();
        EnsureNetHandlerRegistered();
    }

    internal static void EnsureNetHandlerRegistered() => TryRegisterNetHandler(force: false);

    internal static void ClearNetHandlerBinding() => _registeredNetService = null;

    internal static bool TryBeginFromLocal(Vector2 centerGlobal, float freedomSeconds = DefaultDurationSeconds)
    {
        if (IsActive)
            return false;

        if (IsMultiplayer())
        {
            EnsureNetHandlerRegistered();
            RunManager.Instance?.NetService.SendMessage(
                new DanmakuTimeStopBeginMessage { DurationSeconds = freedomSeconds });
        }

        BeginInternal(centerGlobal, freedomSeconds);
        return true;
    }

    private static void OnBeginMessage(DanmakuTimeStopBeginMessage message, ulong _)
    {
        if (IsActive)
            return;

        DanmakuCyanSoulGameplay.NotifyRemoteTimeStopConsumed();
        var center = DanmakuArenaHost.Arena?.LocalSoul?.GetGlobalHitboxCenter()
                     ?? (NGame.Instance?.GetViewportRect().Size * 0.5f ?? new Vector2(960f, 540f));
        BeginInternal(center, message.DurationSeconds > 0f ? message.DurationSeconds : DefaultDurationSeconds);
    }

    private static void BeginInternal(Vector2 centerGlobal, float freedomSeconds)
    {
        if (IsActive)
            return;

        _phase = Phase.Intro;
        _freedomRemaining = Mathf.Max(0.35f, freedomSeconds);
        _lastTickMsec = 0;

        DanmakuArenaHost.Arena?.BulletField.PauseSimulation();
        DanmakuTimeStopSounds.PlayTimeStop();
        DanmakuTimeStopFx.BeginIntro(centerGlobal);
        DanmakuCyanSoulGameplay.BeginTimeStopIntroGhosts();

        RaiseSoulsProcessMode(always: true);
        SetFrameSignalConnected(true);

        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree != null)
        {
            _treeWasPaused = tree.Paused;
            tree.Paused = true;
        }
    }

    internal static void ForceEnd()
    {
        if (!IsActive)
        {
            SetFrameSignalConnected(false);
            DanmakuTimeStopFx.End();
            return;
        }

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
        SetFrameSignalConnected(false);
        DanmakuCyanSoulGameplay.ClearTimeStopIntroGhosts();

        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree != null)
            tree.Paused = _treeWasPaused;

        RaiseSoulsProcessMode(always: false);
        DanmakuArenaHost.Arena?.BulletField.ResumeSimulation();
        DanmakuTimeStopFx.End();
    }

    private static void OnProcessFrameSignal()
    {
        if (!IsActive)
            return;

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

        DanmakuSoulPositionSync.TickWhileTimeStopped(delta);

        _freedomRemaining -= (float)delta;
        if (_freedomRemaining <= 0f)
            EndInternal();
    }

    private static void TickSoulsDuringTimeStop(double delta)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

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

    private static void SetFrameSignalConnected(bool connected)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree == null)
            return;

        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

        if (connected)
        {
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
            return;
        }

        if (tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            tree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }

    private static void RaiseSoulsProcessMode(bool always)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var mode = always ? Node.ProcessModeEnum.Always : Node.ProcessModeEnum.Inherit;
        foreach (var soul in arena.Souls)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.Node.ProcessMode = mode;
        }
    }

    private static bool IsMultiplayer() =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    private static void TryRegisterNetHandler(bool force)
    {
        var netService = RunManager.Instance?.NetService;
        if (netService == null)
            return;

        if (!force && ReferenceEquals(_registeredNetService, netService))
            return;

        netService.RegisterMessageHandler<DanmakuTimeStopBeginMessage>(OnBeginMessage);
        _registeredNetService = netService;
    }
}
