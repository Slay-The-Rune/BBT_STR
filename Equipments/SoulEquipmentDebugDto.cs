namespace BBT_STR.Equipments;

/// <summary>全局 Debug 开关：奇数次开启，偶数次关闭。</summary>
public sealed class SoulEquipmentDebugDto
{
    public bool Enabled { get; set; }

    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }
}
