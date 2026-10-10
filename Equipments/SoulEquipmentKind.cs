using BBT_STR.Combat;

namespace BBT_STR.Equipments;

/// <summary>六魂色彩装备（STS1 碎心钥匙式收集）。</summary>
internal enum SoulEquipmentKind
{
    Blue,
    Cyan,
    Yellow,
    Green,
    Orange,
    Purple,
}

internal static class SoulEquipmentKinds
{
    internal static readonly SoulEquipmentKind[] All =
    [
        SoulEquipmentKind.Blue,
        SoulEquipmentKind.Cyan,
        SoulEquipmentKind.Yellow,
        SoulEquipmentKind.Green,
        SoulEquipmentKind.Orange,
        SoulEquipmentKind.Purple,
    ];

    internal static bool TryParse(string token, out SoulEquipmentKind kind)
    {
        kind = default;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        switch (token.Trim().ToLowerInvariant())
        {
            case "blue":
            case "蓝":
            case "藍色":
            case "蓝色":
                kind = SoulEquipmentKind.Blue;
                return true;
            case "cyan":
            case "aqua":
            case "青":
            case "蓝绿":
                kind = SoulEquipmentKind.Cyan;
                return true;
            case "yellow":
            case "黄":
            case "黃色":
            case "黄色":
                kind = SoulEquipmentKind.Yellow;
                return true;
            case "green":
            case "绿":
            case "綠色":
            case "绿色":
                kind = SoulEquipmentKind.Green;
                return true;
            case "orange":
            case "橙":
            case "橘":
                kind = SoulEquipmentKind.Orange;
                return true;
            case "purple":
            case "紫":
                kind = SoulEquipmentKind.Purple;
                return true;
            default:
                return false;
        }
    }

    internal static bool TryFromSoulColor(DanmakuSoulColor color, out SoulEquipmentKind kind)
    {
        kind = color switch
        {
            DanmakuSoulColor.Blue => SoulEquipmentKind.Blue,
            DanmakuSoulColor.Cyan => SoulEquipmentKind.Cyan,
            DanmakuSoulColor.Yellow => SoulEquipmentKind.Yellow,
            DanmakuSoulColor.Green => SoulEquipmentKind.Green,
            DanmakuSoulColor.Orange => SoulEquipmentKind.Orange,
            DanmakuSoulColor.Purple => SoulEquipmentKind.Purple,
            _ => default,
        };
        return color is not DanmakuSoulColor.Red;
    }

    internal static string ImagePath(SoulEquipmentKind kind) => kind switch
    {
        SoulEquipmentKind.Blue => "res://BBT_STR/images/equipments/blueshoe.png",
        SoulEquipmentKind.Cyan => "res://BBT_STR/images/equipments/cyanknife.png",
        SoulEquipmentKind.Yellow => "res://BBT_STR/images/equipments/yellowgun.png",
        SoulEquipmentKind.Green => "res://BBT_STR/images/equipments/greenpan.png",
        SoulEquipmentKind.Orange => "res://BBT_STR/images/equipments/orangegloves.png",
        SoulEquipmentKind.Purple => "res://BBT_STR/images/equipments/purplebook.png",
        _ => "res://BBT_STR/images/equipments/blueshoe.png",
    };
}
