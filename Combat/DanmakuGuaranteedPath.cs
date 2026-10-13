namespace BBT_STR.Combat;

/// <summary>
/// 必有通路：有伤子弹之间、子弹与框边之间至少留一条宽度 ≥ <c>2D</c> 的连通缝。
/// 各招的保底是「减颗数、不改速度」；这里只提供缝宽和下限间距，具体减颗由各 pattern 自己做。
/// </summary>
internal static class DanmakuGuaranteedPath
{
    internal const float CorridorSoulDiameters = 2f;

    internal static float MinCorridorWidth(float soulDiameter) =>
        CorridorSoulDiameters * Math.Max(0f, soulDiameter);

    /// <summary>
    /// 两颗相同圆判定的中心半间距。中心距为 <c>2·dx</c> 时，判定间隙是 <c>2·dx − hitDiameter</c>，
    /// 要 ≥ <c>2D</c>，所以 <c>dx ≥ (hitDiameter + 2D) / 2</c>。大墨滴判定直径 12 时即 <c>D + 6</c>。
    /// </summary>
    internal static float MinHalfSpacing(float hitDiameter, float soulDiameter) =>
        (Math.Max(0f, hitDiameter) + MinCorridorWidth(soulDiameter)) * 0.5f;
}
