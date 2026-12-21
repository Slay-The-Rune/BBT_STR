using Godot;
using STS2RitsuLib.Ui.Shell.Theme;
using static BBT_STR.Combat.TouchPadView;

namespace BBT_STR.Combat;

internal sealed partial class DanmakuTouchEditor
{
    private const string Normal = "263d56", Confirm = "166954", Danger = "703542", Accent = "205c71";

    private static StyleBoxFlat Box(string fill, string border)
    {
        var box = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border) };
        box.SetCornerRadiusAll(14);
        box.SetBorderWidthAll(2);
        box.BorderWidthBottom = 4;
        return box;
    }

    private static Button MakeButton(string text, string color, int size)
    {
        var b = new Button
        {
            Text = text, FocusMode = Control.FocusModeEnum.None, MouseFilter = Control.MouseFilterEnum.Stop,
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        b.AddThemeFontOverride("font", RitsuShellTheme.Current.Font.BodyBold);
        b.AddThemeFontSizeOverride("font_size", size);
        b.AddThemeColorOverride("font_color", Colors.White);
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
        b.AddThemeColorOverride("font_disabled_color", new Color("758599"));
        b.AddThemeStyleboxOverride("normal", Box(color, "59748a"));
        b.AddThemeStyleboxOverride("pressed", Box("158173", "85fce2"));
        b.AddThemeStyleboxOverride("hover", Box("365c76", "78b4d3"));
        b.AddThemeStyleboxOverride("disabled", Box("172536", "2b4054"));
        return b;
    }

    private static Button ButtonAt(Control parent, string text, int x, int y, int w, int h,
        Action action, string color = Normal, int size = 32)
    {
        var b = MakeButton(text, color, size);
        b.Position = new Vector2(x, y);
        b.Size = new Vector2(w, h);
        b.Pressed += action;
        parent.AddChild(b);
        return b;
    }

    private static Label Caption(Control parent, string text, int x, int y, int w, int h,
        int size = 32, string color = "e6f1fa")
    {
        var label = new Label
        {
            Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Position = new Vector2(x, y), Size = new Vector2(w, h), ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontOverride("font", RitsuShellTheme.Current.Font.BodyBold);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(color));
        parent.AddChild(label);
        return label;
    }

    private Panel Dialog(int width, int height, string title)
    {
        Dismiss();
        ClearInput();
        _shade = new ColorRect { Color = new Color("030811cb"), MouseFilter = Control.MouseFilterEnum.Stop };
        _layer.AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _dialog = new Panel { Size = new Vector2(width, height), MouseFilter = Control.MouseFilterEnum.Stop };
        _dialog.AddThemeStyleboxOverride("panel", Box("132133", "517389"));
        _shade.AddChild(_dialog);
        CenterDialog();
        Caption(_dialog, title, 32, 22, width - 64, 72, 40);
        return _dialog;
    }

    private void CenterDialog()
    {
        if (_dialog == null) return;
        var scale = Math.Min(_area.Size.X / 1800, _area.Size.Y / 1080);
        _dialog.Scale = Vector2.One * scale;
        _dialog.Position = _area.GetCenter() - _dialog.Size * scale / 2;
    }

    private void Dismiss()
    {
        if (_shade == null) return;
        _shade.Hide();
        _shade.QueueFree();
        _shade = null;
        _dialog = null;
    }

    private void PickMode()
    {
        var panel = Dialog(1260, 510, Text("mode"));
        for (var i = 0; i < Modes.Length; i++)
        {
            var index = i;
            ButtonAt(panel, Text(Modes[i].ToString()), 36 + i % 4 * 300, 116 + i / 4 * 126, 286, 110,
                () => { Dismiss(); _mode = index; Refresh(); }, i == _mode ? Confirm : Normal);
        }
        ButtonAt(panel, Text("cancel"), 456, 388, 348, 88, Dismiss);
    }

    private void ResetPage()
    {
        var panel = Dialog(980, 310, Text(Scheme.Mode.ToString()) + " · " + Text("resetConfirm"));
        ButtonAt(panel, Text("cancel"), 46, 155, 430, 100, Dismiss);
        ButtonAt(panel, Text("reset"), 504, 155, 430, 100,
            () => { Dismiss(); _draft[_mode] = TouchScheme.Default(Scheme.Mode); Refresh(); }, Danger);
    }

    private void PickAction(TouchAction current, Action<TouchAction> choose, Action cancel)
    {
        var panel = Dialog(1220, 490, Text("choose"));
        var options = TouchScheme.Actions(Scheme.Mode);
        for (var i = 0; i < options.Length; i++)
        {
            var action = options[i];
            ButtonAt(panel, Label(action), 38 + i % 4 * 290, 104 + i / 4 * 116, 274, 100,
                () => choose(action), action == current ? Confirm : Normal, 36);
        }
        ButtonAt(panel, Text("cancel"), 435, 359, 350, 92, cancel);
    }

    private void AddAction()
    {
        if (Scheme.Buttons.Count >= TouchScheme.MaxButtons) { Warn("full"); return; }
        PickAction(TouchAction.None, action =>
        {
            var key = TouchButton.Single(action);
            Dismiss();
            if (!_pad.Layout.PlaceNew(key)) { Warn("full"); return; }
            Scheme.Buttons.Add(key);
            Refresh();
        }, Dismiss);
    }

    private static void SizeControl(Panel parent, TouchButton draft, int x, int y, int w)
    {
        var value = Caption(parent, "", x + 90, y, w - 180, 84, 30);
        void Adjust(int by)
        {
            draft.Size = Math.Clamp(draft.Size + by, 65, 160);
            value.Text = Text("size") + "  " + draft.Size + "%";
        }
        Adjust(0);
        ButtonAt(parent, "−", x, y, 84, 84, () => Adjust(-5));
        ButtonAt(parent, "+", x + w - 84, y, 84, 84, () => Adjust(5));
    }

    private void EditButton(TouchButton original)
    {
        var stick = original == Scheme.Stick;
        var draft = TouchScheme.CopyButton(original, Scheme.Mode, stick);
        void Render()
        {
            var panel = Dialog(1060, 474, stick ? Text("stick") : Text("key"));
            if (!stick)
                ButtonAt(panel, Text("action") + "   ·   " + Label(draft.Action) + "   ›", 40, 107, 980, 88,
                    () => PickAction(draft.Action, a => { draft.Steps[0].Action = a; Render(); }, Render), Accent);
            SizeControl(panel, draft, 226, stick ? 156 : 219, 608);
            var error = Caption(panel, "", 30, 303, 1000, 45, 25, "ffae96");
            if (!stick) ButtonAt(panel, Text("remove"), 40, 352, 264, 88, () => Remove(original), Danger);
            ButtonAt(panel, Text("cancel"), 440, 352, 272, 88, Dismiss);
            ButtonAt(panel, Text("apply"), 732, 352, 288, 88, () => Commit(original, draft, error), Confirm);
        }
        Render();
    }

    private void Remove(TouchButton key)
    {
        Scheme.Buttons.Remove(key);
        Dismiss();
        Refresh();
    }

    private void Commit(TouchButton? original, TouchButton draft, Label error)
    {
        if (original == Scheme.Stick)
        {
            var previous = Scheme.Stick;
            Scheme.Stick = draft;
            if (!_pad.Layout.Fits(draft))
            {
                Scheme.Stick = previous;
                error.Text = Text("overlap");
                return;
            }
        }
        else
        {
            if (!_pad.Layout.Fits(draft, original))
            {
                error.Text = Text("overlap");
                return;
            }
            if (original == null) Scheme.Buttons.Add(draft);
            else Scheme.Buttons[Scheme.Buttons.IndexOf(original)] = draft;
        }
        Dismiss();
        Refresh();
    }
}
