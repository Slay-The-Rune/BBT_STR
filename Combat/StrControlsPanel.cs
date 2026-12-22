using Godot;
using static Godot.Control;

namespace BBT_STR.Combat;

/// <summary>Local-only settings. The keyboard and layout editor are modal children.</summary>
internal sealed class StrControlsPanel
{
    private static readonly Vector2 PanelSize = new(1640, 932);
    internal static bool IsOpen => _active != null;
    private readonly Control _playKeys = new(), _debugKeys = new() { Visible = false };
    private readonly DanmakuSettingsDto _draft = DanmakuSettingsRegistration.Draft();
    private readonly Dictionary<ControlBinding, (HBoxContainer Keys, Button Add)> _rows = [];
    private readonly Dictionary<TouchControlMode, Button> _modes = [];
    private readonly Panel _panel = new() { Size = PanelSize };
    private readonly Label _value = new(), _status = new();
    private static StrControlsPanel? _active;
    private readonly Button _opener;
    private readonly ColorRect _shade = new()
    {
        Name = "StrControls", Color = new Color("000000ed"), MouseFilter = MouseFilterEnum.Stop,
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
        var button = StrControlsTheme.Button("", 42, 7);
        button.Name = "BBT_STR_Controls";
        button.CustomMinimumSize = new(0, 72);
        StrControlsTheme.Corners(button, 42, 10);
        var center = new CenterContainer { MouseBehaviorRecursive = MouseBehaviorRecursiveEnum.Disabled };
        button.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var title = new HBoxContainer();
        center.AddChild(title);
        title.AddThemeConstantOverride("separation", 52);
        var logo = StrControlsTheme.Logo();
        logo.CustomMinimumSize = new(204, 36);
        title.AddChild(logo);
        var label = new Label { TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        label.AddThemeFontOverride("font", StrControlsTheme.Font);
        label.AddThemeFontSizeOverride("font_size", 40);
        label.AddThemeColorOverride("font_color", Colors.White);
        title.AddChild(label);
        // The wordmark has an opaque black background. Keep that background on hover.
        foreach (var state in new[] { "hover", "pressed", "hover_pressed" })
        {
            button.AddThemeStyleboxOverride(state, StrControlsTheme.Box(10));
            button.AddThemeColorOverride("font_" + state + "_color", Colors.White);
        }
        void Refresh() => label.Text = Text("controls");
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
        _panel.AddThemeStyleboxOverride("panel", StrControlsTheme.Box(8));
        StrControlsTheme.Corners(_panel, 58);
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
        _panel.Position = (bounds.GetCenter() - PanelSize * scale / 2).Round();
    }

    private void Place(Control item, int x, int y, int width, int height, Control? parent = null)
    {
        (parent ?? _panel).AddChild(item);
        item.Position = new(x, y);
        item.Size = new(width, height);
    }

    private Label Caption(string text, int x, int y, int width, int height, int size = 28,
        Label? target = null, bool wrap = false, Control? parent = null)
    {
        var label = target ?? new Label();
        label.MouseFilter = MouseFilterEnum.Ignore;
        label.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.ClipText = true;
        label.Text = text;
        if (wrap)
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var font = StrControlsTheme.Font;
        if (!wrap)
            while (size > 18 && font.GetStringSize(text, fontSize: size).X > width - 4)
                size--;
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", Colors.White);
        Place(label, x, y, width, height, parent);
        return label;
    }

    private Button ActionButton(string name, string text, int x, int y, int width, Action action,
        int height = 66, int size = 30, Control? parent = null)
    {
        var button = StrControlsTheme.Button(text, size);
        button.Name = name;
        button.Pressed += action;
        Place(button, x, y, width, height, parent);
        return button;
    }

    private void Line(int x, int y, int w, int h) =>
        Place(new ColorRect { Color = Colors.White, MouseFilter = MouseFilterEnum.Ignore }, x, y, w, h);

    private void Star(int x, int y)
    {
        Line(x - 3, y - 15, 6, 30);
        Line(x - 8, y - 8, 16, 16);
        Line(x - 15, y - 3, 30, 6);
    }

    private void Build()
    {
        Place(StrControlsTheme.Logo(), 644, 18, 352, 62);
        Line(48, 46, 496, 3);
        Star(556, 47);
        Star(1084, 47);
        Line(1096, 46, 496, 3);
        Line(1040, 100, 3, 706);

        // Both pages share one detached draft. Switching pages never discards edits.
        var heading = Caption(Text("bindings"), 52, 86, 560, 54, 36);
        var page = StrControlsTheme.Button(Text("debugKeys") + "  >", 24, 2);
        page.Name = "BindingPage";
        Place(page, 770, 90, 230, 44);
        page.Pressed += () =>
        {
            _playKeys.Visible = !_playKeys.Visible;
            _debugKeys.Visible = !_playKeys.Visible;
            heading.Text = Text(_playKeys.Visible ? "bindings" : "debugKeys");
            page.Text = _playKeys.Visible ? Text("debugKeys") + "  >" : "<  " + Text("bindings");
        };
        Place(_playKeys, 48, 144, 954, 676);
        Place(_debugKeys, 48, 144, 954, 676);
        BuildKeys(_playKeys, debug: false);
        BuildKeys(_debugKeys, debug: true);

        Caption(Text("touch"), 1084, 86, 508, 54, 36);
        var x = 1084;
        foreach (var mode in Enum.GetValues<TouchControlMode>())
        {
            _modes[mode] = ActionButton("Touch_" + mode, Text("touch" + mode), x, 148, 160,
                () => SelectMode(mode));
            x += 174;
        }
        SelectMode(_draft.TouchControls);
        Caption(Text("touchDescription"), 1084, 219, 508, 104, 24, wrap: true);
        _layout = DanmakuTouchEditor.CreateOpener();
        _layout.Name = "EditLayouts";
        Place(_layout, 1084, 326, 508, 76);
        ActionButton("ExportTouchLog", Text("exportTouch"), 1084, 416, 248, () => ShareLog(false), 62, 26);
        ActionButton("CopyTouchLog", Text("copyTouch"), 1344, 416, 248, () => ShareLog(true), 62, 26);

        Line(1084, 496, 508, 2);
        Caption(Text("display"), 1084, 528, 508, 54, 36);
        Caption(Text("soulOpacity"), 1084, 606, 404, 48);
        Caption("", 1502, 606, 90, 48, 28, _value).HorizontalAlignment = HorizontalAlignment.Right;
        var slider = new HSlider
        {
            Name = "Opacity", MinValue = 0, MaxValue = 10, Step = 1, TickCount = 11,
            Value = _draft.MultiplayerSoulOpacity, FocusMode = FocusModeEnum.All,
        };
        foreach (var part in new[] { "slider", "grabber_area", "grabber_area_highlight" })
        {
            var track = StrControlsTheme.Box(3, part != "slider");
            track.ContentMarginTop = track.ContentMarginBottom = 9;
            slider.AddThemeStyleboxOverride(part, track);
        }
        var thumb = StrControlsTheme.SliderThumb();
        slider.AddThemeIconOverride("grabber", thumb);
        slider.AddThemeIconOverride("grabber_highlight", thumb);
        slider.ValueChanged += value =>
        {
            _draft.MultiplayerSoulOpacity = (int)value;
            _value.Text = $"{(int)value}/10";
        };
        _value.Text = $"{_draft.MultiplayerSoulOpacity}/10";
        Place(slider, 1084, 660, 508, 64);
        Caption(Text("soulOpacityDescription"), 1084, 724, 508, 70, 25, wrap: true);

        Line(48, 828, 1544, 3);
        Caption(Text("bindingHint"), 52, 839, 900, 74, 24, _status, wrap: true);
        ActionButton("Reset", Text("pad.reset"), 988, 844, 184, ResetControls);
        ActionButton("Cancel", Text("pad.cancel"), 1190, 844, 184, Close);
        ActionButton("Save", Text("pad.save"), 1392, 844, 200, Save);
    }

    private void ShareLog(bool copy)
    {
        try
        {
            if (copy)
            {
                if (!DisplayServer.HasFeature(DisplayServer.Feature.Clipboard)) throw new NotSupportedException();
                DisplayServer.ClipboardSet(TouchLog.Snapshot());
                _status.Text = Text("touchCopied");
            }
            else
            {
                var location = TouchLog.Export();
                var internalFile = OS.HasFeature("android") && location.StartsWith("user://", StringComparison.Ordinal);
                _status.Text = Text(internalFile ? "touchInLauncher" : "touchExported") + "\n" + location;
            }
            _status.AddThemeColorOverride("font_color", new Color("fff86a"));
        }
        catch (Exception error)
        {
            _status.Text = Text("touchLogFailed");
            _status.AddThemeColorOverride("font_color", new Color("ff9587"));
            MainFile.Logger.Warn($"Touch log export failed: {error.GetType().Name}");
        }
    }

    private void BuildKeys(Control parent, bool debug)
    {
        int y = 0;
        foreach (var row in ControlBinding.All.Where(row => row.Debug == debug))
        {
            Caption(Text(row.Id), 6, y, 306, 48, 27, parent: parent);
            var scroll = new ScrollContainer
            {
                HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
                VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
                FollowFocus = true,
            };
            var bar = scroll.GetHScrollBar();
            var rail = StrControlsTheme.Box(0);
            rail.ContentMarginTop = rail.ContentMarginBottom = 3;
            bar.AddThemeStyleboxOverride("scroll", rail);
            foreach (var part in new[] { "grabber", "grabber_highlight", "grabber_pressed" })
                bar.AddThemeStyleboxOverride(part, StrControlsTheme.Box(0, true));
            Place(scroll, 320, y, 552, 48, parent);
            var keys = new HBoxContainer
            {
                Name = "Bindings_" + row.Id, SizeFlagsVertical = SizeFlags.ExpandFill,
            };
            keys.AddThemeConstantOverride("separation", 10);
            scroll.AddChild(keys);
            var add = ActionButton("Add_" + row.Id, "+", 886, y + 4, 66, () => Capture(row, -1), 40, 32, parent);
            add.TooltipText = Text("keyboard.add");
            _rows[row] = (keys, add);
            RefreshKeys(row);
            y += debug ? 66 : 48;
        }
        if (debug)
            Caption(Text("debugDescription"), 6, y + 16, 936, 90, 26, wrap: true, parent: parent);
    }

    private void SelectMode(TouchControlMode mode)
    {
        _draft.TouchControls = mode;
        foreach (var (key, button) in _modes)
            StrControlsTheme.Highlight(button, mode == key);
    }

    private void RefreshKeys(ControlBinding row)
    {
        var line = _rows[row].Keys;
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
                "Bracketleft" => "[",
                "Bracketright" => "]",
                _ => name,
            };
            var button = StrControlsTheme.Button(label, 27, 2);
            button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            button.Name = $"Key_{row.Id}_{i}";
            button.TooltipText = name;
            button.CustomMinimumSize = new(Math.Clamp(26 + StrControlsTheme.Font.GetStringSize(
                label, fontSize: 27).X, 68, 244), 38);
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
        var count = row.Keys(_draft).Count;
        if (key != Key.Escape)
        {
            row.Edit(_draft, _slot, key == Key.Delete ? null : key.ToString());
            RefreshKeys(row);
        }
        CancelCapture();
        var (keys, add) = _rows[row];
        if (keys.GetChildCount() > count)
            keys.GetChild<Button>(-1).GrabFocus();
        else
            add.GrabFocus();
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
