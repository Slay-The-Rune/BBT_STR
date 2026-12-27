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

    // A legacy save has just Shoot for all three actions. Copy it once, including an
    // intentionally empty list. Subsequent edits and saves are independent.
    private List<string>? _yellowCharge, _orangeCharge;
    public List<string> YellowCharge { get => _yellowCharge ??= [.. Shoot]; set => _yellowCharge = value; }
    public List<string> OrangeCharge { get => _orangeCharge ??= [.. Shoot]; set => _orangeCharge = value; }
    public List<string> SlowMove { get; set; } = ["X"];
    public List<string> SplitSwitch { get; set; } = ["Z"];
    public List<string> ToggleSouls { get; set; } = ["H"];

    public List<string> DebugHit { get; set; } = ["F9"];
    public List<string> TpUp { get; set; } = ["Bracketright"];
    public List<string> TpDown { get; set; } = ["Bracketleft"];
    public List<string> TpBoost { get; set; } = ["Shift"];

    /// <summary>青色魂时间停止（默认 Z）。</summary>
    public List<string> TimeStop { get; set; } = ["Z"];

    /// <summary>多人联机下其他玩家灵魂不透明度，0=全透明，10=不透明。</summary>
    public int MultiplayerSoulOpacity { get; set; } = 10;

    // Opaque RRGGBB, independent of the gameplay SOUL mode and ally opacity.
    internal const string DefaultRedSoulColor = "FF0000";
    public string RedSoulColor { get; set; } = DefaultRedSoulColor;

    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }

    internal void Validate()
    {
        if (!Enum.IsDefined(TouchControls))
            TouchControls = TouchControlMode.Auto;
        TouchLayouts ??= [];
        MultiplayerSoulOpacity = Math.Clamp(MultiplayerSoulOpacity, 0, 10);
        RedSoulColor = RedSoulColor is { Length: 6 } && RedSoulColor.All(char.IsAsciiHexDigit)
            ? RedSoulColor.ToUpperInvariant()
            : DefaultRedSoulColor;
        foreach (var row in ControlBinding.All)
        {
            var list = row.Keys(this);
            if (list == null)
                throw new InvalidDataException("Missing binding list " + row.Id);
            list.RemoveAll(string.IsNullOrWhiteSpace);
        }
    }
}

internal sealed record ControlBinding(string Id, Func<DanmakuSettingsDto, List<string>> Keys, bool Modifier = false, bool Debug = false)
{
    internal static readonly ControlBinding[] All =
    [
        new("moveUp", s => s.MoveUp),
        new("moveDown", s => s.MoveDown),
        new("moveLeft", s => s.MoveLeft),
        new("moveRight", s => s.MoveRight),
        new("slowMove", s => s.SlowMove, true),
        new("jump", s => s.Jump),
        new("dash", s => s.Dash, true),
        new("grab", s => s.Grab),
        new("shoot", s => s.Shoot),
        new("yellowCharge", s => s.YellowCharge),
        new("orangeCharge", s => s.OrangeCharge),
        new("timeStop", s => s.TimeStop),
        new("splitSwitch", s => s.SplitSwitch),
        new("toggleSouls", s => s.ToggleSouls),
        new("debugHit", s => s.DebugHit, Debug: true),
        new("tpUp", s => s.TpUp, Debug: true),
        new("tpDown", s => s.TpDown, Debug: true),
        new("tpBoost", s => s.TpBoost, Modifier: true, Debug: true),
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
