using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>多人全员死亡投票。主机按当前在线成员计票，并在首票后设收尾期限。</summary>
internal static class DanmakuDeathDecisionVoteSync
{
    private const double VoteDeadlineSeconds = 20d;

    private static INetGameService? _registeredNetService;
    private static RunLobby? _lobby;
    private static SceneTreeTimer? _deadline;
    private static IReadOnlyList<Player> _players = [];
    private static readonly HashSet<ulong> GiveUpVotes = [];

    internal static event Action? VotesChanged;
    internal static event Action<DanmakuDeathDecisionPopup.Choice>? Resolved;

    internal static bool IsActive => _players.Count > 0 && Result == null;
    internal static DanmakuDeathDecisionPopup.Choice? Result { get; private set; }

    internal static void Register()
    {
        EnsureNetHandlersRegistered();
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    private static void OnCombatEnded(CombatRoom _)
    {
        if (!DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            Reset();
    }

    internal static void Begin(IReadOnlyList<Player> players)
    {
        var run = RunManager.Instance;
        if (run?.NetService.Type.IsMultiplayer() != true || _players.Count > 0)
            return;

        EnsureNetHandlersRegistered();
        _players = players;
        _lobby = run.RunLobby;
        if (_lobby != null)
        {
            _lobby.RemotePlayerDisconnected += OnRemotePlayerDisconnected;
            _lobby.LocalPlayerDisconnected += DanmakuDeathHandler.CancelPendingDecision;
        }
    }

    internal static void Reset()
    {
        if (_lobby != null)
        {
            _lobby.RemotePlayerDisconnected -= OnRemotePlayerDisconnected;
            _lobby.LocalPlayerDisconnected -= DanmakuDeathHandler.CancelPendingDecision;
        }
        _lobby = null;
        StopDeadline();
        _players = [];
        GiveUpVotes.Clear();
        Result = null;
    }

    internal static DanmakuDeathDecisionPopup.Choice? GetVote(Player player) =>
        IsActive && GiveUpVotes.Contains(player.NetId) ? DanmakuDeathDecisionPopup.Choice.GiveUp : null;

    internal static IReadOnlyList<Player> GetPlayersForChoice(DanmakuDeathDecisionPopup.Choice choice) =>
        IsActive && choice == DanmakuDeathDecisionPopup.Choice.GiveUp
            ? _players.Where(player => GiveUpVotes.Contains(player.NetId)).ToList()
            : [];

    internal static void SubmitLocalVote(DanmakuDeathDecisionPopup.Choice choice)
    {
        if (!IsActive || choice != DanmakuDeathDecisionPopup.Choice.GiveUp
            || _registeredNetService is not { IsConnected: true } netService
            || !TryRecordVote(netService.NetId))
            return;

        netService.SendMessage(new DanmakuDeathDecisionVoteMessage
        {
            Choice = DanmakuDeathDecisionVoteMessage.GiveUp,
        });
        UpdateHostDecision();
    }

    internal static void EnsureNetHandlersRegistered()
    {
        var netService = RunManager.Instance?.NetService;
        if (ReferenceEquals(_registeredNetService, netService))
            return;

        ClearNetHandlerBinding();
        if (netService?.Type.IsMultiplayer() != true)
            return;

        netService.RegisterMessageHandler<DanmakuDeathDecisionVoteMessage>(OnVoteReceived);
        netService.RegisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
        _registeredNetService = netService;

    }

    internal static void ClearNetHandlerBinding()
    {
        if (_registeredNetService == null)
            return;

        _registeredNetService.UnregisterMessageHandler<DanmakuDeathDecisionVoteMessage>(OnVoteReceived);
        _registeredNetService.UnregisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
        _registeredNetService = null;
    }

    private static void OnVoteReceived(DanmakuDeathDecisionVoteMessage message, ulong senderId)
    {
        if (message.Choice == DanmakuDeathDecisionVoteMessage.GiveUp && TryRecordVote(senderId))
            UpdateHostDecision();
    }

    private static void OnResolvedReceived(DanmakuDeathDecisionResolvedMessage message, ulong senderId)
    {
        if (message.Choice != DanmakuDeathDecisionVoteMessage.GiveUp
            || _registeredNetService is not INetClientGameService { IsConnected: true, NetClient: { } client }
            || senderId != client.HostNetId)
            return;

        FinishSession();
    }

    private static bool TryRecordVote(ulong playerId)
    {
        if (!IsActive || !_players.Any(player => player.NetId == playerId))
            return false;
        if (_lobby != null && !_lobby.PlayerIds.Contains(playerId))
            return false;
        if (!GiveUpVotes.Add(playerId))
            return false;

        VotesChanged?.Invoke();
        return true;
    }

    private static void OnRemotePlayerDisconnected(ulong playerId)
    {
        if (GiveUpVotes.Remove(playerId))
            VotesChanged?.Invoke();
        UpdateHostDecision();
    }

    private static void UpdateHostDecision()
    {
        if (!IsActive || _registeredNetService is not { Type: NetGameType.Host, IsConnected: true } host)
            return;

        if (GiveUpVotes.Count == 0)
        {
            StopDeadline();
            return;
        }

        var onlinePlayers = _lobby?.PlayerIds.ToHashSet();
        if (_players.All(player => GiveUpVotes.Contains(player.NetId)
                || (onlinePlayers != null && !onlinePlayers.Contains(player.NetId))))
        {
            ResolveOnHost(host);
            return;
        }

        if (_deadline == null && Engine.GetMainLoop() is SceneTree tree)
        {
            _deadline = tree.CreateTimer(VoteDeadlineSeconds, ignoreTimeScale: true);
            _deadline.Timeout += OnVoteDeadline;
        }
    }

    private static void OnVoteDeadline()
    {
        StopDeadline();
        if (IsActive && _registeredNetService is { Type: NetGameType.Host, IsConnected: true } host)
            ResolveOnHost(host);
    }

    private static void StopDeadline()
    {
        if (_deadline != null)
            _deadline.Timeout -= OnVoteDeadline;
        _deadline = null;
    }

    private static void ResolveOnHost(INetGameService host)
    {
        host.SendMessage(new DanmakuDeathDecisionResolvedMessage
        {
            Choice = DanmakuDeathDecisionVoteMessage.GiveUp,
        });
        FinishSession();
    }

    private static void FinishSession()
    {
        if (!IsActive)
            return;

        StopDeadline();
        var choice = DanmakuDeathDecisionPopup.Choice.GiveUp;
        Result = choice;
        Resolved?.Invoke(choice);
    }
}
