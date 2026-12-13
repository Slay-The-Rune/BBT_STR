using Godot;

namespace BBT_STR.Combat.Patterns;

// A throw is just the icon at its native on-screen size. The slot background,
// labels, selection borders and hit targets stay in their original container.
internal sealed class DanmakuHopperUiFragment
{
    internal Sprite2D Root { get; }
    internal Vector2 FragmentSize { get; }

    internal DanmakuHopperUiFragment(TextureRect? icon, Vector2 size)
    {
        FragmentSize = size;
        var texture = icon?.Texture ?? GD.Load<Texture2D>("res://images/atlases/ui_atlas.sprites/top_bar/top_bar_gold.tres");
        Root = new Sprite2D
        {
            Name = "HopperIcon",
            Texture = texture,
            Scale = Vector2.One * Mathf.Min(size.X / texture.GetWidth(), size.Y / texture.GetHeight()),
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            FlipH = icon?.FlipH ?? false,
            FlipV = icon?.FlipV ?? false,
            SelfModulate = icon?.SelfModulate ?? Colors.White,
        };
        // The empty bottle is almost black away from the blue top bar.
        if (icon?.Name == "EmptyIcon")
            Root.SelfModulate *= new Color(2.6f, 2.6f, 2.6f);
    }

    internal static Vector2 DisplaySize(TextureRect icon)
    {
        var size = icon.Texture.GetSize();
        return icon.StretchMode switch
        {
            TextureRect.StretchModeEnum.Keep or TextureRect.StretchModeEnum.KeepCentered => size,
            _ => size * Mathf.Min(icon.Size.X / size.X, icon.Size.Y / size.Y),
        };
    }

    internal static Vector2 Center(TextureRect icon) => icon.StretchMode switch
    {
        TextureRect.StretchModeEnum.Keep or TextureRect.StretchModeEnum.KeepAspect => DisplaySize(icon) * 0.5f,
        _ => icon.Size * 0.5f,
    };
}
