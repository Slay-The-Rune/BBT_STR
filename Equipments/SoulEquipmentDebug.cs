using STS2RitsuLib;
using BBT_STR.Persistence;

namespace BBT_STR.Equipments;

internal static class SoulEquipmentDebug
{
    internal static bool IsEnabled => StrData.EquipmentDebug.Value.Enabled;

    internal static bool Toggle()
    {
        var enabled = !IsEnabled;
        StrData.EquipmentDebug.Change(dto => dto.Enabled = enabled);
        try
        {
            RitsuLibFramework.RefreshRelicVisibility();
        }
        catch
        {
            // 主菜单无遗物栏时忽略
        }

        SoulEquipmentTopBarHost.Refresh();
        return enabled;
    }
}
