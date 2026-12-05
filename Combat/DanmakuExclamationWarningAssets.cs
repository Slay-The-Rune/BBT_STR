using Godot;

namespace BBT_STR.Combat;

/// <summary>感叹号预警精灵路径。</summary>
internal static class DanmakuExclamationWarningAssets
{
    private const string Root = "res://BBT_STR/images/danmaku/exclamationpoint";

    internal const string Frame0 = Root + "/exclamationpoint_0.png";

    internal const string Frame1 = Root + "/exclamationpoint_1.png";

    // 与两帧感叹号的前景色一致。
    internal static readonly Color Frame0Color = new("ff4040");
    internal static readonly Color Frame1Color = new("ffff80");
}
