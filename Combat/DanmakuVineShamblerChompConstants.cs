namespace BBT_STR.Combat;

/// <summary>
/// 藤蔓蹒跚者大啃（<c>id=50</c>）的手感参数。预警要读得清，啃下去要干脆。
/// </summary>
internal static class DanmakuVineShamblerChompConstants
{
    internal const int BiteCount = 4;

    /// <summary>嘴和框右缘之间留出的空隙，避免框埋进身体里。</summary>
    internal const float MouthGapPx = 36f;

    /// <summary>回退嘴部位置相对于身体中心的 X 偏移（藤蔓蹒跚者面朝左，嘴在中心左侧约 160px）。</summary>
    internal const float ShamblerMouthOffsetX = -160f;

    /// <summary>回退嘴部位置相对于身体中心的 Y 偏移（嘴比中心偏上约 18px）。</summary>
    internal const float ShamblerMouthOffsetY = -18f;

    /// <summary>即使已经贴着嘴，也至少被藤蔓推这么远，动作才读得出来。</summary>
    internal const float MinPushPx = 96f;

    internal const float PushSeconds = 0.46f;

    /// <summary>预警还能看清缺口，但站着不动来不及走出被啃的区域。</summary>
    internal const float TelegraphSeconds = 0.42f;

    /// <summary>原版 <c>WithAttackerAnim("Chomp", 0.4f)</c>：嘴合上时缺口才消失。</summary>
    internal const float BiteWindupSeconds = 0.4f;

    internal const float AfterBiteSeconds = 0.16f;

    /// <summary>
    /// 挥击把框逆时针拧到下一条完整的边上。引入小幅随机摆动（如 82°~98°），不再机械地每次恰好 90°。
    /// </summary>
    internal const float RotateDegrees = 90f;

    /// <summary>挥击旋转角度随机偏移最大值（度）。</summary>
    internal const float RotateJitterDegrees = 8f;

    /// <summary>原版 <c>WithAttackerAnim("SwipePower", 0.4f)</c>：这一帧是挥击打中、框转得最快的时候。</summary>
    internal const float SwipeImpactSeconds = 0.4f;

    /// <summary>起手。挥击已经开始，框先不动，等蹒跚者抡起来再跟着转。</summary>
    internal const float SwipeWindupSeconds = 0.16f;

    /// <summary>
    /// 框转动的时间，慢—快—慢。中点对准 <see cref="SwipeImpactSeconds"/>：
    /// 起手 0.16 加上这一段的一半 0.24，正好是 0.40。
    /// </summary>
    internal const float SwipeRotateSeconds = 0.48f;

    /// <summary>新角度站住。框停的时候挥击也收势，而不是框先转完动画还在挥。</summary>
    internal const float SwipeSettleSeconds = 0.16f;

    /// <summary>第一口停在框心左侧这么远，站在正中或靠嘴的一侧都会进缺口。</summary>
    internal const float CenterThreatPx = 64f;

    /// <summary>心形中心再往嘴的方向探这一点也算被啃到，贴着缺口站不算躲开。</summary>
    internal const float MouthEatBiasPx = 16f;

    /// <summary>安全角贴着嘴的那条边往里收的锯齿，避免心形被齿尖切出去。</summary>
    internal const float PocketToothPx = 8f;

    /// <summary>缺口锯齿的幅度。小于咬深，避免牙齿互相咬穿。</summary>
    internal const float JaggedAmplitudePx = 22f;

    internal const int JaggedSamples = 12;

    /// <summary>安全口袋至少要放下整颗心。更小的话就改啃嘴边，不再缩。</summary>
    internal const float PocketMinPx = 80f;

    /// <summary>上一口站住的人离新口袋至少这么远。不够就缩小间距，但仍把他们留在缺口里。</summary>
    internal const float PocketClearPx = 24f;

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

    internal const int VineCount = 5;

    internal const float SpitWindupSeconds = 0.34f;

    internal const float SpitSpeedPxPerSec = 820f;

    internal const float SpitStartGapPx = 58f;

    internal const float SpitMaxSeconds = 0.7f;

    internal const float RestoreSeconds = 0.42f;

    /// <summary>最后一口之后、框还原之前的短停。</summary>
    internal const float PauseBeforeRestoreSeconds = 0.08f;
}
