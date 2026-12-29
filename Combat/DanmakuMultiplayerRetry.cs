using BBT_STR.Patches;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BBT_STR.Combat;

/// <summary>全队从主机的楼层起点续局。提交前先在每端验证并构造独立的 RunState。</summary>
internal sealed class DanmakuMultiplayerRetry : ILoadRunLobbyListener
{
    internal SerializableRun Save { get; }
    internal RunState Restored { get; }

    private DanmakuMultiplayerRetry(SerializableRun save)
    {
        Save = save;
        Restored = RunState.FromSerializable(save);
    }

    internal static DanmakuMultiplayerRetry? Prepare(RunState state, SerializableRun? save = null)
    {
        var manager = RunManager.Instance;
        if (!DanmakuDeathCleanUpPatch.SupportsConnectedRetry || manager.HasRunEnded
            || manager.RunLobby == null || NGame.Instance == null)
            return null;
        try
        {
            if (manager.NetService.Type == NetGameType.Host)
            {
                if (!manager.ShouldSave || !SaveManager.Instance.HasMultiplayerRunSave)
                    return null;
                var result = SaveManager.Instance.LoadAndCanonicalizeMultiplayerRunSave(manager.NetService.NetId);
                if (!result.Success || result.SaveData == null)
                    return null;
                save = result.SaveData;
                var current = manager.ToSave(null);
                if (save.StartTime != current.StartTime || save.NumReloads != current.NumReloads)
                    return null;
            }

            if (save == null || save.SerializableRng.Seed != state.Rng.StringSeed
                || save.CurrentActIndex != state.CurrentActIndex || save.GameMode != state.GameMode
                || !save.VisitedMapCoords.SequenceEqual(state.VisitedMapCoords)
                || !save.Players.Select(p => (p.NetId, p.CharacterId!)).SequenceEqual(
                    state.Players.Select(p => (p.NetId, p.Character.Id)))
                || !save.Players.Any(p => p.CurrentHp > 0))
                return null;

            return new DanmakuMultiplayerRetry(save);
        }
        catch (Exception error)
        {
            MainFile.Logger.Warn($"Multiplayer retry: cannot prepare floor save: {error.Message}");
            return null;
        }
    }

    internal async Task SetUpAsync(RunManager manager)
    {
        var service = manager.NetService;
        if (!service.IsConnected)
            throw new InvalidOperationException("Disconnected during retry");
        var players = manager.RunLobby!.Players.ToArray();

        // The old high-ping indicator polls the live connection every two seconds.
        // Its parent is freed at frame end. Mark the indicator itself as retiring
        // on exit so it cannot start a flash on a detached node in that last frame.
        if (NRun.Instance is { } previous)
            foreach (var indicator in previous.FindChildren("NetworkProblemIndicator", owned: false)
                         .OfType<NMultiplayerNetworkProblemIndicator>())
                indicator.TreeExiting += indicator.QueueFree;

        // CleanUp normally destroys the network service. These four subscriptions
        // would otherwise survive it and handle packets a second time after retry.
        manager.CombatStateSynchronizer.Dispose();
        manager.EventSynchronizer.Dispose();
        manager.OneOffSynchronizer.Dispose();
        manager.InputSynchronizer.Dispose();
        DanmakuDeathCleanUpPatch.CleanUpForRetry(manager);

        var lobby = new LoadRunLobby(service, this, Save);
        try
        {
            foreach (var player in players)
                lobby.Players.Add(new LoadRunLobbyPlayer { id = player.id, isModded = player.isModded, isReady = true });
            await manager.SetUpSavedMultiplayer(Restored, lobby);
            if (!service.IsConnected)
                throw new InvalidOperationException("Disconnected while loading the floor");
        }
        finally
        {
            // The run now owns input and the connection. Remove the temporary
            // lobby before Launch releases the next combat's buffered messages.
            lobby.CleanUp(disconnectSession: false);
        }
    }

    // The connected players already voted. No lobby screen or second ready-up.
    void ILoadRunLobbyListener.PlayerConnected(LoadRunLobbyPlayer player) { }
    void ILoadRunLobbyListener.RemotePlayerDisconnected(ulong playerId) { }
    void ILoadRunLobbyListener.LocalPlayerDisconnected(NetErrorInfo info) { }
    void ILoadRunLobbyListener.PlayerReadyChanged(ulong playerId) { }
    Task<bool> ILoadRunLobbyListener.ShouldAllowRunToBegin() => Task.FromResult(false);
    void ILoadRunLobbyListener.BeginRun() { }
}
