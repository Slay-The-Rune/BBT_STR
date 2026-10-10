namespace BBT_STR.Combat;

/// <summary>RitsuLib ModDataStore（Profile 存档）：弹幕提示进度。</summary>
public sealed class DanmakuTutorialPersistenceDto
{
    public int Version { get; set; } = 3;

    /// <summary>
    /// 按 X 减缓灵魂提示是否已在该 Profile 展示过。
    /// 每个存档仅展示一次，且仅在首次抵达「弹幕战玩家第 2 回合」时触发。
    /// </summary>
    public bool HasSeenSlowMoveHint { get; set; }

    /// <summary>
    /// 是否仍可在下一次抵达「弹幕战玩家第 2 回合」时尝试展示 X 键提示。
    /// 一旦某场弹幕战进入玩家第 2 回合即消费（无论是否实际播出台词）。
    /// </summary>
    public bool SlowMoveHintEligible { get; set; } = true;
}
