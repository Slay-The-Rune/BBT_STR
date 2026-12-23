using Godot;

namespace BBT_STR.Combat;

/// <summary>Keep the control labels distinct from the dialogue font, even on
/// small screens. Build the row only when the requested action changes.</summary>
internal sealed class CyanHint
{
    private readonly List<(string Text, Font Face, int Size, float Width, bool Key)> _parts = [];
    private string? _current;
    private float _width;
    private static readonly Lazy<Font> TextFace = new(Events.ProphecyTypography.Create);

    internal void Set(string? key)
    {
        if (key == _current) return;
        _current = key;
        _parts.Clear();
        _width = 0;
        if (key == null) return;

        var input = DanmakuInput.GetSettings();
        var stop = DanmakuKeycap.Caption(input.TimeStop);
        var up = DanmakuKeycap.Caption(input.MoveUp);
        if (DanmakuArenaHost.TouchPad is { } pad)
        {
            var button = pad.Layout.Scheme.Buttons.FirstOrDefault(b => !b.Macro && b.Action == TouchAction.Stop);
            if (button != null) stop = button.CustomLabel.Length > 0 ? button.CustomLabel : TouchPadView.Label(TouchAction.Stop);
            up = "↑";
        }

        var text = StrLocalization.Ui("UI.cyan." + key, key);
        while (text.Contains('{'))
        {
            var n = text.IndexOf('{');
            var end = text.IndexOf('}', n);
            if (end < 0) break;
            Add(text[..n]);
            Add(text[n..(end+1)] == "{up}" ? up : stop, true);
            text = text[(end+1)..];
        }
        Add(text);
    }

    private void Add(string text, bool isKey = false)
    {
        if (text.Length == 0) return;
        var face = !isKey ? TextFace.Value : text.All(char.IsAscii) ? ThemeDB.FallbackFont : StrControlsTheme.Font;
        var size = !isKey ? 26 : text.Length == 1 ? 25 : 22;
        var w = face.GetStringSize(text, fontSize:size).X;
        if (isKey) w = Mathf.Max(39, w + 22);
        _parts.Add((text,face,size,w,isKey));
        _width += w;
    }

    internal void Draw(Node2D art, Vector2 bounds)
    {
        if (_parts.Count == 0) return;
        var scale = Mathf.Min(1, (bounds.X + 84) / (_width + 32));
        art.DrawSetTransform(new Vector2(bounds.X / 2, bounds.Y + 51).Round(), 0, Vector2.One * scale);
        var box = new Rect2(-_width/2-16, -25, _width+32, 50);
        var ice = new Color("70fff7");
        var dark = new Color("051725");
        art.DrawRect(box, new Color(dark,0.97f));
        art.DrawLine(box.Position, box.Position + Vector2.Down * 50, ice, 4);
        art.DrawLine(box.End, box.End + Vector2.Up * 50, ice, 4);
        var x = -_width/2;
        foreach (var (text,face,size,width,isKey) in _parts)
        {
            var ink = isKey ? dark : new Color("ebffff");
            var offset = isKey ? (width - face.GetStringSize(text,fontSize:size).X)/2 : 0;
            var baseline = new Vector2(x + offset, (face.GetAscent(size) - face.GetDescent(size))/2 - (isKey ? 2 : 0)).Round();
            if (isKey)
            {
                var key = new Rect2(Mathf.Round(x) + 2, -18, width - 4, 33);
                art.DrawRect(new Rect2(key.Position + Vector2.Down * 4, key.Size), new Color("1b899d"));
                art.DrawRect(key, ice);
                art.DrawStringOutline(face,baseline,text,fontSize:size,size:1,modulate:ink);
            }
            art.DrawString(face,baseline,text,fontSize:size,modulate:ink);
            x += width;
        }
        art.DrawSetTransform(Vector2.Zero);
    }
}
