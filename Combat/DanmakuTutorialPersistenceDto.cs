namespace BBT_STR.Combat;

/// <summary>按游戏档案记录的弹幕提示进度。</summary>
public sealed class DanmakuTutorialPersistenceDto
{
    public int Version { get; set; } = 3;

    public bool ClearedByrdonisEntry { get; set; }

    // Keep the original field names for profiles that already saw the combined co-op tutorial.
    public bool HasSeenSlowMoveHint { get; set; }

    public bool SlowMoveHintEligible { get; set; } = true;

    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }
}
