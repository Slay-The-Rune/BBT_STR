namespace BBT_STR.Events;

/// <summary>苔藓房间跑局存档：未选择时保存退出与蛋树解锁状态。</summary>
public sealed class MossRoomRunDataDto
{
    public bool EggTreeUnlocked { get; set; }

    /// <summary>玩家仍停在苔藓事件初始页、尚未做出选择。</summary>
    public bool AwaitingChoice { get; set; }

    /// <summary>
    /// 蛋树彩蛋 BGM（钢琴曲）已锁定：一旦随机到该曲，本局后续进入蛋树不再重 roll。
    /// </summary>
    public bool EggTreePianoBgmLocked { get; set; }

    /// <summary>
    /// 蛋树 BGM 抽取代数：保存退出（未锁定钢琴曲）时递增，保证重进可换曲且联机一致。
    /// </summary>
    public int EggTreeBgmRollIndex { get; set; }
}
