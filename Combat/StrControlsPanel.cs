using Godot;
using static Godot.Control;

namespace BBT_STR.Combat;

/// <summary>Local-only settings. The keyboard and layout editor are modal children.</summary>
internal sealed class StrControlsPanel
{
    private static readonly Vector2 PanelSize = new(1580, 930);
    private static readonly Color Mint = new("85f0d4");
    private const string Normal = "263d56", Selected = "17655d";
    private readonly DanmakuSettingsDto _draft = DanmakuSettingsRegistration.Draft();
    private readonly Dictionary<ControlBinding, HBoxContainer> _rows = [];
    private readonly Dictionary<TouchControlMode, Button> _modes = [];
    private readonly Panel _panel = new() { Size = PanelSize };
    private readonly Label _value = new(), _status = new();
    private static StrControlsPanel? _active;
    private readonly Button _opener;
    private readonly ColorRect _shade = new()
    {
        Name = "StrControls", Color = new Color("030912db"), MouseFilter = MouseFilterEnum.Stop,
    };
    private readonly CanvasLayer _layer = new()
    {
        Name = "StrSettingsLayer", Layer = 117, ProcessMode = Node.ProcessModeEnum.Always,
    };
    private readonly Viewport _viewport;
    private readonly Window _window;
    private Control _layout = null!;
    private DanmakuBindingKeyboard? _keyboard;
    private ControlBinding? _capturing;
    private Key _modifier;
    private int _slot;
    private bool _closed;

    private static string Text(string key) => StrLocalization.Ui("UI.settings." + key, key);

    internal static Button CreateOpener()
    {
        var button = MakeButton("", Selected, 27);
        button.Name = "BBT_STR_Controls";
        button.CustomMinimumSize = new(0, 68);
        void Refresh() => button.Text = "Slay the Rune   ·   " + Text("controls");
        button.VisibilityChanged += Refresh;
        Refresh();
        button.Pressed += () =>
        {
            if (button.GetNodeOrNull("StrSettingsLayer") != null)
                return;
            if (_active == null)
                _active = new StrControlsPanel(button);
        };
        return button;
    }

    private StrControlsPanel(Button opener)
    {
        _opener = opener;
        _viewport = opener.GetViewport();
        _window = opener.GetWindow();
        opener.AddChild(_layer);
        _layer.AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _panel.AddThemeStyleboxOverride("panel", Surface("111f30", "658098", 24));
        _shade.AddChild(_panel);
        Build();
        Arrange();
        _viewport.SizeChanged += Arrange;
        _window.FocusExited += CancelCapture;
        _opener.VisibilityChanged += CheckOwner;
        _layer.TreeExiting += Disconnect;
        _panel.GetNode<Button>("Save").GrabFocus();
    }

    private void Disconnect()
    {
        if (_closed) return;
        _closed = true;
        _layer.TreeExiting -= Disconnect;
        if (ReferenceEquals(_active, this))
            _active = null;
        CancelCapture();
        _window.FocusExited -= CancelCapture;
        _viewport.SizeChanged -= Arrange;
        if (GodotObject.IsInstanceValid(_opener))
            _opener.VisibilityChanged -= CheckOwner;
    }

    private void CheckOwner()
    {
        if (!_opener.IsVisibleInTree())
            Close();
    }

    private void Arrange()
    {
        var viewport = _viewport;
        var bounds = viewport.GetVisibleRect();
        var safe = viewport.GetScreenTransform().AffineInverse() * (Rect2)DisplayServer.GetDisplaySafeArea();
        if (bounds.Intersects(safe))
            bounds = bounds.Intersection(safe);
        var scale = Math.Min(bounds.Size.X / PanelSize.X, bounds.Size.Y / PanelSize.Y) * 0.94f;
        _panel.Scale = Vector2.One * scale;
        _panel.Position = bounds.GetCenter() - PanelSize * scale / 2;
    }

    private static StyleBoxFlat Surface(string fill, string border, int radius)
    {
        var box = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border) };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    private static Button MakeButton(string caption, string color, int size)
    {
        var button = DanmakuTouchEditor.MakeButton(caption, color, size);
        button.FocusMode = FocusModeEnum.All;
        button.AddThemeStyleboxOverride("focus", Surface("00000000", "ffdf86", 14));
        return button;
    }

    private void Place(Control item, int x, int y, int width, int height)
    {
        _panel.AddChild(item);
        item.Position = new(x, y);
        item.Size = new(width, height);
    }

    private void Caption(string text, int x, int y, int width, int height, int size = 26,
        string color = "eaf3ff", Label? target = null, bool wrap = false)
    {
        var label = target ?? new Label();
        label.MouseFilter = MouseFilterEnum.Ignore;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.ClipText = true;
        label.Text = text;
        if (wrap)
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var font = TouchPadView.ButtonFont;
        if (!wrap)
            while (size > 18 && font.GetStringSize(text, fontSize: size).X > width - 4)
                size--;
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", new Color(color));
        Place(label, x, y, width, height);
    }

    private Button ActionButton(string name, string text, int x, int y, int width, Action action,
        string color = Normal)
    {
        var button = MakeButton(text, color, 26);
        button.Name = name;
        button.Pressed += action;
        Place(button, x, y, width, 66);
        return button;
    }

    private void Build()
    {
        Caption("Slay the Rune", 52, 28, 430, 56, 43, "ffdf86");
        Caption(Text("controls"), 498, 28, 980, 56, 38);
        Place(new ColorRect { Color = new Color("344d66") }, 48, 104, 1484, 2);
        Caption(Text("bindings"), 52, 116, 850, 52, 27, "85f0d4");
        int y = 177;
        foreach (var row in ControlBinding.All)
        {
            var strip = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            strip.AddThemeStyleboxOverride("panel", Surface("182b40", "213952", 12));
            Place(strip, 42, y, 935, 66);
            Caption(Text(row.Id), 60, y, 308, 66, 24);
            var scroll = new ScrollContainer
            {
                HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
                VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
                FollowFocus = true,
            };
            Place(scroll, 376, y + 4, 510, 60);
            var keys = new HBoxContainer
            {
                Name = "Bindings_" + row.Id, SizeFlagsVertical = SizeFlags.ExpandFill,
            };
            keys.AddThemeConstantOverride("separation", 7);
            scroll.AddChild(keys);
            _rows[row] = keys;
            RefreshKeys(row);
            var add = ActionButton("Add_" + row.Id, "+", 900, y, 76, () => Capture(row, -1), "205971");
            add.TooltipText = Text("keyboard.add");
            y += 71;
        }

        Place(new ColorRect { Color = new Color("344d66") }, 1006, 136, 2, 672);
        Caption(Text("touch"), 1042, 116, 493, 52, 27, "85f0d4");
        var x = 1042;
        foreach (var mode in Enum.GetValues<TouchControlMode>())
        {
            _modes[mode] = ActionButton("Touch_" + mode, Text("touch" + mode), x, 181, 155,
                () => SelectMode(mode));
            x += 168;
        }
        SelectMode(_draft.TouchControls);
        Caption(Text("touchDescription"), 1042, 252, 494, 115, 22, "b3cce2", wrap: true);
        _layout = DanmakuTouchEditor.CreateOpener();
        _layout.Name = "EditLayouts";
        Place(_layout, 1042, 380, 490, 76);

        Caption(Text("display"), 1042, 480, 490, 50, 27, "85f0d4");
        Caption(Text("soulOpacity"), 1042, 540, 404, 48, 24);
        Caption("", 1454, 540, 78, 48, 24, "ffdf86", _value);
        _value.HorizontalAlignment = HorizontalAlignment.Right;
        var slider = new HSlider
        {
            Name = "Opacity", MinValue = 0, MaxValue = 10, Step = 1, TickCount = 11,
            Value = _draft.MultiplayerSoulOpacity, FocusMode = FocusModeEnum.All,
        };
        foreach (var (part, color) in new[] { ("slider", "354e65"), ("grabber_area", "4ebfac"),
                     ("grabber_area_highlight", "85f0d4") })
        {
            var track = new StyleBoxFlat { BgColor = new Color(color), ContentMarginTop = 6, ContentMarginBottom = 6 };
            track.SetCornerRadiusAll(6);
            slider.AddThemeStyleboxOverride(part, track);
        }
        slider.ValueChanged += value =>
        {
            _draft.MultiplayerSoulOpacity = (int)value;
            _value.Text = $"{(int)value}/10";
        };
        _value.Text = $"{_draft.MultiplayerSoulOpacity}/10";
        Place(slider, 1042, 597, 490, 56);
        Caption(Text("soulOpacityDescription"), 1042, 655, 490, 99, 22, "b3cce2", wrap: true);

        Place(new ColorRect { Color = new Color("344d66") }, 48, 830, 1484, 2);
        Caption(Text("bindingHint"), 52, 837, 868, 80, 21, "b3cce2", _status, wrap: true);
        ActionButton("Reset", Text("pad.reset"), 942, 846, 178, ResetControls);
        ActionButton("Cancel", Text("pad.cancel"), 1134, 846, 178, Close);
        ActionButton("Save", Text("pad.save"), 1326, 846, 206, Save, Selected);
    }

    private void SelectMode(TouchControlMode mode)
    {
        _draft.TouchControls = mode;
        foreach (var (key, button) in _modes)
        {
            var active = mode == key;
            button.AddThemeStyleboxOverride("normal",
                active ? Surface(Selected, "85f0d4", 14) : Surface(Normal, "456176", 14));
            button.AddThemeColorOverride("font_color", active ? Mint : Colors.White);
        }
    }

    private void RefreshKeys(ControlBinding row)
    {
        var line = _rows[row];
        foreach (var child in line.GetChildren())
        {
            line.RemoveChild(child);
            child.QueueFree();
        }
        var keys = row.Keys(_draft);
        for (var i = 0; i < keys.Count; i++)
        {
            int index = i;
            var name = keys[i];
            var label = name switch
            {
                "action:ui_accept" => Text("accept"),
                "KpEnter" => "Num ↵",
                _ => name,
            };
            var button = MakeButton(label, Normal, 22);
            button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            button.Name = $"Key_{row.Id}_{i}";
            button.TooltipText = name;
            button.CustomMinimumSize = new(Math.Clamp(30 + TouchPadView.ButtonFont.GetStringSize(
                label, fontSize: 22).X, 66, 228), 46);
            button.Pressed += () => Capture(row, index);
            line.AddChild(button);
        }
    }

    private void Capture(ControlBinding row, int index)
    {
        if (_capturing != null || _closed)
            return;
        _capturing = row;
        _slot = index;
        _modifier = Key.None;
        var old = index >= 0 ? row.Keys(_draft)[index] : null;
        _keyboard = new DanmakuBindingKeyboard(_shade, Text(row.Id), old, row.Modifier, Choose);
    }

    private void CancelCapture()
    {
        _capturing = null;
        _modifier = Key.None;
        _keyboard?.Close();
        _keyboard = null;
    }

    private void Choose(Key key)
    {
        if (_capturing is not { } row)
            return;
        if (key != Key.Escape)
        {
            row.Edit(_draft, _slot, key == Key.Delete ? null : key.ToString());
            RefreshKeys(row);
        }
        CancelCapture();
        _panel.GetNode<Button>("Add_" + row.Id).GrabFocus();
    }

    internal static bool HandleKey(InputEventKey key)
    {
        var active = _active;
        if (active == null || active._closed || active._layout.GetNodeOrNull("TouchLayoutEditor") != null)
            return false;
        if (active._capturing != null)
        {
            active.RecordKey(key);
            return true;
        }
        if (!key.Pressed || key.Echo || key.Keycode != Key.Escape)
            return false;
        active.Close();
        return true;
    }

    private void RecordKey(InputEventKey key)
    {
        if (key.Echo) return;
        var code = key.Keycode == Key.None ? key.PhysicalKeycode : key.Keycode;
        if (code == Key.None || code == Key.Unknown)
            return;
        if (code is Key.Ctrl or Key.Alt or Key.Shift or Key.Meta)
        {
            if (_capturing?.Modifier != true) return;
            if (key.Pressed)
                _modifier = code;
            else if (_modifier == code)
                Choose(code);
            return;
        }
        if (!key.Pressed) return;
        _modifier = Key.None;
        if (!key.CtrlPressed && !key.AltPressed && !key.MetaPressed && !key.ShiftPressed)
            Choose(code);
    }

    private void ResetControls()
    {
        var defaults = new DanmakuSettingsDto();
        foreach (var row in ControlBinding.All)
        {
            row.Keys(_draft).Clear();
            row.Keys(_draft).AddRange(row.Keys(defaults));
            RefreshKeys(row);
        }
        SelectMode(defaults.TouchControls);
        _panel.GetNode<HSlider>("Opacity").Value = defaults.MultiplayerSoulOpacity;
    }

    private void Save()
    {
        try
        {
            DanmakuSettingsRegistration.SaveControls(_draft);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Could not save controls: {ex.Message}");
            _status.Text = Text("pad.saveFailed");
            _status.AddThemeColorOverride("font_color", new Color("ff9587"));
            return;
        }
        Close();
    }

    private void Close()
    {
        if (_closed) return;
        Disconnect();
        _layer.Hide();
        _layer.QueueFree();
        if (_opener.IsVisibleInTree())
            _opener.GrabFocus();
    }
}
