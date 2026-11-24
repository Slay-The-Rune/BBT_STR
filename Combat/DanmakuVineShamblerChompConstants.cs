namespace BBT_STR.Combat;

/// <summary>
/// 藤蔓蹒跚者大啃（<c>id=50</c>）的手感参数。预警要读得清，啃下去要干脆。
/// </summary>
internal static class DanmakuVineShamblerChompConstants
{
    internal const int BiteCount = 6;

    /// <summary>嘴和框右缘之间留出的空隙，避免框埋进身体里。</summary>
    internal const float MouthGapPx = 36f;

    /// <summary>回退嘴部位置相对于身体中心的 X 偏移（藤蔓蹒跚者面朝左，嘴在中心左侧约 160px）。</summary>
    internal const float ShamblerMouthOffsetX = -160f;

    /// <summary>回退嘴部位置相对于身体中心的 Y 偏移（嘴比中心偏上约 18px）。</summary>
    internal const float ShamblerMouthOffsetY = -18f;

    /// <summary>即使已经贴着嘴，也至少被藤蔓推这么远，动作才读得出来。</summary>
    internal const float MinPushPx = 96f;

    /// <summary>框同时还被往下推超过这么多像素时，从上边再压几根藤。纯水平推不画它们。</summary>
    internal const float TopPushMinPx = 8f;

    internal const float PushSeconds = 0.46f;

    /// <summary>预警还能看清缺口，但站着不动来不及走出被啃的区域。</summary>
    internal const float TelegraphSeconds = 0.42f;

    /// <summary>原版 <c>WithAttackerAnim("Chomp", 0.4f)</c>：嘴合上时缺口才消失。</summary>
    internal const float BiteWindupSeconds = 0.4f;

    internal const float AfterBiteSeconds = 0.16f;

    /// <summary>咬在重心一侧时，框顺着力矩转过的角度下限。</summary>
    internal const float RotateMinDegrees = 28f;

    /// <summary>不受咬点偏移加成时的角度上限。</summary>
    internal const float RotateMaxDegrees = 64f;

    /// <summary>咬点离重心越远，再加这么多度，但不超过这一截。</summary>
    internal const float RotateTorqueDegrees = 24f;

    /// <summary>欠阻尼弹簧的自然频率。越大，拧过去越快。</summary>
    internal const float SpringOmega = 10.5f;

    /// <summary>阻尼比。小于 1 才会冲过落点再荡回来。</summary>
    internal const float SpringZeta = 0.4f;

    /// <summary>弹簧收到落点附近的时间。</summary>
    internal const float SpringSeconds = 0.95f;

    /// <summary>原版 <c>WithAttackerAnim("SwipePower", 0.4f)</c>：这一帧是挥击打中、框转得最快的时候。</summary>
    internal const float SwipeImpactSeconds = 0.4f;

    /// <summary>起手。挥击已经开始，框先不动，等蹒跚者抡起来再跟着转。</summary>
    internal const float SwipeWindupSeconds = 0.16f;

    /// <summary>新角度站住。框停的时候挥击也收势，而不是框先转完动画还在挥。</summary>
    internal const float SwipeSettleSeconds = 0.16f;

    /// <summary>心形中心再往嘴的方向探这一点也算被啃到，贴着缺口站不算躲开。</summary>
    internal const float MouthEatBiasPx = 16f;

    /// <summary>
    /// 灵魂被啃进嘴里之后，大啃停在中段的时间。
    /// 下一口的预警、啃击和挥击都等这段结束再开始，整段节奏后移，不会叠在消化上。
    /// </summary>
    internal const float DigestSeconds = 0.9f;

    /// <summary>消化时停在 <c>attack_chomp</c> 时长的这个比例。0.5 是片段正中。</summary>
    internal const float DigestMidFraction = 0.5f;

    /// <summary>中段来回蹭的半宽，占整段时长的比例。只在这几帧里轻轻嚼。</summary>
    internal const float DigestMidWindowFraction = 0.06f;

    /// <summary>中段来回蹭的频率。</summary>
    internal const float DigestChewHz = 1.25f;

    /// <summary>消化时身体一挤一放的幅度。相对当前缩放，大约百分之四点五。</summary>
    internal const float DigestSquash = 0.045f;

    /// <summary>挤压脉冲的频率。</summary>
    internal const float DigestPulseHz = 2.15f;

    /// <summary>一口缺口的深度范围。比上一版深 25%，面积大约也多 25%。框还连成一块。</summary>
    internal const float BiteDepthMinPx = 90f;

    internal const float BiteDepthMaxPx = 130f;

    /// <summary>咬深不超过朝嘴方向剩余厚度的这个比例。0.28 的 1.25 倍。</summary>
    internal const float BiteDepthFraction = 0.35f;

    /// <summary>咬完朝嘴方向至少还留这么厚，心要有地方躲藤。</summary>
    internal const float BiteKeepMinPx = 156f;

    /// <summary>缺口占朝嘴那一段边缘的比例。</summary>
    internal const float BiteSpanMin = 0.50f;

    internal const float BiteSpanMax = 0.68f;

    /// <summary>切口上的齿。小于咬深，齿尖不会翻到框外。跟咬深一起放大 25%。</summary>
    internal const float BiteToothPx = 10f;

    /// <summary>一口去掉的面积不超过当前框的这个比例。原先 20%，放大 25% 后是 25%。</summary>
    internal const float BiteMaxAreaFraction = 0.25f;

    /// <summary>
    /// 留下的框必须放得下心。判定是 16px，玩法区再向内收 <see cref="GameplayInsetPx"/>，
    /// 所以视觉多边形里至少要有一块这么大的正方形。
    /// </summary>
    internal const float MinKeptSoulPx = 16f + GameplayInsetPx * 2f;

    /// <summary>咀嚼时同时在场的紧绕藤蔓。最后一口少一根，框更小。</summary>
    internal const int ChewVinesPerBite = 2;

    internal const int ChewVinesFinalBite = 1;

    /// <summary>原版大啃触发，对应骨架 <c>attack_chomp</c>。</summary>
    internal const string ChompAnim = "Chomp";

    /// <summary>原版挥击触发，对应骨架 <c>attack_swipe</c>。</summary>
    internal const string SwipeAnim = "SwipePower";

    /// <summary>吐灵魂时倒放的原版啃食片段。</summary>
    internal const string ChompSpine = "attack_chomp";

    internal const string ChompSfx = "event:/sfx/enemy/enemy_attacks/vine_shambler/vine_shambler_chomp";

    internal const string SwipeSfx = "event:/sfx/enemy/enemy_attacks/vine_shambler/vine_shambler_defensive_swipe";

    /// <summary>灵魂比描边再收进一圈，心形不会卡在绿边上。</summary>
    internal const float GameplayInsetPx = 6f;

    /// <summary>推到位之后，左边和上边的藤蔓收回屏幕外的时间。</summary>
    internal const float VineRetractSeconds = 0.38f;

    internal const float SpitWindupSeconds = 0.34f;

    /// <summary>吐出速度。斜着飞到最左边时，飞行时间按这段距离现算，不提前截断。</summary>
    internal const float SpitSpeedPxPerSec = 820f;

    /// <summary>
    /// 吐出方向相对正左（冲向框上远离嘴的一边）的俯角，单位度。
    /// 正值往画面下方偏。灵魂从嘴外侧斜着飞，落在框的最左一条边上。
    /// 角度大到会先飞出上下边时会收一点，保证还是撞在最左边。
    /// </summary>
    internal const float SpitAngleDegrees = 18f;

    /// <summary>吐出途中心形自转的角速度（弧度/秒）。朝向先对准飞行方向，再接着转。</summary>
    internal const float SpitSpinRadiansPerSec = 8.2f;

    internal const float SpitStartGapPx = 58f;

    internal const float SpitMaxSeconds = 0.7f;

    internal const float RestoreSeconds = 0.42f;

    /// <summary>最后一口之后、框还原之前的短停。</summary>
    internal const float PauseBeforeRestoreSeconds = 0.08f;
}
