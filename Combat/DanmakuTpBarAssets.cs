namespace BBT_STR.Combat;

/// <summary>Deltarune TP 条精灵路径（不含 example 参考图）。</summary>
internal static class DanmakuTpBarAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/tp";

    internal const string BarBackground = Root + "/bar/tensionbar.png";

    /// <summary>稳定填充（橙）。</summary>
    internal const string FillStable = Root + "/bar/tensionfilling_0.png";

    /// <summary>TP 减少时的过渡带（红）。</summary>
    internal const string FillDecrease = Root + "/bar/tensionfilling_1.png";

    /// <summary>TP 增加时的过渡带（白）。</summary>
    internal const string FillIncrease = Root + "/bar/tensionfilling_2.png";

    internal const string Marker = Root + "/bar/tensionmarker.png";

    /// <summary>缠结时绕在 TP 条外侧的藤蔓（191×877）。</summary>
    internal const string EntangledVinesWrap = "res://BBT_STR/images/overlays/entangled/TP_ent.png";

    /// <summary>缠结时盖在 TP 条上的藤蔓，像素尺寸与 <c>tensionbar</c> 相同。</summary>
    internal const string EntangledVines = "res://BBT_STR/images/overlays/entangled/TP_ent_b.png";

    internal const string BadgeFont = "res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf";

    internal const string TpLogo = Root + "/bar/tplogo.png";

    internal const string PercentSign = Root + "/bar/tp_percent.png";

    internal const string MaxLetterM = Root + "/alpha/M.png";

    internal const string MaxLetterA = Root + "/alpha/A.png";

    internal const string MaxLetterX = Root + "/alpha/X.png";

    private static readonly string[] DigitNames =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
    ];

    internal static string DigitPath(int digit) => $"{Root}/numbers/{DigitNames[digit]}.png";
}
