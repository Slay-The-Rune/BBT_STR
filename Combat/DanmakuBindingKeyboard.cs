using System.Reflection;
using Godot;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Ui.Shell.Theme;

namespace BBT_STR.Combat;

/// <summary>One touch keyboard for the lifetime of a native RitsuLib capture.</summary>
internal sealed class DanmakuBindingKeyboard
{
    // The editor has no public capture-start signal. During both Add and Rebind it rebuilds
    // its buttons and focuses the recording button. Fail open if its state layout changes.
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? Capturing = typeof(ModSettingsMultiKeyBindingControl).GetField("_capturing", Private);
    private static readonly FieldInfo? Index = typeof(ModSettingsMultiKeyBindingControl).GetField("_capturingIndex", Private);
    internal static bool Supported => Capturing?.FieldType == typeof(bool) && Index?.FieldType == typeof(int);

    private readonly ModSettingsMultiKeyBindingControl _editor;
    private readonly MultiKeyBindingModSettingsEntryDefinition _entry;
    private readonly CanvasLayer _layer = new()
    {
        Name = "DanmakuBindingKeyboard", Layer = 121, ProcessMode = Node.ProcessModeEnum.Always,
    };
    private readonly Panel _panel = new() { MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly int _index;
    private readonly Viewport _viewport;
    private readonly SceneTree _tree;
    private bool _closed;

    private static bool Recording(ModSettingsMultiKeyBindingControl editor) =>
        GodotObject.IsInstanceValid(editor) && !editor.IsQueuedForDeletion() && editor.IsVisibleInTree()
        && Capturing!.GetValue(editor) is true;

    internal static void Attach(ModSettingsMultiKeyBindingControl editor, MultiKeyBindingModSettingsEntryDefinition entry)
    {
        DanmakuBindingKeyboard? keyboard = null;
        editor.TreeEntered += () => editor.GetViewport().GuiFocusChanged += OnFocus;
        editor.TreeExiting += () =>
        {
            editor.GetViewport().GuiFocusChanged -= OnFocus;
            keyboard?.Close();
        };

        void OnFocus(Control focus)
        {
            if (focus is not Button || !editor.IsAncestorOf(focus) || !Recording(editor)) return;
            // Let the editor finish rebuilding its child list and consuming the opening tap.
            Callable.From(() =>
            {
                if (!Recording(editor) || keyboard is { _closed: false }) return;
                keyboard = new DanmakuBindingKeyboard(editor, entry);
            }).CallDeferred();
        }
    }

    private DanmakuBindingKeyboard(ModSettingsMultiKeyBindingControl editor, MultiKeyBindingModSettingsEntryDefinition entry)
    {
        _editor = editor;
        _entry = entry;
        _index = (int)Index!.GetValue(editor)!;
        _viewport = editor.GetViewport();
        _tree = editor.GetTree();
        var shade = new ColorRect { Color = new Color("050a13bb"), MouseFilter = Control.MouseFilterEnum.Stop };
        _layer.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        shade.AddChild(_panel);
        Build();
        editor.AddChild(_layer);
        Layout();
        _viewport.SizeChanged += Layout;
        _tree.ProcessFrame += CheckCapture;
    }

    private void Layout()
    {
        var bounds = _viewport.GetVisibleRect();
        var safe = _viewport.GetScreenTransform().AffineInverse() * (Rect2)DisplayServer.GetDisplaySafeArea();
        if (bounds.Intersects(safe)) bounds = bounds.Intersection(safe);
        var scale = Math.Min(bounds.Size.X / _panel.Size.X, bounds.Size.Y / _panel.Size.Y) * 0.93f;
        _panel.Scale = Vector2.One * scale;
        _panel.Position = bounds.GetCenter() - _panel.Size * (scale * 0.5f);
    }

    private bool IsCurrent() => !_closed && Recording(_editor) && Index!.GetValue(_editor) is int index && index == _index;

    private void CheckCapture()
    {
        if (!IsCurrent()) Close();
    }

    private void Close()
    {
        if (_closed) return;
        _closed = true;
        _tree.ProcessFrame -= CheckCapture;
        _viewport.SizeChanged -= Layout;
        _layer.Hide();
        _layer.QueueFree();
    }

    private void Choose(Key key)
    {
        if (!IsCurrent()) return;
        // Target the recorder directly. The combat controls and global shortcut router must
        // never see a simulated key. RitsuLib commits standalone modifiers on release.
        using var ev = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true };
        _editor._UnhandledKeyInput(ev);
        if (IsCurrent() && key is Key.Shift or Key.Ctrl or Key.Alt or Key.Meta)
        {
            ev.Pressed = false;
            _editor._UnhandledKeyInput(ev);
        }
        CheckCapture();
    }

    private static string Text(string key, string fallback) =>
        MainFile.Localization.Get("UI.settings.keyboard." + key, fallback);

    private static StyleBoxFlat Box(string fill, string border, int radius)
    {
        var box = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border) };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(2);
        box.BorderWidthBottom = 5;
        return box;
    }

    private void Build()
    {
        const int width = 1540, step = 148, gap = 12, height = 108;
        var font = RitsuShellTheme.Current.Font.BodyBold;
        var normal = Box("28384c", "47617d", 14);
        var special = Box("18464b", "3a8182", 14);
        var active = Box("80612b", "f2c468", 14);
        var hover = Box("3b5872", "70a8c1", 14);
        var down = Box("197d75", "93f6dc", 14);
        var values = _entry.Binding.Read();
        var old = _index >= 0 && _index < values.Count ? values[_index] : null;
        _panel.Size = new Vector2(width, 150 + (_entry.AllowModifierOnly ? 6 : 5) * height);
        _panel.AddThemeStyleboxOverride("panel", Box("122031", "527289", 24));
        var title = new Label
        {
            Text = _entry.Label.Resolve() + "   ·   " + (old == null
                ? Text("add", "Add binding") : Text("replace", "Replace") + "  " + old),
            Position = new Vector2(44, 24), Size = new Vector2(960, 84),
            VerticalAlignment = VerticalAlignment.Center, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        title.AddThemeFontOverride("font", font);
        title.AddThemeFontSizeOverride("font_size", 38);
        title.AddThemeColorOverride("font_color", new Color("ecf6ff"));
        _panel.AddChild(title);
        if (old != null)
            Add(Key.Delete, Text("remove", "Remove"), 1032, 26, 225, 80, Box("592d39", "a95660", 14));
        Add(Key.Escape, Text("cancel", "Cancel"), 1272, 26, 232, 80, normal);

        Row(0, "1234567890");
        Row(1, "QWERTYUIOP");
        Row(2, "ASDFGHJKL;");
        Row(3, "ZXCVBNM,↑.");
        Keycap(Key.Tab, "Tab", 4, 0);
        Keycap(Key.Space, Text("space", "Space"), 4, 1, 3);
        Keycap(Key.Enter, "Enter", 4, 4, 1.5f);
        Keycap(Key.KpEnter, "Num ↵", 4, 5.5f, 1.5f);
        Keycap(Key.Left, "←", 4, 7);
        Keycap(Key.Down, "↓", 4, 8);
        Keycap(Key.Right, "→", 4, 9);
        if (_entry.AllowModifierOnly)
        {
            Keycap(Key.Shift, "Shift", 5, 0, 2.5f);
            Keycap(Key.Ctrl, "Ctrl", 5, 2.5f, 2.5f);
            Keycap(Key.Alt, "Alt", 5, 5, 2.5f);
            Keycap(Key.Meta, "Meta", 5, 7.5f, 2.5f);
        }

        void Row(int row, string letters)
        {
            for (var i = 0; i < letters.Length; i++)
            {
                var ch = letters[i];
                Keycap(ch == '↑' ? Key.Up : (Key)ch, ch.ToString(), row, i);
            }
        }

        void Keycap(Key key, string label, int row, float column, float units = 1)
        {
            var style = string.Equals(key.ToString(), old, StringComparison.OrdinalIgnoreCase)
                ? active : row >= 4 || key == Key.Up ? special : normal;
            Add(key, label, 36 + column * step, 124 + row * height, units * step - gap, height - gap, style);
        }

        void Add(Key key, string label, float x, float y, float w, float h, StyleBoxFlat style)
        {
            var button = new Button
            {
                Name = "Bind" + key, Text = label, FocusMode = Control.FocusModeEnum.None,
                MouseFilter = Control.MouseFilterEnum.Stop, ClipText = true,
            };
            button.AddThemeFontOverride("font", font);
            button.AddThemeFontSizeOverride("font_size", y < 124 ? 32 : 40);
            button.AddThemeColorOverride("font_color", Colors.White);
            button.AddThemeColorOverride("font_hover_color", Colors.White);
            button.AddThemeColorOverride("font_pressed_color", Colors.White);
            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("hover", hover);
            button.AddThemeStyleboxOverride("pressed", down);
            button.Position = new Vector2(x, y);
            button.Size = new Vector2(w, h);
            button.Pressed += () => Choose(key);
            _panel.AddChild(button);
        }
    }
}
