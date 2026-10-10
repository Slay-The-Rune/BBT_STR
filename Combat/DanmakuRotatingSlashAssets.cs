namespace BBT_STR.Combat;

/// <summary>Rotating Slash 贴图（对齐 Deltarune <c>spr_rk_quickslash_marker*</c> / <c>spr_knight_slash_mark</c>）。</summary>
internal static class DanmakuRotatingSlashAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/bullet/effigy/rotating-slash";

    /// <summary>黑线预警（<c>spr_rk_quickslash_marker</c> frame 0）。</summary>
    internal const string Marker = Root + "/marker_0.png";

    /// <summary>红色渐变预警（<c>spr_rk_quickslash_marker_gradient</c> frame 0，灰度芯线+白晕，靠 Modulate 染色）。</summary>
    internal const string MarkerGradient = Root + "/marker_gradient_0.png";

    /// <summary>斩击粒子痕。</summary>
    internal const string SlashMark = Root + "/slash_mark.png";
}
