using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// 多人全员死亡决策投票：各端提交票、主机计票并广播结果（平票随机）。
/// </summary>
internal static class DanmakuDeathDecisionVoteSync
{
    private static INetGameService? _registeredNetService;

    private static bool _active;

    private static IReadOnlyList<Player> _players = [];

    private static readonly List<DanmakuDeathDecisionPopup.Choice?> _votes = [];

    private static Rng? _tieBreakRng;

    internal static event Action? VotesChanged;

    internal static event Action<DanmakuDeathDecisionPopup.Choice>? Resolved;

    internal static bool IsActive => _active;

    internal static void Register()
    {
        EnsureNetHandlersRegistered();
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    private static void OnCombatEnded(CombatRoom _)
    {
        if (DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            return;

        Reset();
    }

    internal static void EnsureNetHandlersRegistered() => TryRegisterNetHandlers(force: false);

    internal static void ClearNetHandlerBinding() => _registeredNetService = null;

    internal static void Begin(IReadOnlyList<Player> players)
    {
        if (!IsMultiplayer())
            return;

        EnsureNetHandlersRegistered();
        _active = true;
        _players = players;
        _votes.Clear();
        for (var i = 0; i < players.Count; i++)
            _votes.Add(null);

        var runState = RunManager.Instance?.DebugOnlyGetState();
        var seed = runState?.Rng?.Seed ?? 0u;
        _tieBreakRng = new Rng(seed, "DanmakuDeathDecisionVote");
    }

    internal static void Reset()
    {
        _active = false;
        _players = [];
        _votes.Clear();
        _tieBreakRng = null;
    }

    internal static DanmakuDeathDecisionPopup.Choice? GetVote(Player player)
    {
        if (!_active)
            return null;

        var slot = GetPlayerSlotIndex(player);
        return slot < 0 || slot >= _votes.Count ? null : _votes[slot];
    }

    internal static IReadOnlyList<Player> GetPlayersForChoice(DanmakuDeathDecisionPopup.Choice choice)
    {
        if (!_active)
            return [];

        var result = new List<Player>();
        for (var i = 0; i < _players.Count && i < _votes.Count; i++)
        {
            if (_votes[i] == choice)
                result.Add(_players[i]);
        }

        return result;
    }

    internal static void SubmitLocalVote(DanmakuDeathDecisionPopup.Choice choice)
    {
        if (!_active || !IsMultiplayer())
            return;

        if (choice == DanmakuDeathDecisionPopup.Choice.Retry)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return;

        var localPlayer = LocalContext.GetMe(combatState);
        if (localPlayer == null)
            return;

        ApplyVote(localPlayer, choice);

        var netService = RunManager.Instance?.NetService;
        if (netService is not { IsConnected: true })
            return;

        netService.SendMessage(new DanmakuDeathDecisionVoteMessage
        {
            Choice = EncodeChoice(choice),
        });
    }

    private static void TryRegisterNetHandlers(bool force)
    {
        var netService = RunManager.Instance?.NetService;
        if (netService == null)
            return;

        if (!force && ReferenceEquals(_registeredNetService, netService))
            return;

        netService.RegisterMessageHandler<DanmakuDeathDecisionVoteMessage>(OnVoteReceived);
        netService.RegisterMessageHandler<DanmakuDeathDecisionResolvedMessage>(OnResolvedReceived);
        _registeredNetService = netService;

        #region agent log
        DanmakuSyncDebugLog.Write(
            "DanmakuDeathDecisionVoteSync.cs:TryRegisterNetHandlers",
            "registered death vote handlers",
            new { netRole = netService.Type.ToString(), netId = netService.NetId },
            "F");
        #endregion
    }

    private static void OnVoteReceived(DanmakuDeathDecisionVoteMessage message, ulong senderId)
    {
        if (!_active)
            return;

        var player = FindPlayer(senderId);
        if (player == null)
            return;

        ApplyVote(player, DecodeChoice(message.Choice));
    }

    private static void OnResolvedReceived(DanmakuDeathDecisionResolvedMessage message, ulong _)
    {
        if (!_active)
            return;

        FinishSession(DecodeChoice(message.Choice));
    }

    private static void ApplyVote(Player player, DanmakuDeathDecisionPopup.Choice choice)
    {
        if (choice == DanmakuDeathDecisionPopup.Choice.Retry)
            return;

        var slot = GetPlayerSlotIndex(player);
        if (slot < 0 || slot >= _votes.Count)
            return;

        _votes[slot] = choice;
        VotesChanged?.Invoke();

        var netService = RunManager.Instance?.NetService;
        if (netService is not { Type: NetGameType.Host })
            return;

        if (!_votes.All(v => v.HasValue))
            return;

        ResolveOnHost();
    }

    private static void ResolveOnHost()
    {
        var netService = RunManager.Instance?.NetService;
        if (netService is not { Type: NetGameType.Host })
            return;

        var retryCount = _votes.Count(v => v == DanmakuDeathDecisionPopup.Choice.Retry);
        var giveUpCount = _votes.Count - retryCount;
        DanmakuDeathDecisionPopup.Choice result;

        if (retryCount > giveUpCount)
            result = DanmakuDeathDecisionPopup.Choice.Retry;
        else if (giveUpCount > retryCount)
            result = DanmakuDeathDecisionPopup.Choice.GiveUp;
        else
            result = _tieBreakRng?.NextBool() == true
                ? DanmakuDeathDecisionPopup.Choice.Retry
                : DanmakuDeathDecisionPopup.Choice.GiveUp;

        netService.SendMessage(new DanmakuDeathDecisionResolvedMessage
        {
            Choice = EncodeChoice(result),
        });
        FinishSession(result);
    }

    private static void FinishSession(DanmakuDeathDecisionPopup.Choice choice)
    {
        if (!_active)
            return;

        _active = false;
        Resolved?.Invoke(choice);
    }

    private static Player? FindPlayer(ulong netId)
    {
        foreach (var player in _players)
        {
            if (player.NetId == netId)
                return player;
        }

        return null;
    }

    private static int GetPlayerSlotIndex(Player player)
    {
        for (var i = 0; i < _players.Count; i++)
        {
            if (_players[i].NetId == player.NetId)
                return i;
        }

        return -1;
    }

    private static bool IsMultiplayer() =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    private static byte EncodeChoice(DanmakuDeathDecisionPopup.Choice choice) =>
        choice == DanmakuDeathDecisionPopup.Choice.Retry ? (byte)0 : (byte)1;

    private static DanmakuDeathDecisionPopup.Choice DecodeChoice(byte value) =>
        value == 0 ? DanmakuDeathDecisionPopup.Choice.Retry : DanmakuDeathDecisionPopup.Choice.GiveUp;
}
