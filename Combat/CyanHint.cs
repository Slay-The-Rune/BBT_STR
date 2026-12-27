using Godot;

namespace BBT_STR.Combat;

/// <summary>Keep the control labels distinct from the dialogue font, even on
/// small screens. Build the row only when the requested action changes.</summary>
internal sealed class CyanHint
{
    private readonly List<(string Text, Font Face, int Size, float Width, bool Key)> _parts = [];
    private string? _current;
    private float _width;
    private DanmakuZHoldPrompt? _tap;
    private float _tapX;
    private static readonly Lazy<Font> TextFace = new(Events.ProphecyTypography.Create);

    // The first kick teaches a tap. Keep the later hold, aim and release rows
    // separate so they never demonstrate the wrong input.
    internal void TickStop(Node2D row, Vector2 bounds, float dt)
    {
        if (_tap == null)
        {
            var caption = StopCaption();
            var cap = new DanmakuKeycap(caption);
            _tap = DanmakuZHoldPrompt.Create(row, 100, cap, tap: true);
            Set("stop", caption);
            row.Scale = Vector2.One * Fit(bounds);
            // Leave room for the arrow at the top of its spring travel.
            row.Position = new Vector2(bounds.X / 2, bounds.Y + 20 + 80 * row.Scale.Y).Round();
            row.Draw += () => Draw(row, bounds);
        }
        var center = new Vector2(_tapX - _width / 2, 0).Round();
        _tap.SetAnchorGlobal(row.ToGlobal(center));
        _tap.Tick(dt, DanmakuInput.IsTimeStopHeld(), 0);
        row.SelfModulate = Colors.White with { A = _tap.Opacity };
    }

    private static string StopCaption()
    {
        var button = DanmakuArenaHost.TouchPad?.Layout.Scheme.Buttons
            .FirstOrDefault(b => !b.Macro && b.Action == TouchAction.Stop);
        if (button != null)
            return button.CustomLabel.Length > 0 ? button.CustomLabel : TouchPadView.Label(TouchAction.Stop);
        return DanmakuKeycap.Caption(DanmakuInput.GetSettings().TimeStop);
    }

    internal void Set(string? key, string? stop = null)
    {
        if (key == _current) return;
        _current = key;
        _parts.Clear();
        _width = 0;
        if (key == null) return;

        stop ??= StopCaption();
        var up = DanmakuArenaHost.TouchPad != null ? "↑" : DanmakuKeycap.Caption(DanmakuInput.GetSettings().MoveUp);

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
        if (isKey && _tap != null)
        {
            w = _tap.MaxKeyWidth + 12;
            _tapX = _width + w / 2;
        }
        else if (isKey) w = Mathf.Max(39, w + 22);
        _parts.Add((text,face,size,w,isKey));
        _width += w;
    }

    private float Fit(Vector2 bounds) => Mathf.Min(1, (bounds.X + 84) / (_width + 32));

    internal void Draw(Node2D art, Vector2 bounds)
    {
        if (_parts.Count == 0) return;
        if (_tap == null)
            art.DrawSetTransform(new Vector2(bounds.X / 2, bounds.Y + 51).Round(), 0, Vector2.One * Fit(bounds));
        var height = _tap == null ? 50 : 64;
        var box = new Rect2(-_width/2-16, -height/2, _width+32, height);
        var ice = new Color("70fff7");
        var dark = new Color("051725");
        art.DrawRect(box, new Color(dark,0.97f));
        art.DrawLine(box.Position, box.Position + Vector2.Down * height, ice, 4);
        art.DrawLine(box.End, box.End + Vector2.Up * height, ice, 4);
        var x = -_width/2;
        foreach (var (text,face,size,width,isKey) in _parts)
        {
            if (isKey && _tap != null)
            {
                x += width;
                continue;
            }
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
