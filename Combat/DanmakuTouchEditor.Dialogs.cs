using Godot;
using static BBT_STR.Combat.TouchPadView;

namespace BBT_STR.Combat;

internal sealed partial class DanmakuTouchEditor
{
    private enum Emphasis { Normal, Confirm, Danger, Accent }

    private static Button ButtonAt(Control parent, string text, int x, int y, int w, int h,
        Action action, Emphasis emphasis = Emphasis.Normal, int size = 32)
    {
        var b = StrControlsTheme.Button(text, size, emphasis == Emphasis.Accent ? 4 : 3);
        b.FocusMode = Control.FocusModeEnum.None;
        b.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        if (emphasis == Emphasis.Confirm) StrControlsTheme.Highlight(b, true);
        if (emphasis == Emphasis.Danger) b.AddThemeColorOverride("font_color", new Color("ff9494"));
        var disabled = StrControlsTheme.Box(3);
        disabled.BorderColor = Colors.DimGray;
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeColorOverride("font_disabled_color", Colors.Gray);
        b.Position = new Vector2(x, y);
        b.Size = new Vector2(w, h);
        b.Pressed += action;
        parent.AddChild(b);
        return b;
    }

    private static Label Caption(Control parent, string text, int x, int y, int w, int h,
        int size = 32, string color = "ffffff")
    {
        var label = new Label
        {
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Position = new Vector2(x, y), Size = new Vector2(w, h), ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontOverride("font", StrControlsTheme.Font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(color));
        parent.AddChild(label);
        return label;
    }

    private Panel Dialog(int width, int height, string title)
    {
        Dismiss();
        ClearInput();
        _shade = new ColorRect { Color = new Color("000000e0"), MouseFilter = Control.MouseFilterEnum.Stop };
        _layer.AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _dialog = new Panel { Size = new Vector2(width, height), MouseFilter = Control.MouseFilterEnum.Stop };
        _dialog.AddThemeStyleboxOverride("panel", StrControlsTheme.Box(8));
        StrControlsTheme.Corners(_dialog, 58);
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
                () => { Dismiss(); _mode = index; Refresh(); }, i == _mode ? Emphasis.Confirm : Emphasis.Normal);
        }
        ButtonAt(panel, Text("cancel"), 456, 388, 348, 88, Dismiss);
    }

    private void ResetPage()
    {
        var panel = Dialog(980, 310, Text(Scheme.Mode.ToString()) + " · " + Text("resetConfirm"));
        ButtonAt(panel, Text("cancel"), 46, 155, 430, 100, Dismiss);
        ButtonAt(panel, Text("reset"), 504, 155, 430, 100,
            () => { Dismiss(); _draft[_mode] = TouchScheme.Default(Scheme.Mode); Refresh(); }, Emphasis.Danger);
    }

    private void PickAction(TouchAction current, Action<TouchAction> choose, Action cancel, bool macro = false)
    {
        var panel = macro ? Dialog(1020, 644, Text("choose")) : Dialog(1220, 490, Text("choose"));
        void Option(TouchAction action, int x, int y, int width, int height, int fontSize)
        {
            ButtonAt(panel, Label(action), x, y, width, height, () => choose(action),
                action == current ? Emphasis.Confirm : Emphasis.Normal, fontSize).Name = "Choose_" + action;
        }

        if (macro)
        {
            var primary = TouchScheme.PrimaryActions(Scheme.Mode);
            var left = primary.Length == 0 ? 252 : 48;
            var directions = TouchScheme.Directions;
            for (var i = 0; i < directions.Length; i++)
            {
                var cell = i < 4 ? i : i + 1; // Leave the center of the direction pad empty.
                Option(directions[i], left + cell % 3 * 176, 108 + cell / 3 * 134, 164, 120, 52);
            }
            for (var i = 0; i < primary.Length; i++)
                Option(primary[i], 606, 108 + (3 - primary.Length) * 67 + i * 134, 366, 120, 36);
            ButtonAt(panel, Text("cancel"), 335, 518, 350, 92, cancel);
            return;
        }

        var options = TouchScheme.Actions(Scheme.Mode);
        for (var i = 0; i < options.Length; i++)
            Option(options[i], 38 + i % 4 * 290, 104 + i / 4 * 116, 274, 100, 36);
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

    private void EditButton(TouchButton original, TouchButton? working = null)
    {
        var stick = original == Scheme.Stick;
        var draft = working ?? TouchScheme.CopyButton(original, Scheme.Mode, stick);
        void Render()
        {
            int footer = stick ? 352 : 566;
            var panel = Dialog(1120, footer + 122, stick ? Text("stick") : Text("key"));
            if (!stick)
            {
                Caption(panel, Text("buttonName"), 44, 108, 250, 84);
                NameField(panel, 308, 108, 768, Text("buttonName"), Label(draft.Action), draft.CustomLabel,
                    value => draft.CustomLabel = value, Render);
                ButtonAt(panel, Text("action") + "  ·  " + Label(draft.Action) + "  >", 44, 218, 530, 88,
                    () => PickAction(draft.Action, a => { draft.Steps[0].Action = a; Render(); }, Render),
                    Emphasis.Accent);
                ButtonAt(panel, Text("toMacro"), 596, 218, 480, 88, () =>
                {
                    draft.CustomLabel = TouchScheme.CleanName(draft.CustomLabel);
                    EditMacro(original, draft);
                }, Emphasis.Accent).Name = "ToMacro";
                var guide = Caption(panel, Text(working == null ? "buttonHint" : "toButtonHint"),
                    44, 414, 1032, 88, 26);
                guide.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                ButtonAt(panel, Text("remove"), 44, footer, 264, 88, () => Remove(original), Emphasis.Danger);
            }
            SizeControl(panel, draft, 256, stick ? 156 : 328, 608);
            var error = Caption(panel, "", 30, footer - 56, 1060, 45, 25, "ffae96");
            ButtonAt(panel, Text("cancel"), 496, footer, 272, 88, Dismiss).Name = "CancelButton";
            ButtonAt(panel, Text("apply"), 788, footer, 288, 88, () =>
            {
                draft.CustomLabel = TouchScheme.CleanName(draft.CustomLabel);
                Commit(original, draft, error, single: !stick);
            }, Emphasis.Confirm).Name = "ApplyButton";
        }
        Render();
    }

    private void Remove(TouchButton key)
    {
        Scheme.Buttons.Remove(key);
        Dismiss();
        Refresh();
    }

    private void Commit(TouchButton? original, TouchButton draft, Label error, bool single = false)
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
            // Keep the entire sequence in the draft until the new button actually fits.
            if (single) draft.KeepFirstAction();
            if (original == null) Scheme.Buttons.Add(draft);
            else Scheme.Buttons[Scheme.Buttons.IndexOf(original)] = draft;
        }
        Dismiss();
        Refresh();
    }
}
