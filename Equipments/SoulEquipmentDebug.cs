using BBT_STR.Persistence;

namespace BBT_STR.Equipments;

internal static class SoulEquipmentDebug
{
    internal static bool IsEnabled => StrData.EquipmentDebug.Value.Enabled;

    internal static bool Toggle()
    {
        var enabled = !IsEnabled;
        StrData.EquipmentDebug.Change(dto => dto.Enabled = enabled);
        SoulEquipmentTopBarHost.Refresh();
        return enabled;
    }
}
