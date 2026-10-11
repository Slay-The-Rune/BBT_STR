namespace BBT_STR.Combat;

/// <summary>
/// 藤蔓蹒跚者大啃（<c>id=50</c>）的手感参数。预警要读得清，啃下去要干脆。
/// </summary>
internal static class DanmakuVineShamblerChompConstants
{
    internal const int BiteCount = 4;

    /// <summary>嘴和框右缘之间留出的空隙，避免框埋进身体里。</summary>
    internal const float MouthGapPx = 72f;

    /// <summary>即使已经贴着嘴，也至少被藤蔓推这么远，动作才读得出来。</summary>
    internal const float MinPushPx = 96f;

    internal const float PushSeconds = 0.46f;

    /// <summary>不规则预警单独亮着的时间，够看清缺口再走。</summary>
    internal const float TelegraphSeconds = 0.68f;

    /// <summary>原版 <c>WithAttackerAnim("Chomp", 0.4f)</c>：嘴合上时缺口才消失。</summary>
    internal const float BiteWindupSeconds = 0.4f;

    internal const float AfterBiteSeconds = 0.16f;

    /// <summary>挥击把框逆时针拧过的角度。</summary>
    internal const float RotateDegrees = 16f;

    /// <summary>原版挥击动画的出招时间，框跟着这一下转。</summary>
    internal const float RotateSeconds = 0.4f;

    /// <summary>沿朝向嘴的轴，咬掉当前跨度的这一比例。要看得出被啃掉一大块。</summary>
    internal const float BiteDepthRatio = 0.34f;

    internal const float BiteDepthMinPx = 96f;

    internal const float BiteDepthMaxPx = 124f;

    /// <summary>缺口锯齿的幅度。小于咬深，避免牙齿互相咬穿。</summary>
    internal const float JaggedAmplitudePx = 22f;

    internal const int JaggedSamples = 12;

    /// <summary>锯齿最深停在框心这一侧，中心和心形都还站得下。</summary>
    internal const float CoreKeepPx = 40f;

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
