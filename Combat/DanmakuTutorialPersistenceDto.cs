namespace BBT_STR.Combat;

/// <summary>RitsuLib ModDataStore（Profile 存档）：弹幕提示进度。</summary>
public sealed class DanmakuTutorialPersistenceDto
{
    public int Version { get; set; } = 3;

    public bool ClearedByrdonisEntry { get; set; }

    // Keep the original field names for profiles that already saw the combined co-op tutorial.
    public bool HasSeenSlowMoveHint { get; set; }

    public bool SlowMoveHintEligible { get; set; } = true;
}
