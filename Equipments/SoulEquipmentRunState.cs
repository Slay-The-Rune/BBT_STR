using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.RunData;

namespace BBT_STR.Equipments;

internal static class SoulEquipmentRunState
{
    internal const string DataKey = "soul_equipment";

    internal const int MaxCollected = 3;

    private static RunSavedData<SoulEquipmentRunDataDto>? _data;
    private static readonly ConditionalWeakTable<RestSiteRoom, RestOffer> RestOffers = new();

    private sealed record RestOffer(bool Enabled);

    internal static void Register()
    {
        _data = RunSavedDataStore.For(MainFile.ModId)
            .Register<SoulEquipmentRunDataDto>(DataKey, () => new SoulEquipmentRunDataDto());

        RitsuLibFramework.SubscribeLifecycle<RunLoadedEvent>(_ => EnsureSequence(), replayCurrentState: true);
        RitsuLibFramework.SubscribeLifecycle<RunStartedEvent>(_ => EnsureSequence(), replayCurrentState: true);
    }

    internal static bool TryGetActiveState(out RunState state)
    {
        state = RunManager.Instance?.DebugOnlyGetState()!;
        return state != null;
    }

    internal static SoulEquipmentRunDataDto Get(RunState state) => _data!.Get(state);

    internal static int CollectedCount(RunState state) => Get(state).CollectedKinds.Count;

    internal static bool TryGetFirstCollected(RunState state, out SoulEquipmentKind kind)
    {
        var collected = Get(state).CollectedKinds;
        if (collected.Count == 0)
        {
            kind = default;
            return false;
        }

        return SoulEquipmentKinds.TryParse(collected[0], out kind);
    }

    internal static bool IsCollected(RunState state, SoulEquipmentKind kind) =>
        Get(state).CollectedKinds.Contains(kind.ToString());

    internal static bool CanCollectMore(RunState state) => CollectedCount(state) < MaxCollected;

    internal static bool ShouldOfferElite(RunState state)
    {
        EnsureSequence(state);
        var dto = Get(state);
        return SoulEquipmentDebug.IsEnabled
            && CanCollectMore(state)
            && TryParseKind(dto.EliteKind, out var kind)
            && !IsCollected(state, kind);
    }

    internal static bool ShouldOfferRest(RunState state) =>
        state.CurrentRoom is RestSiteRoom room
            ? RestOffers.GetValue(room, _ => new RestOffer(CanOfferRest(state))).Enabled
            : CanOfferRest(state);

    private static bool CanOfferRest(RunState state)
    {
        EnsureSequence(state);
        var dto = Get(state);
        return SoulEquipmentDebug.IsEnabled
            && !dto.SeekUsed
            && CanCollectMore(state)
            && TryParseKind(dto.RestKind, out var kind)
            && !IsCollected(state, kind);
    }

    internal static bool ShouldOfferChest(RunState state)
    {
        EnsureSequence(state);
        var dto = Get(state);
        return SoulEquipmentDebug.IsEnabled
            && CanCollectMore(state)
            && TryParseKind(dto.ChestKind, out var kind)
            && !IsCollected(state, kind);
    }

    internal static bool TryGetEliteKind(RunState state, out SoulEquipmentKind kind)
    {
        EnsureSequence(state);
        return TryParseKind(Get(state).EliteKind, out kind);
    }

    internal static bool TryGetRestKind(RunState state, out SoulEquipmentKind kind)
    {
        EnsureSequence(state);
        return TryParseKind(Get(state).RestKind, out kind);
    }

    internal static bool TryGetChestKind(RunState state, out SoulEquipmentKind kind)
    {
        EnsureSequence(state);
        return TryParseKind(Get(state).ChestKind, out kind);
    }

    internal static RelicModel CanonicalRelic(SoulEquipmentKind kind) => kind switch
    {
        SoulEquipmentKind.Blue => ModelDb.Relic<BalletShoes>(),
        SoulEquipmentKind.Cyan => ModelDb.Relic<ToyKnife>(),
        SoulEquipmentKind.Yellow => ModelDb.Relic<EmptyGun>(),
        SoulEquipmentKind.Green => ModelDb.Relic<BurntPan>(),
        SoulEquipmentKind.Orange => ModelDb.Relic<ToughGloves>(),
        SoulEquipmentKind.Purple => ModelDb.Relic<TornNotebook>(),
        _ => ModelDb.Relic<BalletShoes>(),
    };

    internal static RelicModel MutableRelic(SoulEquipmentKind kind) => CanonicalRelic(kind).ToMutable();

    internal static bool PlayerHas(Player player, SoulEquipmentKind kind) =>
        player.Relics.Any(relic => relic is SoulEquipmentRelic equipment && equipment.Kind == kind);

    internal static void MarkSeekUsed(RunState state) =>
        _data!.Modify(state, dto => dto.SeekUsed = true);

    internal static void OnObtained(SoulEquipmentRelic relic)
    {
        if (relic.Owner?.RunState is not RunState state)
            return;

        EnsureSequence(state);
        Remember(state, relic.Kind);
    }

    internal static void OnRemoved(SoulEquipmentRelic relic)
    {
        if (relic.Owner?.RunState is not RunState state)
            return;

        Forget(state, relic.Kind);
    }

    internal static bool TryTake(Player player, SoulEquipmentKind kind, out RelicModel? relic, out string error)
    {
        relic = null;
        if (player.RunState is not RunState state)
        {
            error = "No active run.";
            return false;
        }

        relic = player.Relics.FirstOrDefault(item => item is SoulEquipmentRelic equipment && equipment.Kind == kind);
        if (relic == null && !IsCollected(state, kind))
        {
            error = $"Don't have {kind}.";
            return false;
        }

        if (relic == null)
            Forget(state, kind);

        error = "";
        return true;
    }

    private static void Remember(RunState state, SoulEquipmentKind kind)
    {
        var key = kind.ToString();
        _data!.Modify(state, dto =>
        {
            if (!dto.CollectedKinds.Contains(key))
                dto.CollectedKinds.Add(key);

            if (dto.CollectedKinds.Count >= MaxCollected)
                dto.ArchitectCgUnlocked = true;
        });
    }

    private static void Forget(RunState state, SoulEquipmentKind kind)
    {
        var key = kind.ToString();
        _data!.Modify(state, dto =>
        {
            dto.CollectedKinds.Remove(key);
            if (dto.CollectedKinds.Count < MaxCollected)
                dto.ArchitectCgUnlocked = false;
        });
    }

    internal static bool TryGrant(Player player, SoulEquipmentKind kind, out string error)
    {
        if (player.RunState is not RunState state)
        {
            error = "No active run.";
            return false;
        }

        EnsureSequence(state);
        if (PlayerHas(player, kind) || IsCollected(state, kind))
        {
            error = $"Already have {kind}.";
            return false;
        }

        if (!CanCollectMore(state))
        {
            error = $"Already collected {MaxCollected} soul items.";
            return false;
        }

        error = "";
        return true;
    }

    internal static void EnsureSequence()
    {
        if (TryGetActiveState(out var state))
            EnsureSequence(state);
    }

    internal static void EnsureSequence(RunState state)
    {
        var dto = Get(state);
        if (TryParseKind(dto.EliteKind, out _)
            && TryParseKind(dto.RestKind, out _)
            && TryParseKind(dto.ChestKind, out _))
            return;

        var rolled = RollSequence(state.Rng.StringSeed);
        _data!.Modify(state, data =>
        {
            data.EliteKind = rolled[0].ToString();
            data.RestKind = rolled[1].ToString();
            data.ChestKind = rolled[2].ToString();
        });
    }

    internal static SoulEquipmentKind[] RollSequence(string seed)
    {
        var kinds = SoulEquipmentKinds.All.ToList();
        var rng = new Random(HashSeed(seed));
        for (var i = kinds.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
        }

        return [kinds[0], kinds[1], kinds[2]];
    }

    private static bool TryParseKind(string value, out SoulEquipmentKind kind) =>
        Enum.TryParse(value, ignoreCase: true, out kind) && Enum.IsDefined(kind);

    private static int HashSeed(string seed)
    {
        unchecked
        {
            var hash = 2166136261;
            foreach (var c in seed ?? "")
                hash = (hash ^ c) * 16777619;
            return (int)(hash ^ 0x534F554Cu);
        }
    }
}
