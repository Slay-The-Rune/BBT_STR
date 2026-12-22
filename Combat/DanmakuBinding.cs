using Godot;

namespace BBT_STR.Combat;

/// <summary>Parse saved key names once. Action names are case-sensitive and may contain '+'.</summary>
internal sealed record DanmakuBinding(string? Action, Key[] Keys)
{
    private const string Prefix = "action:";

    internal static DanmakuBinding Parse(string raw)
    {
        var text = raw.Trim();
        if (text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = text[Prefix.Length..].Trim();
            return new(name.Length > 0 ? name : null, []);
        }

        var parts = text == "+" ? [text] : text.Split('+', StringSplitOptions.TrimEntries);
        var keys = new Key[parts.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            var key = ParseKey(parts[i]);
            if (key == Key.None)
                return new(null, []); // Never accept part of a malformed chord.
            keys[i] = key;
        }
        return new(null, keys);
    }

    private static Key ParseKey(string name)
    {
        // Enum.TryParse treats a digit as the numeric enum value, e.g. "1" is not Key.Key1.
        if (name.Length == 1 && name[0] is >= '!' and <= '~')
            return (Key)char.ToUpperInvariant(name[0]);

        var token = name.Replace(" ", "").ToLowerInvariant();
        return token switch
        {
            "ctrl" or "control" or "leftctrl" or "rightctrl" or "lctrl" or "rctrl"
                or "leftcontrol" or "rightcontrol" or "lcontrol" or "rcontrol" => Key.Ctrl,
            "leftshift" or "rightshift" or "lshift" or "rshift" => Key.Shift,
            "leftalt" or "rightalt" or "lalt" or "ralt" => Key.Alt,
            "win" or "cmd" or "command" or "leftmeta" or "rightmeta" or "lmeta" or "rmeta"
                or "leftcmd" or "rightcmd" or "lcmd" or "rcmd" or "leftcommand" or "rightcommand" => Key.Meta,
            "return" => Key.Enter,
            "esc" => Key.Escape,
            _ => Enum.TryParse<Key>(token, true, out var key) && Enum.IsDefined(key) ? key : Key.None,
        };
    }

    internal static string Normalize(string raw)
    {
        var binding = Parse(raw);
        if (binding.Action != null)
            return Prefix + binding.Action;
        return binding.Keys.Length == 0 ? raw.Trim() : string.Join("+", binding.Keys);
    }
}
