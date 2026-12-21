namespace BBT_STR.Combat;

/// <summary>弹幕控制与显示设置。</summary>
internal sealed class DanmakuSettingsDto
{
    public TouchControlMode TouchControls { get; set; } = TouchControlMode.Auto;

    public List<TouchScheme> TouchLayouts { get; set; } = [];

    public List<string> MoveUp { get; set; } = ["W", "Up"];

    public List<string> MoveDown { get; set; } = ["S", "Down"];

    public List<string> MoveLeft { get; set; } = ["A", "Left"];

    public List<string> MoveRight { get; set; } = ["D", "Right"];

    public List<string> Jump { get; set; } =
        ["Z", "Space", "Enter", "KpEnter", "action:ui_accept"];

    public List<string> Dash { get; set; } = ["Shift", "C", "Ctrl"];

    /// <summary>蓝魂抓墙（Celeste Grab，默认 X / V）。</summary>
    public List<string> Grab { get; set; } = ["X", "V"];

    public List<string> Shoot { get; set; } =
        ["Z", "Enter", "KpEnter", "action:ui_accept"];

    /// <summary>青色魂时间停止（默认 Z）。</summary>
    public List<string> TimeStop { get; set; } = ["Z"];

    /// <summary>多人联机下其他玩家灵魂不透明度，0=全透明，10=不透明。</summary>
    public int MultiplayerSoulOpacity { get; set; } = 10;

    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }

    internal void Validate()
    {
        if (!Enum.IsDefined(TouchControls))
            TouchControls = TouchControlMode.Auto;
        TouchLayouts ??= [];
        MultiplayerSoulOpacity = Math.Clamp(MultiplayerSoulOpacity, 0, 10);
        foreach (var row in ControlBinding.All)
        {
            var list = row.Keys(this);
            if (list == null)
                throw new InvalidDataException("Missing binding list " + row.Id);
            list.RemoveAll(string.IsNullOrWhiteSpace);
        }
    }
}

internal sealed record ControlBinding(string Id, Func<DanmakuSettingsDto, List<string>> Keys, bool Modifier = false)
{
    internal static readonly ControlBinding[] All =
    [
        new("moveUp", s => s.MoveUp),
        new("moveDown", s => s.MoveDown),
        new("moveLeft", s => s.MoveLeft),
        new("moveRight", s => s.MoveRight),
        new("jump", s => s.Jump),
        new("dash", s => s.Dash, true),
        new("grab", s => s.Grab),
        new("shoot", s => s.Shoot),
        new("timeStop", s => s.TimeStop),
    ];

    internal void Edit(DanmakuSettingsDto draft, int index, string? binding)
    {
        var keys = Keys(draft);
        if (binding == null)
        {
            if (index >= 0 && index < keys.Count)
                keys.RemoveAt(index);
            return;
        }
        var normalized = DanmakuBinding.Normalize(binding);
        if (keys.Any(k => string.Equals(DanmakuBinding.Normalize(k), normalized, StringComparison.OrdinalIgnoreCase)))
            return;
        if (index < 0)
            keys.Add(normalized);
        else if (index < keys.Count)
            keys[index] = normalized;
    }
}
