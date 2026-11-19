using System.Diagnostics;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>多人全灭后由主机按在线成员确认放弃。第一张有效票启动限时等待。</summary>
internal static class DanmakuDeathDecisionVoteSync
{
    private static readonly TimeSpan VoteTimeout = TimeSpan.FromSeconds(20);

    private sealed class Battle(ICombatState combat)
    {
        internal ICombatState State { get; } = combat;
        internal DanmakuCombatId Id { get; } = DanmakuCombatId.From(combat);
        internal CancellationTokenSource Cancellation { get; } = new();
        internal HashSet<ulong> Votes { get; } = [];
        internal bool PopupOpen { get; set; }
        internal bool Finished { get; set; }
        internal long? FirstVoteAt { get; set; }
        internal bool WatchingVotes { get; set; }
    }

    private static INetGameService? _registeredNetService;
    private static Battle? _battle;

    internal static event Action? VotesChanged;
    internal static event Action<DanmakuDeathDecisionPopup.Choice>? Resolved;
    internal static event Action? Canceled;

    internal static void Register() =>
        CombatManager.Instance!.CombatEnded += _ =>
        {
            if (!DanmakuDeathHandler.IsAwaitingAllDeathDecision)
                Reset();
        };

    internal static void EnsureNetHandlersRegistered()
    {
        var service = RunManager.Instance?.NetService;
        if (ReferenceEquals(service, _registeredNetService))
            return;
        ClearNetHandlerBinding();

        if (service == null || !service.Type.IsMultiplayer())
            return;

        service.RegisterMessageHandler<DanmakuDeathDecisionVoteMessage>(OnVoteReceived);
        service.RegisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
        service.Disconnected += OnDisconnected;
        _registeredNetService = service;
    }

    internal static void ClearNetHandlerBinding()
    {
        if (_registeredNetService is { } service)
        {
            service.UnregisterMessageHandler<DanmakuDeathDecisionVoteMessage>(OnVoteReceived);
            service.UnregisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
            service.Disconnected -= OnDisconnected;
            _registeredNetService = null;
        }
        CancelWait();
    }

    internal static void Begin(ICombatState state)
    {
        EnsureNetHandlersRegistered();
        if (_registeredNetService is not { IsConnected: true })
        {
            Canceled?.Invoke();
            return;
        }

        var battle = EnsureBattle(state);
        battle.PopupOpen = true;
        if (battle.Finished)
            Resolved?.Invoke(DanmakuDeathDecisionPopup.Choice.GiveUp);
        else if (_registeredNetService is INetHostGameService host)
            CheckHostVotes(battle, host);
    }

    internal static void Reset()
    {
        var battle = _battle;
        _battle = null;
        battle?.Cancellation.Cancel();
    }

    internal static DanmakuDeathDecisionPopup.Choice? GetVote(Player player) =>
        _battle?.Votes.Contains(player.NetId) == true ? DanmakuDeathDecisionPopup.Choice.GiveUp : null;

    internal static IReadOnlyList<Player> GetPlayersForChoice(DanmakuDeathDecisionPopup.Choice choice) =>
        choice == DanmakuDeathDecisionPopup.Choice.GiveUp && _battle is { } battle
            ? battle.State.Players.Where(p => battle.Votes.Contains(p.NetId)).ToArray()
            : [];

    internal static void SubmitLocalVote(DanmakuDeathDecisionPopup.Choice choice)
    {
        if (choice != DanmakuDeathDecisionPopup.Choice.GiveUp || _battle is not { PopupOpen: true, Finished: false } battle
            || _registeredNetService is not { IsConnected: true } service
            || !RecordVote(battle, service.NetId))
            return;

        service.SendMessage(new DanmakuDeathDecisionVoteMessage { Combat = battle.Id });
        if (service is INetHostGameService host)
            CheckHostVotes(battle, host);
    }

    private static void OnVoteReceived(DanmakuDeathDecisionVoteMessage message, ulong senderId)
    {
        if (!TryGetBattle(message.Combat, out var battle) || !RecordVote(battle, senderId))
            return;

        if (_registeredNetService is INetHostGameService host)
            CheckHostVotes(battle, host);
    }

    private static void OnResolvedReceived(DanmakuDeathDecisionResolvedMessage message, ulong senderId)
    {
        if (_registeredNetService is INetClientGameService client && client.NetClient?.HostNetId == senderId
            && TryGetBattle(message.Combat, out var battle))
            Finish(battle);
    }

    private static bool RecordVote(Battle battle, ulong playerId)
    {
        if (battle.Finished || !battle.State.Players.Any(p => p.NetId == playerId) || !battle.Votes.Add(playerId))
            return false;

        VotesChanged?.Invoke();
        return true;
    }

    private static void CheckHostVotes(Battle battle, INetHostGameService host)
    {
        if (!IsCurrent(battle) || battle.Finished || !host.IsConnected
            || (!DanmakuDeathHandler.IsAwaitingAllDeathDecision && battle.State.Players.Any(p => !p.Creature.IsDead)))
            return;

        bool IsOnline(ulong player) => player == host.NetId || host.GetVersionInfoForPeer(player) != null;
        if (battle.Votes.RemoveWhere(player => !IsOnline(player)) > 0)
            VotesChanged?.Invoke();

        if (battle.Votes.Count == 0)
        {
            battle.FirstVoteAt = null;
            return;
        }

        battle.FirstVoteAt ??= Stopwatch.GetTimestamp();
        if (battle.State.Players.All(p => !IsOnline(p.NetId) || battle.Votes.Contains(p.NetId))
            || Stopwatch.GetElapsedTime(battle.FirstVoteAt.Value) >= VoteTimeout)
        {
            host.SendMessage(new DanmakuDeathDecisionResolvedMessage { Combat = battle.Id });
            Finish(battle);
        }
        else if (!battle.WatchingVotes)
        {
            TaskHelper.RunSafely(WatchHostVotesAsync(battle, host));
        }
    }

    private static async Task WatchHostVotesAsync(Battle battle, INetHostGameService host)
    {
        battle.WatchingVotes = true;
        try
        {
            while (IsCurrent(battle) && !battle.Finished && battle.FirstVoteAt.HasValue)
            {
                await Task.Delay(250, battle.Cancellation.Token);
                CheckHostVotes(battle, host);
            }
        }
        finally
        {
            battle.WatchingVotes = false;
        }
    }

    private static bool IsCurrent(Battle battle) =>
        ReferenceEquals(_battle, battle) && ReferenceEquals(battle.State, CombatManager.Instance?.DebugOnlyGetState());

    private static void Finish(Battle battle)
    {
        if (battle.Finished)
            return;
        battle.Finished = true;
        if (battle.PopupOpen)
            Resolved?.Invoke(DanmakuDeathDecisionPopup.Choice.GiveUp);
    }

    private static bool TryGetBattle(DanmakuCombatId id, out Battle battle)
    {
        var state = CombatManager.Instance?.DebugOnlyGetState();
        if (state == null || DanmakuCombatId.From(state) != id || !DanmakuCombatGate.IsDanmakuCombat(state))
        {
            battle = null!;
            return false;
        }

        battle = EnsureBattle(state);
        return true;
    }

    private static Battle EnsureBattle(ICombatState state)
    {
        if (!ReferenceEquals(_battle?.State, state))
        {
            Reset();
            _battle = new Battle(state);
        }
        return _battle!;
    }

    private static void OnDisconnected(NetErrorInfo _) => CancelWait();

    private static void CancelWait()
    {
        var popupOpen = _battle?.PopupOpen == true;
        Reset();
        if (popupOpen)
            Canceled?.Invoke();
    }
}
