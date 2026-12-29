using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Choice = BBT_STR.Combat.DanmakuDeathDecisionPopup.Choice;
using Vote = BBT_STR.Combat.DanmakuDeathDecisionVoteMessage;

namespace BBT_STR.Combat;

/// <summary>主机发起本次投票，按在线队员计票。首票后 20 秒只统计已投的票。</summary>
internal static class DanmakuDeathDecisionVoteSync
{
    private const double VoteDeadlineSeconds = 20d;
    private static INetGameService? _registeredNetService;
    private static RunLobby? _lobby;
    private static SceneTreeTimer? _deadline;
    private static IReadOnlyList<Player> _players = [];
    private static readonly Dictionary<ulong, Choice> Votes = [];
    private static readonly HashSet<ulong> Ready = [];
    private static uint _nextSession;
    private static uint _session;

    internal static event Action? VotesChanged;
    internal static event Action<Choice>? Resolved;
    internal static Choice? Result { get; private set; }
    internal static DanmakuMultiplayerRetry? Retry { get; private set; }
    internal static bool IsOpen => _session != 0 && Result == null;
    internal static bool CanRetry => IsOpen && Retry != null;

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
        var manager = RunManager.Instance;
        if (!manager.NetService.Type.IsMultiplayer() || manager.DebugOnlyGetState() is not { } state)
            return;

        EnsureNetHandlersRegistered();
        Attach(players);
        if (manager.NetService.Type == NetGameType.Host)
            OpenOnHost(state, DanmakuMultiplayerRetry.Prepare(state));
        else if (IsOpen)
            AcknowledgeOffer();
    }

    private static void Attach(IReadOnlyList<Player> players)
    {
        if (_lobby != null)
            return;
        _players = players;
        _lobby = RunManager.Instance.RunLobby!;
        _lobby.RemotePlayerDisconnected += OnPlayerLeft;
        _lobby.PlayerRejoined += OnPlayerRejoined;
        _lobby.LocalPlayerDisconnected += OnDisconnected;
    }

    internal static void Reset()
    {
        if (_lobby != null)
        {
            _lobby.RemotePlayerDisconnected -= OnPlayerLeft;
            _lobby.PlayerRejoined -= OnPlayerRejoined;
            _lobby.LocalPlayerDisconnected -= OnDisconnected;
            _lobby = null;
        }
        _players = [];
        Result = null;
        SetOffer(0, null);
    }

    private static void SetOffer(uint session, DanmakuMultiplayerRetry? retry)
    {
        StopDeadline();
        Votes.Clear();
        Ready.Clear();
        _session = session;
        Retry = retry;
    }

    private static void OpenOnHost(RunState state, DanmakuMultiplayerRetry? retry)
    {
        var host = _registeredNetService!;
        SetOffer(++_nextSession, retry);
        Ready.Add(host.NetId);
        try
        {
            host.SendMessage(new DanmakuDeathDecisionOfferMessage(_session, state.RunLocation, retry?.Save));
        }
        catch (Exception error) when (retry != null)
        {
            MainFile.Logger.Warn($"Multiplayer retry: cannot send floor save: {error.Message}");
            OpenOnHost(state, null);
            return;
        }
        VotesChanged?.Invoke();
    }

    private static bool FromHost(ulong senderId) =>
        _registeredNetService is INetClientGameService { IsConnected: true, NetClient: { } client }
        && senderId == client.HostNetId;

    private static void OnOfferReceived(DanmakuDeathDecisionOfferMessage message, ulong senderId)
    {
        if (!FromHost(senderId) || message.Session <= _session || Result != null
            || RunManager.Instance.DebugOnlyGetState() is not { } state || state.RunLocation != message.Location)
            return;

        // Reliable delivery can precede the local lethal hit. Keep early votes,
        // but only confirm readiness after this peer has also reached the wipe.
        Attach(state.Players);
        SetOffer(message.Session, DanmakuMultiplayerRetry.Prepare(state, message.Save));
        if (DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            AcknowledgeOffer();
        VotesChanged?.Invoke();
    }

    private static void AcknowledgeOffer() =>
        _registeredNetService!.SendMessage(new Vote(_session, Retry == null ? Vote.Unavailable : Vote.Ready));

    private static void OnPlayerLeft(ulong id)
    {
        Votes.Remove(id);
        Ready.Remove(id);
        VotesChanged?.Invoke();
        UpdateHostDecision();
    }

    private static void OnPlayerRejoined(RunLobbyPlayer _)
    {
        if (IsOpen && _registeredNetService?.Type == NetGameType.Host &&
            RunManager.Instance.DebugOnlyGetState() is { } state)
            OpenOnHost(state, Retry);
    }

    private static void OnDisconnected()
    {
        if (!DanmakuDeathHandler.IsAwaitingAllDeathDecision || Result != null)
            return;

        DanmakuDeathDecisionPopup.Dismiss();
        DanmakuDeathHandler.CancelPendingDecision();
        if (NGame.Instance is { } game && !RunManager.Instance.IsCleaningUp)
            TaskHelper.RunSafely(game.ReturnToMainMenu());
    }

    internal static Choice? GetVote(Player player) =>
        Votes.TryGetValue(player.NetId, out var choice) ? choice : null;

    internal static IReadOnlyList<Player> GetPlayersForChoice(Choice choice) =>
        _players.Where(player => GetVote(player) == choice).ToList();

    internal static void SubmitLocalVote(Choice choice)
    {
        if (!IsOpen || _registeredNetService is not { IsConnected: true } net
            || !TryRecordVote(net.NetId, choice))
            return;

        net.SendMessage(new Vote(_session, (byte)choice));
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

        netService.RegisterMessageHandler<DanmakuDeathDecisionOfferMessage>(OnOfferReceived);
        netService.RegisterMessageHandler<Vote>(OnVoteReceived);
        netService.RegisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
        _registeredNetService = netService;
    }

    internal static void ClearNetHandlerBinding()
    {
        Reset();
        if (_registeredNetService == null)
            return;

        _registeredNetService.UnregisterMessageHandler<DanmakuDeathDecisionOfferMessage>(OnOfferReceived);
        _registeredNetService.UnregisterMessageHandler<Vote>(OnVoteReceived);
        _registeredNetService.UnregisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
        _registeredNetService = null;
    }

    private static void OnVoteReceived(Vote message, ulong senderId)
    {
        if (!IsOpen || _session != message.Session || _lobby?.PlayerIds.Contains(senderId) != true)
            return;

        if (message.Choice == Vote.Ready)
            Ready.Add(senderId);
        else if (message.Choice == Vote.Unavailable)
        {
            if (CanRetry && _registeredNetService?.Type == NetGameType.Host)
                OpenOnHost(RunManager.Instance.DebugOnlyGetState()!, null);
            return;
        }
        else if (!TryRecordVote(senderId, (Choice)message.Choice))
            return;
        UpdateHostDecision();
    }

    private static void OnResolvedReceived(DanmakuDeathDecisionResolvedMessage message, ulong senderId)
    {
        if (!IsOpen || message.Session != _session || !FromHost(senderId)
            || (message.Choice != Vote.GiveUp && !(message.Choice == Vote.Retry && CanRetry)))
            return;

        FinishSession((Choice)message.Choice);
    }

    private static bool TryRecordVote(ulong playerId, Choice choice)
    {
        if ((choice != Choice.GiveUp && !(choice == Choice.Retry && CanRetry))
            || !_players.Any(player => player.NetId == playerId)
            || (Votes.TryGetValue(playerId, out var previous) && previous == choice))
            return false;

        Votes[playerId] = choice;
        VotesChanged?.Invoke();
        return true;
    }

    private static void UpdateHostDecision(bool expired = false)
    {
        if (!IsOpen || _registeredNetService is not { Type: NetGameType.Host, IsConnected: true } host)
            return;
        if (Votes.Count == 0)
        {
            StopDeadline();
            return;
        }

        if (!expired && !_lobby!.PlayerIds.All(Votes.ContainsKey))
        {
            if (_deadline == null && Engine.GetMainLoop() is SceneTree tree)
            {
                _deadline = tree.CreateTimer(VoteDeadlineSeconds, ignoreTimeScale: true);
                _deadline.Timeout += OnVoteDeadline;
            }
            return;
        }

        var retryVotes = Votes.Values.Count(v => v == Choice.Retry);
        var choice = Retry != null && RetryWins(retryVotes, Votes.Count - retryVotes,
            Retry.Restored.Rng.Seed, Retry.Save.FloorReached, Retry.Save.NumReloads)
            ? Choice.Retry : Choice.GiveUp;
        if (choice == Choice.Retry && !_lobby!.PlayerIds.All(Ready.Contains))
        {
            // Never convert a failed retry into a defeat. Ask for an explicit decision.
            OpenOnHost(RunManager.Instance.DebugOnlyGetState()!, null);
            return;
        }

        host.SendMessage(new DanmakuDeathDecisionResolvedMessage(_session, (byte)choice));
        FinishSession(choice);
    }

    // Only the host draws, once per tied ballot. Use a separate stream so the
    // decision cannot advance the floor's shuffle, event or reward RNG.
    private static bool RetryWins(int retry, int giveUp, ulong seed, int floor, int reloads) =>
        retry != giveUp ? retry > giveUp : new Rng(seed, $"bbt_str_retry_{floor}_{reloads}").NextBool();

    private static void OnVoteDeadline() => UpdateHostDecision(expired: true);

    private static void StopDeadline()
    {
        if (_deadline != null)
            _deadline.Timeout -= OnVoteDeadline;
        _deadline = null;
    }

    private static void FinishSession(Choice choice)
    {
        StopDeadline();
        Result = choice;
        if (choice == Choice.Retry)
            _registeredNetService!.SetBufferMessages(true);
        Resolved?.Invoke(choice);
    }
}
