using Godot;

namespace BBT_STR.Combat;

/// <summary>One receiver per visible pad. Only the fingers that start on this pad
/// bypass the host's multi-finger gestures. Leave the other touches to the game.</summary>
internal sealed class TouchPadInput
{
    private readonly DanmakuTouchPad _pad;
    private readonly Node2D _art;
    private readonly Func<bool> _available;
    private readonly Node? _receiver;
    private readonly string _scope;
    private bool _enabled;

    internal TouchPadInput(CanvasLayer layer, Node2D art, DanmakuTouchPad pad, string scope, Func<bool> available)
    {
        _pad = pad;
        _art = art;
        _available = available;
        _scope = scope;
        const string path = "res://BBT_STR/touch_input.gd";
        if (!ResourceLoader.Exists(path) || GD.Load<GDScript>(path) is not { } script)
        {
            MainFile.Logger.Warn("Touch receiver missing. Using GUI input only.");
            return;
        }

        // A regular Godot node runs before the parent NGame._Input. Keep the receiver
        // inside its owner's subtree, including when the settings screen is paused.
        var node = new Node { Name = "PadInput", ProcessMode = Node.ProcessModeEnum.Always };
        node.SetScript(script);
        if (!node.HasSignal("pad_touch") || node.Connect("pad_touch", Callable.From<InputEvent>(Receive)) != Error.Ok)
        {
            node.Free();
            MainFile.Logger.Warn("Touch receiver unavailable. Using GUI input only.");
            return;
        }
        layer.AddChild(node);
        node.SetProcessInput(false);
        _receiver = node;
    }

    internal void Enable(bool value)
    {
        if (_enabled == value) return;
        _enabled = value;
        if (GodotObject.IsInstanceValid(_receiver)) _receiver!.SetProcessInput(value);
    }

    private void Receive(InputEvent input)
    {
        if (!_enabled || input.Device == InputEvent.DeviceIdEmulation || !_available()) return;
        if (Route(Vector2.Zero, input, "input"))
            _art.GetViewport().SetInputAsHandled();
    }

    // Mouse fallback and older packs without the receiver still use GUI-local coordinates.
    internal void Gui(Vector2 origin, InputEvent input)
    {
        if (!_enabled || input.Device == InputEvent.DeviceIdEmulation || !_available()) return;
        if (_receiver != null && input is InputEventScreenTouch or InputEventScreenDrag) return;
        Route(origin, input, "gui");
    }

    private bool Route(Vector2 origin, InputEvent input, string source)
    {
        if (input is InputEventMouseMotion && !_pad.Owns(-1)) return false;
        int id;
        bool down = false, drag = false, canceled = false;
        Vector2 at;
        switch (input)
        {
            case InputEventScreenTouch t:
                id = t.Index;
                at = origin + t.Position;
                down = t.Pressed;
                canceled = t.Canceled;
                break;
            case InputEventScreenDrag d:
                (id, at) = (d.Index, origin + d.Position);
                drag = true;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse:
                id = -1;
                at = origin + mouse.Position;
                down = mouse.Pressed;
                canceled = mouse.Canceled;
                break;
            case InputEventMouseMotion motion:
                (id, at) = (-1, origin + motion.Position);
                drag = (motion.ButtonMask & MouseButtonMask.Left) != 0;
                canceled = !drag;
                break;
            default:
                return false;
        }

        var owned = _pad.Owns(id);
        var target = owned ? _pad.Target(id) : "-";
        var handled = drag ? _pad.Drag(id, at) :
            down && !canceled ? _pad.Press(id, at) : _pad.Release(id, canceled);
        if (handled || owned)
        {
            _art.QueueRedraw();
            var kind = canceled ? "cancel" : drag ? "drag" : down ? "down" : "up";
            TouchLog.Pointer(_scope, _pad, source, kind, id, at, target);
        }
        return handled;
    }

    internal void Reset(string reason)
    {
        var report = _enabled || _pad.PointerCount != 0;
        _pad.Reset();
        if (report) TouchLog.State(_scope, _pad, reason);
        if (GodotObject.IsInstanceValid(_art)) _art.QueueRedraw();
    }

    internal void Frame(int elapsed)
    {
        var previous = _pad.Output;
        if (_pad.BeginFrame(elapsed)) _art.QueueRedraw();
        if (previous != _pad.Output)
            TouchLog.State(_scope, _pad, "frame");
    }

    internal void Configured() => TouchLog.State(_scope, _pad,
        $"layout receiver={(_receiver == null ? "gui" : "input")} area={_pad.Layout.Area} buttons={_pad.Layout.Scheme.Buttons.Count}");
}
