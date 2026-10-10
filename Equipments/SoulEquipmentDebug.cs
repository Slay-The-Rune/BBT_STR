using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Utils.Persistence;

namespace BBT_STR.Equipments;

internal static class SoulEquipmentDebug
{
    internal const string DataKey = "soul_equipment_debug";

    internal const string FileName = "soul_equipment_debug.json";

    internal static bool IsEnabled
    {
        get
        {
            try
            {
                return ModDataStore.For(MainFile.ModId).Get<SoulEquipmentDebugDto>(DataKey).Enabled;
            }
            catch
            {
                return false;
            }
        }
    }

    internal static void RegisterData()
    {
        ModDataStore.For(MainFile.ModId).Register(
            DataKey,
            FileName,
            SaveScope.Global,
            () => new SoulEquipmentDebugDto(),
            autoCreateIfMissing: true);
    }

    internal static bool Toggle()
    {
        var store = ModDataStore.For(MainFile.ModId);
        var enabled = false;
        store.Modify<SoulEquipmentDebugDto>(DataKey, dto =>
        {
            dto.Enabled = !dto.Enabled;
            enabled = dto.Enabled;
        });
        store.Save(DataKey);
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
