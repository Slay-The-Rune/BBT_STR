using Godot;

namespace BBT_STR.Combat;

/// <summary>读取弹幕设置并轮询按键（支持多绑与 <c>action:</c> 令牌）。</summary>
internal static class DanmakuInput
{
    private static DanmakuSettingsDto _settings = new();
    private static readonly Dictionary<string, DanmakuBinding> Bindings = new(StringComparer.Ordinal);

    internal static void UseSettings(DanmakuSettingsDto settings)
    {
        _settings = settings;
        Bindings.Clear();
        PlayKeys.Clear();
        foreach (var row in ControlBinding.All)
            if (!row.Debug)
                foreach (var name in row.Keys(settings))
                    PlayKeys.UnionWith(Resolve(name).Keys);
    }

    private static readonly HashSet<Key> PlayKeys = [];
    internal static bool IsPlayKey(Key key) => PlayKeys.Contains(key);

    internal static DanmakuSettingsDto GetSettings() => _settings;

    private static DanmakuTouchPad? Pad => SoulSimulation.Practice?.Pad ?? (StrControlsPanel.IsOpen ? null : DanmakuArenaHost.TouchPad);
    private static bool Touch(TouchAction action) => Pad?.IsDown(action) == true;

    internal static (bool Left, bool Right, bool Up, bool Down) ReadMoveKeys()
    {
        var settings = GetSettings();
        var stick = Pad?.Direction ?? Vector2.Zero;
        return (stick.X < 0 || Touch(TouchAction.Left) || IsAnyHeld(settings.MoveLeft),
            stick.X > 0 || Touch(TouchAction.Right) || IsAnyHeld(settings.MoveRight),
            stick.Y < 0 || Touch(TouchAction.Up) || IsAnyHeld(settings.MoveUp),
            stick.Y > 0 || Touch(TouchAction.Down) || IsAnyHeld(settings.MoveDown));
    }

    internal static Vector2 ReadMoveDirection()
    {
        var keys = ReadMoveKeys();
        return new Vector2((keys.Right ? 1 : 0) - (keys.Left ? 1 : 0),
            (keys.Down ? 1 : 0) - (keys.Up ? 1 : 0));
    }

    internal static bool IsJumpHeld() => Touch(TouchAction.Jump) || IsAnyHeld(GetSettings().Jump);

    internal static bool IsDashHeld() => Touch(TouchAction.Dash) || IsAnyHeld(GetSettings().Dash);

    internal static bool IsGrabHeld() => Touch(TouchAction.Grab) || IsAnyHeld(GetSettings().Grab);

    internal static bool IsShootHeld() => Touch(TouchAction.Shoot) || IsAnyHeld(_settings.Shoot);

    // Touch Fire retains tap-to-fire / hold-to-charge independently of keyboard bindings.
    internal static bool IsYellowChargeHeld() => Touch(TouchAction.Shoot) || IsAnyHeld(_settings.YellowCharge);

    internal static bool IsOrangeChargeHeld() => Touch(TouchAction.Charge) || IsAnyHeld(_settings.OrangeCharge);

    internal static bool IsToggleSoulsHeld() => IsAnyHeld(_settings.ToggleSouls);

    internal static bool IsTimeStopHeld() => Touch(TouchAction.Stop) || IsAnyHeld(GetSettings().TimeStop);

    internal static bool IsSplitSwitchHeld() => Touch(TouchAction.Switch) || IsAnyHeld(_settings.SplitSwitch);

    internal static bool IsSlowMoveHeld() => Touch(TouchAction.Slow) || IsAnyHeld(_settings.SlowMove);

    /// <summary>联机其他灵魂不透明度（0–1）。</summary>
    internal static float GetMultiplayerSoulAlpha() =>
        Mathf.Clamp(GetSettings().MultiplayerSoulOpacity, 0, 10) / 10f;

    internal static bool IsAnyHeld(IReadOnlyList<string>? bindings)
    {
        if (SoulSimulation.IsPractice || StrControlsPanel.IsOpen || bindings == null || bindings.Count == 0)
            return false;

        for (var i = 0; i < bindings.Count; i++)
        {
            if (IsBindingHeld(bindings[i]))
                return true;
        }

        return false;
    }

    private static DanmakuBinding Resolve(string text)
    {
        if (!Bindings.TryGetValue(text, out var binding))
            Bindings[text] = binding = DanmakuBinding.Parse(text);
        return binding;
    }

    internal static bool IsBindingHeld(string? bindingText)
    {
        if (string.IsNullOrWhiteSpace(bindingText))
            return false;

        var binding = Resolve(bindingText);

        if (binding.Action is { } action)
            return InputMap.HasAction(action) && Input.IsActionPressed(action);

        foreach (var key in binding.Keys)
            if (!Input.IsKeyPressed(key))
                return false;
        return binding.Keys.Length != 0;
    }
}
