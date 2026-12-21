namespace BBT_STR.Achievements;

/// <summary>账号级本地成就进度。</summary>
public sealed class StrAchievementStateDto
{
    public int Version { get; set; } = 1;

    /// <summary>成就名 → Unix 秒。</summary>
    public Dictionary<string, long> UnlockedUnix { get; set; } = new();

    public int UsedSoulColorsMask { get; set; }

    public int MaxTpPercent { get; set; }

    public int MaxIFrameMs { get; set; }

    public string? RunFingerprint { get; set; }

    public int RunActIndex { get; set; }

    public bool RunBulletHit { get; set; }

    public bool RunHadDanmaku { get; set; }

    public bool ActBulletHit { get; set; }

    public bool ActHadDanmaku { get; set; }

    public bool DiedThisLife { get; set; }

    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }
}
