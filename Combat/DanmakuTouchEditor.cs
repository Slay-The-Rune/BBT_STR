using Godot;
using static BBT_STR.Combat.TouchPadView;

namespace BBT_STR.Combat;

/// <summary>Edits a detached copy of every SOUL's pad. Only Save publishes the draft.</summary>
internal sealed partial class DanmakuTouchEditor
{
    private static readonly TouchMode[] Modes = Enum.GetValues<TouchMode>();

    private readonly List<TouchScheme> _draft;
    private int _mode;
    private TouchScheme Scheme => _draft[_mode];
    private readonly DanmakuTouchPad _pad = new();
    private readonly TouchPadInput _input;
    private readonly Button _opener;
    private readonly Viewport _viewport;
    private readonly SceneTree _tree;
    private readonly Window _window;
    private readonly CanvasLayer _layer = new()
    {
        Name = "TouchLayoutEditor", Layer = 161, ProcessMode = Node.ProcessModeEnum.Always,
    };
    private readonly ColorRect _canvas = new() { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Node2D _art = new() { TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
    private readonly TouchPracticeArena _practice = new();
    private readonly Panel _frame = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Control _bar = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Label _hint;
    private readonly Button _modeButton, _testButton;
    private readonly List<Button> _editing = [];
    private Rect2 _area;
    private Panel? _dialog;
    private ColorRect? _shade;
    private bool _closed, _testing;
    private ulong _lastTick;
    private TouchAction _lastOutput;
    private readonly List<string> _history = [];
    private int? _pointer;
    private TouchButton? _drag;
    private Vector2 _start, _offset, _original;

    internal static Button CreateOpener()
    {
        var open = StrControlsTheme.Button(Text("edit"), 30, 4);
        open.CustomMinimumSize = new Vector2(0, 76);
        open.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        open.FocusMode = Control.FocusModeEnum.All;
        open.Pressed += () =>
        {
            if (open.GetNodeOrNull("TouchLayoutEditor") == null)
                _ = new DanmakuTouchEditor(open);
        };
        return open;
    }

    internal DanmakuTouchEditor(Button opener, List<TouchScheme>? preview = null, TouchMode first = TouchMode.Blue)
    {
        var saved = DanmakuSettingsRegistration.ReadLayouts();
        _draft = preview ?? Modes.Select(mode => TouchScheme.Load(saved, mode)).ToList();
        _mode = Array.IndexOf(Modes, first);
        _opener = opener;
        _viewport = opener.GetViewport();
        _window = opener.GetWindow();
        _tree = opener.GetTree();
        _opener.AddChild(_layer);
        _layer.AddChild(_canvas);
        _canvas.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _canvas.GuiInput += OnInput;
        _canvas.AddChild(_frame);
        _frame.AddThemeStyleboxOverride("panel", StrControlsTheme.Box(6));
        StrControlsTheme.Corners(_frame, 48, 6);
        _canvas.AddChild(_practice.Node);
        _art.Draw += () => Draw(_art, _pad, _drag);
        _canvas.AddChild(_art);
        _input = new TouchPadInput(_layer, _art, _pad, "practice",
            () => !_closed && _testing && _dialog == null && _opener.IsVisibleInTree());
        _canvas.AddChild(_bar);
        _bar.Size = new Vector2(1760, 240);

        Toolbar("<", 0, 88, () => Cycle(-1));
        _modeButton = Toolbar("", 96, 230, PickMode, Emphasis.Accent);
        Toolbar(">", 334, 88, () => Cycle(1)).Name = "NextSoul";
        _editing.Add(Toolbar("+ " + Text("key"), 450, 210, AddAction));
        var macro = Toolbar("+ " + Text("macro"), 672, 210, AddMacro);
        macro.Name = "AddMacro";
        _editing.Add(macro);
        _testButton = Toolbar(Text("test"), 904, 216, ToggleTest);
        _editing.Add(Toolbar(Text("reset"), 1142, 190, ResetPage));
        Toolbar(Text("cancel"), 1354, 184, Close);
        Toolbar(Text("save"), 1550, 210, Save, Emphasis.Confirm).Name = "SaveLayouts";
        _testButton.Name = "TestLayout";
        _modeButton.Name = "ChooseSoul";
        _hint = Caption(_bar, "", 0, 123, 1760, 64, 30);

        _opener.VisibilityChanged += CheckOwner;
        _layer.TreeExiting += Disconnect;
        _viewport.SizeChanged += Resize;
        _window.FocusExited += OnFocusLost;
        _tree.ProcessFrame += Tick;
        Resize();
        if (preview != null) Hint("importPreview");
    }

    private Button Toolbar(string label, int x, int width, Action action, Emphasis emphasis = Emphasis.Normal) =>
        ButtonAt(_bar, label, x, 0, width, 82, action, emphasis, 32);

    private void Resize()
    {
        _area = SafeArea(_viewport);
        var scale = Math.Min(_area.Size.X / 1890f, _area.Size.Y / 1080f);
        _bar.Scale = Vector2.One * scale;
        _bar.Position = (_area.Position + new Vector2((_area.Size.X - 1760 * scale) * 0.5f, 42 * scale)).Round();
        var margin = Mathf.Max(23, Mathf.Round(22 * scale));
        _frame.Position = _area.Position + Vector2.One * margin;
        _frame.Size = _area.Size - Vector2.One * (2 * margin);
        CenterDialog();
        Refresh();
    }

    private void Refresh()
    {
        ClearInput();
        _pad.Configure(new TouchLayout(_area, Scheme));
        _input.Enable(_testing);
        if (_testing) _input.Configured();
        _practice.Reset(_pad);
        StrControlsTheme.Highlight(_testButton, _testing);
        _modeButton.Text = Text(Scheme.Mode.ToString());
        _testButton.Text = Text(_testing ? "doneTest" : "test");
        foreach (var button in _editing) button.Disabled = _testing;
        Hint(_testing ? "testing" : "guide");
    }

    private void Hint(string key)
    {
        _hint.Text = Text(key);
        _hint.AddThemeColorOverride("font_color", Colors.White);
    }

    private void Warn(string key)
    {
        _hint.Text = Text(key);
        _hint.AddThemeColorOverride("font_color", new Color("ffb391"));
    }

    private void Cycle(int delta)
    {
        _mode = (_mode + delta + Modes.Length) % Modes.Length;
        Refresh();
    }

    private void ToggleTest()
    {
        _testing = !_testing;
        Refresh();
    }

    private void Tick()
    {
        if (!_testing || _closed || _dialog != null) return;
        var now = Time.GetTicksMsec();
        var elapsed = (int)(now - _lastTick);
        _input.Frame(elapsed);
        _practice.Tick(Math.Clamp(elapsed, 0, 100) / 1000f);
        _lastTick = now;
        var pressed = _pad.Output & ~_lastOutput;
        _lastOutput = _pad.Output;
        if (pressed == TouchAction.None) return;
        foreach (var action in TouchScheme.Actions(Scheme.Mode, includeDiagonals: true))
            if ((pressed & action) != 0) _history.Add(Label(action));
        if (_history.Count > 8) _history.RemoveRange(0, _history.Count - 8);
        _hint.Text = string.Join("  >  ", _history);
    }

    private void OnInput(InputEvent ev)
    {
        if (_closed || _dialog != null || ev.Device == InputEvent.DeviceIdEmulation) return;
        if (_testing)
        {
            _input.Gui(Vector2.Zero, ev);
            return;
        }

        switch (ev)
        {
            case InputEventScreenTouch t:
                if (t.Pressed && !t.Canceled) Start(t.Index, t.Position);
                else End(t.Index, t.Position, t.Canceled);
                break;
            case InputEventScreenDrag d: Move(d.Index, d.Position); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } m:
                if (m.Pressed && !m.Canceled) Start(-1, m.Position);
                else End(-1, m.Position, m.Canceled);
                break;
            case InputEventMouseMotion m: Move(-1, m.Position); break;
        }
    }

    private void Start(int pointer, Vector2 at)
    {
        if (_pointer != null || _pad.Layout.Hit(at) is not { } key) return;
        _pointer = pointer;
        _drag = key;
        _start = at;
        _offset = _pad.Layout.Center(key) - at;
        _original = new Vector2(key.X, key.Y);
        _art.QueueRedraw();
    }

    private void Move(int pointer, Vector2 at)
    {
        if (_pointer != pointer || _drag == null) return;
        _pad.Layout.Move(_drag, at + _offset);
        _art.QueueRedraw();
    }

    private void End(int pointer, Vector2 at, bool canceled)
    {
        if (_pointer != pointer || _drag is not { } key) return;
        var tap = _start.DistanceTo(at) < 16 * _pad.Layout.Scale;
        Move(pointer, at);
        _pointer = null;
        _drag = null;
        _art.QueueRedraw();
        if (canceled || tap || !_pad.Layout.Fits(key))
        {
            (key.X, key.Y) = (_original.X, _original.Y);
            if (canceled) return;
            if (!tap)
            {
                if (_pad.Layout.TrySwap(key, at + _offset)) Hint("guide");
                else Warn("overlap");
                return;
            }
            if (key.Macro) EditMacro(key);
            else EditButton(key);
        }
        else Hint("guide");
    }

    private void OnFocusLost()
    {
        ClearInput("focus-lost");
        if (_testing && !_closed) _practice.Reset(_pad);
    }

    private void ClearInput(string reason = "clear")
    {
        if (_drag != null) (_drag.X, _drag.Y) = (_original.X, _original.Y);
        _pointer = null;
        _drag = null;
        _input.Reset(reason);
        _lastTick = Time.GetTicksMsec();
        _lastOutput = TouchAction.None;
        _history.Clear();
    }

    private void Save()
    {
        if (_closed) return;
        ClearInput();
        try
        {
            DanmakuSettingsRegistration.SaveLayouts(_draft);
        }
        catch (Exception e)
        {
            MainFile.Logger.Warn($"Touch layout save failed: {e.Message}");
            Warn("saveFailed");
            return;
        }
        Close();
    }

    private void CheckOwner()
    {
        if (!_opener.IsVisibleInTree()) Close();
    }

    private void Close()
    {
        if (_closed) return;
        Disconnect();
        _layer.Hide();
        _layer.QueueFree();
    }

    private void Disconnect()
    {
        if (_closed) return;
        _closed = true;
        _practice.Dispose();
        _input.Reset("close");
        _input.Enable(false);
        _opener.VisibilityChanged -= CheckOwner;
        _layer.TreeExiting -= Disconnect;
        _viewport.SizeChanged -= Resize;
        _window.FocusExited -= OnFocusLost;
        _tree.ProcessFrame -= Tick;
    }
}
