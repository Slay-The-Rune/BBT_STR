using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Act4;

internal static class ArchitectAct
{
    internal const int Index = 3;

    internal static bool CanEnter(RunState state) =>
        state.GameMode == GameMode.Standard && state.Acts.Count == Index;

    internal static bool IsActive(IRunState? state) =>
        state?.CurrentActIndex == Index && state.Act.BossEncounter is ArchitectFinale;

    // Only a fully assigned route can pass RitsuLib's post-load encounter check.
    // Newly generated Glory acts must never roll either of these encounters.
    internal static bool IsFinale(ActModel act) =>
        act.IsMutable && act.GetRoomsDebug() is { } rooms && rooms.eliteEncounters.FirstOrDefault() is ArchitectElite;

    internal static void Append(RunState state)
    {
        // Reuse Glory's map, campfire and shop assets. The unique room set survives
        // ActModel.FromSave, including after a reconnect. Never reroll Act III.
        var act = ModelDb.Act<Glory>().ToMutable();
        act.SetRooms(new RoomSet
        {
            Boss = ModelDb.Encounter<ArchitectFinale>(),
            eliteEncounters = { ModelDb.Encounter<ArchitectElite>() }
        });
        AccessTools.PropertySetter(typeof(RunState), nameof(RunState.Acts))
            .Invoke(state, [state.Acts.Append(act).ToList()]);
        RunManager.Instance.WinTime = 0;
    }
}
