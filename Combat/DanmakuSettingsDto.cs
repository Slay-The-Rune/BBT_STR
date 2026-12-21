using STS2RitsuLib.RuntimeInput;

namespace BBT_STR.Combat;

/// <summary>弹幕控制与显示设置（持久化到 ModDataStore）。</summary>
internal sealed class DanmakuSettingsDto
{
    public TouchControlMode TouchControls { get; set; } = TouchControlMode.Auto;

    public List<TouchScheme> TouchLayouts { get; set; } = [];

    public List<string> MoveUp { get; set; } = ["W", "Up"];

    public List<string> MoveDown { get; set; } = ["S", "Down"];

    public List<string> MoveLeft { get; set; } = ["A", "Left"];

    public List<string> MoveRight { get; set; } = ["D", "Right"];

    public List<string> Jump { get; set; } =
        ["Z", "Space", "Enter", "KpEnter", RuntimeHotkeyService.ActionBinding("ui_accept")];

    public List<string> Dash { get; set; } = ["Shift", "C", "Ctrl"];

    /// <summary>蓝魂抓墙（Celeste Grab，默认 X / V）。</summary>
    public List<string> Grab { get; set; } = ["X", "V"];

    public List<string> Shoot { get; set; } =
        ["Z", "Enter", "KpEnter", RuntimeHotkeyService.ActionBinding("ui_accept")];

    /// <summary>青色魂时间停止（默认 Z）。</summary>
    public List<string> TimeStop { get; set; } = ["Z"];

    /// <summary>多人联机下其他玩家灵魂不透明度，0=全透明，10=不透明。</summary>
    public int MultiplayerSoulOpacity { get; set; } = 10;
}
