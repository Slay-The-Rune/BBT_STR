namespace BBT_STR.Equipments;

/// <summary>本局六魂装备收集进度（与种子绑定的 3 件序列）。</summary>
public sealed class SoulEquipmentRunDataDto
{
    public string EliteKind { get; set; } = "";

    public string RestKind { get; set; } = "";

    public string ChestKind { get; set; } = "";

    public List<string> CollectedKinds { get; set; } = [];

    public bool SeekUsed { get; set; }

    public bool ArchitectCgUnlocked { get; set; }
}
