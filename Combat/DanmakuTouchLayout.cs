using Godot;

namespace BBT_STR.Combat;

internal enum TouchControlMode { Auto, On, Off }
internal enum TouchMode { Blue, Red, Yellow, Cyan, Orange, Purple, Green, Split }

[Flags]
internal enum TouchAction
{
    None = 0, Jump = 1, Grab = 2, Dash = 4, Slow = 8, Shoot = 16, Stop = 32, Switch = 64,
    Charge = 128, Left = 256, Right = 512, Up = 1024, Down = 2048,
    // Keep each diagonal distinct for step timing, even when two steps share an axis.
    UpLeft = 4096, UpRight = 8192, DownLeft = 16384, DownRight = 32768,
}

// The delay is relative to the previous press, so a long hold can overlap the next step.
internal sealed class TouchStep
{
    public TouchAction Action { get; set; }
    public int DelayMs { get; set; }
    public int HoldMs { get; set; } = 80;
}

internal sealed class TouchButton
{
    public float X { get; set; }
    public float Y { get; set; }
    public int Size { get; set; } = 100;
    // Older layouts use a nonempty Name to mark even a one-step macro. Keep a
    // normal key's label separate so renaming it never changes hold/slide input.
    public string Name { get; set; } = "";
    public string CustomLabel { get; set; } = "";
    public List<TouchStep> Steps { get; set; } = [];

    internal bool Macro => Name.Length > 0;
    internal TouchAction Action => Steps[0].Action;

    internal void KeepFirstAction()
    {
        Name = "";
        Steps = [new TouchStep { Action = this.Action }];
    }

    internal static TouchButton Single(TouchAction action) => new() { Steps = [new() { Action = action }] };
    internal static TouchButton SuperDash() => new()
    {
        Name = "SuperDash",
        Steps = [new() { Action = TouchAction.Dash, HoldMs = 50 },
                 new() { Action = TouchAction.Jump, DelayMs = 80, HoldMs = 150 }],
    };
}

internal sealed class TouchScheme
{
    internal const int MaxButtons = 10, MaxSteps = 8, MaxDelay = 2000, MaxName = 20;
    public TouchMode Mode { get; set; }
    public TouchButton Stick { get; set; } = new() { X = 370f / 1920, Y = 1 - 184f / 1080 };
    public List<TouchButton> Buttons { get; set; } = [];

    internal static ReadOnlySpan<TouchAction> Directions =>
    [
        TouchAction.UpLeft, TouchAction.Up, TouchAction.UpRight,
        TouchAction.Left,                  TouchAction.Right,
        TouchAction.DownLeft, TouchAction.Down, TouchAction.DownRight,
    ];

    internal static TouchAction[] PrimaryActions(TouchMode mode) => mode switch
    {
        TouchMode.Blue => [TouchAction.Jump, TouchAction.Grab, TouchAction.Dash],
        TouchMode.Yellow => [TouchAction.Shoot, TouchAction.Slow],
        TouchMode.Cyan => [TouchAction.Stop, TouchAction.Slow],
        TouchMode.Orange => [TouchAction.Charge],
        TouchMode.Split => [TouchAction.Switch, TouchAction.Slow],
        TouchMode.Green => [],
        _ => [TouchAction.Slow],
    };

    internal static TouchAction[] Actions(TouchMode mode, bool includeDiagonals = false) => includeDiagonals
        ? [.. PrimaryActions(mode), .. Directions]
        : [.. PrimaryActions(mode), TouchAction.Left, TouchAction.Up, TouchAction.Down, TouchAction.Right];

    internal static TouchScheme Default(TouchMode mode)
    {
        var scheme = new TouchScheme { Mode = mode };
        var actions = PrimaryActions(mode);
        var count = actions.Length;
        for (var i = 0; i < count; i++)
        {
            var button = TouchButton.Single(actions[i]);
            var slot = count == 1 ? 1 : i + 3 - count;
            button.X = 1 - (slot switch { 0 => 478f, 1 => 296f, _ => 128f }) / 1920;
            button.Y = 1 - (slot switch { 0 => 124f, 1 => 150f, _ => 204f }) / 1080;
            scheme.Buttons.Add(button);
        }
        return scheme;
    }

    // Copy on edit. Missing profiles (including older saves) get defaults, while deliberately
    // empty profiles keep just the stick. Never mutate a live binding until Save is pressed.
    internal static TouchScheme Load(List<TouchScheme>? saved, TouchMode mode)
    {
        var source = saved?.FirstOrDefault(s => s?.Mode == mode);
        if (source?.Buttons == null || source.Stick == null) return Default(mode);
        var result = new TouchScheme { Mode = mode, Stick = CopyButton(source.Stick, mode, true) };
        foreach (var item in source.Buttons.Take(MaxButtons))
        {
            if (item == null) continue;
            var button = CopyButton(item, mode);
            if (button.Steps.Count > 0) result.Buttons.Add(button);
        }
        return result;
    }

    internal static TouchButton CopyButton(TouchButton item, TouchMode mode, bool stick = false)
    {
        var button = new TouchButton
        {
            X = float.IsFinite(item.X) ? Math.Clamp(item.X, 0, 1) : 0.5f,
            Y = float.IsFinite(item.Y) ? Math.Clamp(item.Y, 0, 1) : 0.5f,
            Size = Math.Clamp(item.Size, 65, 160),
        };
        if (stick) return button;
        button.Name = CleanName(item.Name);
        button.CustomLabel = CleanName(item.CustomLabel);
        // A macro converted to a single button also keeps its first direction.
        var available = Actions(mode, includeDiagonals: true);
        foreach (var step in (item.Steps ?? []).Take(button.Macro ? MaxSteps : 1))
        {
            if (step == null || !available.Contains(step.Action)) continue;
            button.Steps.Add(new TouchStep
            {
                Action = step.Action,
                DelayMs = button.Steps.Count == 0 ? 0 : Math.Clamp(step.DelayMs, 0, MaxDelay),
                HoldMs = Math.Clamp(step.HoldMs, 10, MaxDelay),
            });
        }
        return button;
    }

    internal static string CleanName(string? value) =>
        string.Concat((value ?? "").EnumerateRunes().Where(r => !System.Text.Rune.IsControl(r)).Take(MaxName)).Trim();
}

/// <summary>Shared by the editor, drawing and hit testing. Coordinates are fractions of the safe area.</summary>
internal readonly record struct TouchLayout(Rect2 Area, TouchScheme Scheme)
{
    internal float Scale => Math.Min(Area.Size.Y / 1080f, Area.Size.X / 1800f);
    internal Vector2 Stick => Center(Scheme.Stick);
    internal float StickRadius => Radius(Scheme.Stick);
    internal float Radius(TouchButton key) => (key == Scheme.Stick ? 132 : 74) * Scale * key.Size / 100;
    internal float HitRadius(TouchButton key) => Radius(key) * 1.12f;

    internal Vector2 Center(TouchButton key)
    {
        var margin = HitRadius(key);
        var pos = Area.Position + new Vector2(key.X, key.Y) * Area.Size;
        return pos.Clamp(Area.Position + new Vector2(margin, margin + 198 * Scale), Area.End - Vector2.One * margin);
    }

    internal TouchButton? Hit(Vector2 point)
    {
        if (point.DistanceTo(Stick) <= HitRadius(Scheme.Stick)) return Scheme.Stick;
        TouchButton? nearest = null;
        var best = float.MaxValue;
        foreach (var button in Scheme.Buttons)
        {
            var distance = point.DistanceTo(Center(button));
            if (distance <= HitRadius(button) && distance < best)
                (best, nearest) = (distance, button);
        }
        return nearest;
    }

    internal void Move(TouchButton key, Vector2 point)
    {
        var pos = (point - Area.Position) / Area.Size;
        (key.X, key.Y) = (pos.X, pos.Y);
        pos = (Center(key) - Area.Position) / Area.Size;
        (key.X, key.Y) = (pos.X, pos.Y);
    }

    internal bool Fits(TouchButton key, TouchButton? replacing = null)
    {
        var center = Center(key);
        if (key != Scheme.Stick && replacing != Scheme.Stick &&
            center.DistanceTo(Stick) < Radius(key) + StickRadius) return false;
        foreach (var other in Scheme.Buttons)
            if (other != key && other != replacing && center.DistanceTo(Center(other)) < Radius(key) + Radius(other))
                return false;
        return true;
    }

    // Drop on another action to trade positions without changing the physical key bindings.
    internal bool TrySwap(TouchButton key, Vector2 drop)
    {
        if (key == Scheme.Stick || Hit(drop) is not { } other || other == key || other == Scheme.Stick ||
            Center(other).DistanceTo(drop) > Radius(other)) return false;
        (key.X, key.Y, other.X, other.Y) = (other.X, other.Y, key.X, key.Y);
        if (Fits(key) && Fits(other)) return true;
        (key.X, key.Y, other.X, other.Y) = (other.X, other.Y, key.X, key.Y);
        return false;
    }

    internal bool PlaceNew(TouchButton key)
    {
        for (var y = 0; y < 6; y++)
        for (var x = 0; x < 10; x++)
        {
            Move(key, Area.End - new Vector2(258 + x * 178, 362 + y * 174) * Scale);
            if (Fits(key)) return true;
        }
        return false;
    }
}
