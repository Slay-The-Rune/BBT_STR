using Godot;
using STS2RitsuLib.Data;
using STS2RitsuLib.RuntimeInput;
using STS2RitsuLib.Utils.Persistence;

namespace BBT_STR.Combat;

/// <summary>读取弹幕设置并轮询按键（支持多绑与 <c>action:</c> 令牌）。</summary>
internal static class DanmakuInput
{
    private static readonly Dictionary<string, Key> KeyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Up"] = Key.Up,
        ["Down"] = Key.Down,
        ["Left"] = Key.Left,
        ["Right"] = Key.Right,
        ["Space"] = Key.Space,
        ["Shift"] = Key.Shift,
        ["Ctrl"] = Key.Ctrl,
        ["Control"] = Key.Ctrl,
        ["Alt"] = Key.Alt,
        ["Enter"] = Key.Enter,
        ["Return"] = Key.Enter,
        ["KpEnter"] = Key.KpEnter,
        ["Escape"] = Key.Escape,
        ["Esc"] = Key.Escape,
    };

    internal static DanmakuSettingsDto GetSettings()
    {
        try
        {
            return ModDataStore.For(MainFile.ModId)
                .Get<DanmakuSettingsDto>(DanmakuSettingsRegistration.DataKey);
        }
        catch
        {
            return new DanmakuSettingsDto();
        }
    }

    private static bool Touch(TouchAction action) => DanmakuArenaHost.TouchPad?.IsDown(action) == true;

    internal static (bool Left, bool Right, bool Up, bool Down) ReadMoveKeys()
    {
        var settings = GetSettings();
        var stick = DanmakuArenaHost.TouchPad?.Direction ?? Vector2.Zero;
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

    internal static bool IsShootHeld() => Touch(TouchAction.Shoot | TouchAction.Charge) || IsAnyHeld(GetSettings().Shoot);

    internal static bool IsTimeStopHeld() => Touch(TouchAction.Stop) || IsAnyHeld(GetSettings().TimeStop);

    internal static bool IsSplitSwitchHeld() => Touch(TouchAction.Switch) || Input.IsKeyPressed(Key.Z);

    internal static bool IsSlowMoveHeld() => Touch(TouchAction.Slow) || Input.IsKeyPressed(DanmakuSoul.SlowMoveKey);

    /// <summary>联机其他灵魂不透明度（0–1）。</summary>
    internal static float GetMultiplayerSoulAlpha() =>
        Mathf.Clamp(GetSettings().MultiplayerSoulOpacity, 0, 10) / 10f;

    internal static bool IsAnyHeld(IReadOnlyList<string>? bindings)
    {
        if (bindings == null || bindings.Count == 0)
            return false;

        for (var i = 0; i < bindings.Count; i++)
        {
            if (IsBindingHeld(bindings[i]))
                return true;
        }

        return false;
    }

    internal static bool IsBindingHeld(string? bindingText)
    {
        if (string.IsNullOrWhiteSpace(bindingText))
            return false;

        var text = bindingText.Trim();
        if (RuntimeHotkeyService.TryNormalizeBinding(text, out var normalized) &&
            !string.IsNullOrWhiteSpace(normalized))
            text = normalized;

        const string actionPrefix = "action:";
        if (text.StartsWith(actionPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var action = text[actionPrefix.Length..].Trim();
            return action.Length > 0 && InputMap.HasAction(action) && Input.IsActionPressed(action);
        }

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;

        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (!IsModifierHeld(parts[i]))
                return false;
        }

        return IsKeyTokenHeld(parts[^1]);
    }

    private static bool IsModifierHeld(string token) =>
        token.ToLowerInvariant() switch
        {
            "ctrl" or "control" => Input.IsKeyPressed(Key.Ctrl),
            "alt" => Input.IsKeyPressed(Key.Alt),
            "shift" => Input.IsKeyPressed(Key.Shift),
            "meta" or "cmd" or "command" or "win" => Input.IsKeyPressed(Key.Meta),
            _ => IsKeyTokenHeld(token),
        };

    private static bool IsKeyTokenHeld(string token)
    {
        if (KeyAliases.TryGetValue(token, out var aliased))
            return Input.IsKeyPressed(aliased);

        if (Enum.TryParse(token, ignoreCase: true, out Key key) && key != Key.None)
            return Input.IsKeyPressed(key);

        if (token.Length == 1)
        {
            var ch = char.ToUpperInvariant(token[0]);
            if (ch is >= 'A' and <= 'Z' && Enum.TryParse(ch.ToString(), out Key letter))
                return Input.IsKeyPressed(letter);
        }

        return false;
    }
}
