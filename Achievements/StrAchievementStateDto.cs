namespace BBT_STR.Achievements;

/// <summary>Steam 账号级成就进度（SaveScope.Global，走 RitsuLib 云同步）。</summary>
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
}
