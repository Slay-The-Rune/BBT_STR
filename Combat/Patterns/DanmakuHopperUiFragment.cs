using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperUiFragment
{
    internal Node2D Root { get; } = new();
    internal DanmakuHopperUiFragment() => Root.Draw += Paint;

    private sealed record Icon(Texture2D Texture, Rect2 Rect, Color Tint);
    private sealed record Caption(Font Font, string Text, Vector2 Position, int Size, Color Tint);
    private readonly List<Icon> _icons = [];
    private readonly List<Caption> _captions = [];
    private Vector2 _size;
    private bool _heavy;
    internal Vector2 FragmentSize => _size;

    internal void Capture(Control? source, Vector2 size, bool heavy)
    {
        _size = size;
        _heavy = heavy;
        if (source == null || source.Size.X < 1f || source.Size.Y < 1f)
            return;

        var inverse = source.GetGlobalTransformWithCanvas().AffineInverse();
        var scale = Mathf.Min(0.75f, Mathf.Min((size.X - 10f) / source.Size.X, (size.Y - 8f) / source.Size.Y));
        var offset = -source.Size * scale * 0.5f;
        foreach (var node in DanmakuHopperTopBar.Descendants(source))
        {
            if (node is not CanvasItem item || !item.IsVisibleInTree() || item.Modulate.A <= 0.02f)
                continue;

            var local = inverse * item.GetGlobalTransformWithCanvas();
            switch (item)
            {
                case TextureRect { Texture: { } texture } control:
                    AddIcon(texture, new Rect2(Vector2.Zero, control.Size));
                    break;
                case NinePatchRect { Texture: { } texture } control:
                    AddIcon(texture, new Rect2(Vector2.Zero, control.Size));
                    break;
                case Sprite2D { Texture: { } texture } sprite:
                    AddIcon(texture, sprite.GetRect());
                    break;
                case Label { Text.Length: > 0 } label:
                    var font = label.GetThemeFont("font");
                    var fontSize = label.GetThemeFontSize("font_size");
                    var baseline = (label.Size.Y + font.GetAscent(fontSize) - font.GetDescent(fontSize)) * 0.5f;
                    _captions.Add(new Caption(font, label.Text, offset + (local * new Vector2(0, baseline)) * scale,
                        Mathf.Max(7, Mathf.RoundToInt(fontSize * scale)), label.GetThemeColor("font_color")));
                    break;
            }

            void AddIcon(Texture2D texture, Rect2 rect) => _icons.Add(new Icon(texture,
                new Rect2(offset + (local * rect.Position) * scale, rect.Size * local.Scale.Abs() * scale), item.SelfModulate));
        }
    }

    private void Paint()
    {
        var panel = new Rect2(-_size * 0.5f, _size);
        Root.DrawRect(panel, _heavy ? new Color("45232d") : new Color("272235"));
        Root.DrawRect(panel.Grow(-2f), _heavy ? new Color("ffac83") : new Color("d0a683"), false, 2f);
        foreach (var icon in _icons)
            Root.DrawTextureRect(icon.Texture, icon.Rect, false, icon.Tint);
        foreach (var caption in _captions)
            Root.DrawString(caption.Font, caption.Position, caption.Text, fontSize: caption.Size, modulate: caption.Tint);

        if (_icons.Count == 0 && _captions.Count == 0)
        {
            Root.DrawColoredPolygon([new(0, -11), new(12, 0), new(0, 11), new(-12, 0)], new Color("e7c282"));
            Root.DrawCircle(Vector2.Zero, 3.5f, new Color("4b3948"));
        }
    }
}
