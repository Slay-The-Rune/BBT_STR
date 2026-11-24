namespace BBT_STR.Combat;

/// <summary>
/// 红宝石各敌人「每回合平均时长」对齐到同一档。
/// 模型（默认方框内边 336px = 360 − 12×2；代表突进路程 450px；弩箭飞 0.35s）：
/// <list type="bullet">
/// <item>有弹场的招加上开框 0.62s + 收框 0.60s = <see cref="ArenaChromeSeconds"/>。</item>
/// <item>斧飞行按 <c>hspeed</c> 在 −7.6～−9.1 上均匀抽样的平均 4.495s，再除以 <see cref="SwingTimeScale"/>（路径不变）。</item>
/// <item>怒吼不进弹场，不计入暴徒平均。装填不进弹场，时长按这里的空等算进弩手平均。</item>
/// <item>格挡 <c>GainBlock</c> 的原版耗时不在本仓库，表里不算。</item>
/// </list>
/// 改前（同一模型）d=0：斧 6.81、刺客 9.72、暴徒 4.28、弩手 2.81，最大差 6.91。
/// d≥1：斧 7.03、刺客 8.89、暴徒 4.28、弩手 3.97，最大差 4.92。
/// 改后各敌人平均都是 <see cref="TurnSeconds"/>，最大差 0.01s 以内（d≥1 挥舞尾数四舍五入）。
/// </summary>
internal static class DanmakuRubyRaiderPace
{
    internal const float TurnSeconds = 7.34f;

    internal const float ArenaChromeSeconds = 1.22f;

    /// <summary>有弹场的招，扣掉开合框之后要落在这一段里。</summary>
    internal const float PatternSeconds = TurnSeconds - ArenaChromeSeconds;

    /// <summary>弧线时间缩放。1.2 是原先 1.5 再放慢 20%，路径不变，飞得更慢。</summary>
    internal const float SwingTimeScale = 1.2f;

    internal const float SwingPreSeconds = 0.12f;

    /// <summary>d=0 相邻斧 44 帧。飞行被时间缩放缩短后，尾差 0.07s 补到整回合。</summary>
    internal const float SwingIntervalD0Seconds = 44f / 30f;

    internal const float SwingTailD0Seconds = 0.07f;

    /// <summary>d≥1 四把，间隔 30 帧。核心已经 7.34s，不再加尾。</summary>
    internal const float SwingIntervalD1Seconds = 1f;

    internal const float SwingTailD1Seconds = 0f;

    internal const float HeavyEnterSeconds = 0.75f;

    internal const float HeavyLiftSeconds = 1.05f;

    internal const float HeavyPeakSeconds = 1.80f;

    internal const float HeavySlamSeconds = 0.30f;

    /// <summary>3.90s 的斧身动作之后，空等补满 <see cref="PatternSeconds"/>。</summary>
    internal const float HeavyTailSeconds = PatternSeconds - (HeavyEnterSeconds + HeavyLiftSeconds + HeavyPeakSeconds + HeavySlamSeconds);

    internal const float KillshotOpenSeconds = 0.24f;

    internal const float KillshotTrackSeconds = 1f;

    internal const float KillshotLockedHoldSeconds = 0.45f;

    /// <summary>代表路程 450px。速度见致命射击里的 <c>DashSpeed</c>。</summary>
    internal const float KillshotDashModelSeconds = 0.63f;

    internal const float KillshotPierceSeconds = 0.70f;

    /// <summary>回位盖住返程残影的 1 秒淡出（<c>fadeSpeed = 0.02</c>）。</summary>
    internal const float KillshotSlideSeconds = 1.02f;

    internal const float BeatWindupSeconds = 0.42f;

    /// <summary>
    /// 拳穿过框的时间。加长会变慢，尾差 <see cref="BeatTailSeconds"/> 自动缩短，回合模型仍是 <see cref="PatternSeconds"/>。
    /// </summary>
    internal const float BeatStrikeSeconds = 0.55f;

    internal const float BeatGapSeconds = 0.56f;

    /// <summary>拳打穿后停在终点淡完的那一截，算在每一拳的时长里。</summary>
    internal const float BeatFadeOverrunSeconds = 0.08f;

    internal const float BeatTailSeconds = PatternSeconds - 3f * (BeatWindupSeconds + BeatStrikeSeconds + BeatFadeOverrunSeconds + BeatGapSeconds);

    internal const float FireAimSeconds = 1.5f;

    internal const float FireBoltModelSeconds = 0.35f;

    internal const float FireGapD0Seconds = 0.64f;

    internal const float FireTailD0Seconds = PatternSeconds - 2f * (FireAimSeconds + FireBoltModelSeconds) - FireGapD0Seconds;

    internal const float FireGapD1Seconds = 0.25f;

    internal const float FireTailD1Seconds = PatternSeconds - 3f * (FireAimSeconds + FireBoltModelSeconds) - 2f * FireGapD1Seconds;

    /// <summary>装填动画和空等叠在一起，整段就是 <see cref="TurnSeconds"/>，不另加。</summary>
    internal const float ReloadAnimSeconds = 0.25f;
}
