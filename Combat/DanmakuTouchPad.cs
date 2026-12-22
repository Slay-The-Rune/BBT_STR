using Godot;

namespace BBT_STR.Combat;

/// <summary>One stick owner, independent button fingers, and local one-shot action sequences.</summary>
internal sealed class DanmakuTouchPad
{
    private readonly Dictionary<int, TouchButton?> _fingers = [];
    private readonly HashSet<int> _extraStickFingers = [];
    private readonly Dictionary<TouchButton, Sequence> _running = [];
    private int? _stickFinger;
    private TouchAction _pressed, _framePress, _sequenceKeys;

    internal TouchLayout Layout { get; private set; }
    internal Vector2 Direction { get; private set; }
    internal Vector2 ThumbOffset { get; private set; }
    internal bool StickDown => _stickFinger.HasValue;
    internal int PointerCount => (StickDown ? 1 : 0) + _fingers.Count + _extraStickFingers.Count;
    internal bool Owns(int id) => _stickFinger == id || _fingers.ContainsKey(id) || _extraStickFingers.Contains(id);
    internal string Target(int id)
    {
        if (id == _stickFinger) return "stick";
        if (_extraStickFingers.Contains(id)) return "extra-stick";
        if (!_fingers.TryGetValue(id, out var key)) return "-";
        if (key == null) return "outside";
        return key.Macro ? $"macro{Layout.Scheme.Buttons.IndexOf(key)}" : key.Action.ToString();
    }
    internal TouchAction Held { get; private set; }
    internal TouchAction Output => Held | _pressed | _framePress | _sequenceKeys;
    internal bool IsDown(TouchAction action) => Active(Output, action);
    internal bool Lit(TouchButton key) => key.Macro
        ? _running.ContainsKey(key) || _fingers.ContainsValue(key)
        : Active(Held | _sequenceKeys, key.Action);

    private static bool Active(TouchAction output, TouchAction action)
    {
        var sources = action switch
        {
            TouchAction.Left => action | TouchAction.UpLeft | TouchAction.DownLeft,
            TouchAction.Right => action | TouchAction.UpRight | TouchAction.DownRight,
            TouchAction.Up => action | TouchAction.UpLeft | TouchAction.UpRight,
            TouchAction.Down => action | TouchAction.DownLeft | TouchAction.DownRight,
            _ => action,
        };
        return (output & sources) != 0;
    }

    // The soul polls on SceneTree.ProcessFrame. Keep taps between polls for one game frame.
    internal bool BeginFrame(int deltaMs)
    {
        _framePress = _pressed;
        _pressed = TouchAction.None;
        var previous = _sequenceKeys;
        _sequenceKeys = TouchAction.None;
        var finished = false;
        foreach (var (button, run) in _running)
        {
            if (!run.Tick(Math.Clamp(deltaMs, 0, 100)))
            {
                _running.Remove(button);
                finished = true;
            }
            _sequenceKeys |= run.Output;
        }
        return finished || previous != _sequenceKeys;
    }

    internal void Configure(TouchLayout layout)
    {
        Reset();
        Layout = layout;
    }

    internal void Reset()
    {
        _fingers.Clear();
        _extraStickFingers.Clear();
        _running.Clear();
        _stickFinger = null;
        Direction = ThumbOffset = Vector2.Zero;
        Held = _pressed = _framePress = _sequenceKeys = TouchAction.None;
    }

    internal bool Press(int id, Vector2 point)
    {
        Release(id, canceled: true);
        var button = Layout.Hit(point);
        if (button == null) return false;
        if (button == Layout.Scheme.Stick)
        {
            if (_stickFinger == null)
            {
                _stickFinger = id;
                MoveStick(point);
            }
            else _extraStickFingers.Add(id);
            return true;
        }

        // Start only on a fresh tap, never on drag-through or while the same sequence is running.
        if (button.Macro)
        {
            if (!_fingers.ContainsValue(button) && !_running.ContainsKey(button))
                _running.Add(button, new Sequence(button.Steps));
        }
        else
        {
            Held |= button.Action;
            _pressed |= button.Action;
        }
        _fingers[id] = button;
        return true;
    }

    internal bool Drag(int id, Vector2 point)
    {
        if (id == _stickFinger)
        {
            MoveStick(point);
            return true;
        }

        if (!_fingers.TryGetValue(id, out var previous)) return _extraStickFingers.Contains(id);
        if (previous?.Macro == true) return true;
        var button = Layout.Hit(point);
        if (button == Layout.Scheme.Stick || button?.Macro == true) button = null;
        if (button == previous) return true;
        _fingers[id] = button;
        if (previous != null) _pressed &= ~previous.Action;
        if (button != null) _pressed |= button.Action;
        UpdateHeld();
        return true;
    }

    internal bool Release(int id, bool canceled)
    {
        if (id == _stickFinger)
        {
            _stickFinger = null;
            Direction = ThumbOffset = Vector2.Zero;
            return true;
        }
        if (!_fingers.Remove(id, out var key)) return _extraStickFingers.Remove(id);
        if (canceled && key != null && !_fingers.ContainsValue(key))
        {
            if (key.Macro)
            {
                _running.Remove(key);
                _sequenceKeys = TouchAction.None;
                foreach (var run in _running.Values) _sequenceKeys |= run.Output;
            }
            else
            {
                _pressed &= ~key.Action;
                _framePress &= ~key.Action;
            }
        }
        UpdateHeld();
        return true;
    }

    private void UpdateHeld()
    {
        Held = TouchAction.None;
        foreach (var key in _fingers.Values)
            if (key is { Macro: false }) Held |= key.Action;
    }

    private void MoveStick(Vector2 point)
    {
        var offset = point - Layout.Stick;
        ThumbOffset = offset.LimitLength(Layout.StickRadius * 0.62f);
        const float slope = 0.41421356f; // tan(22.5°)
        Direction = offset.Length() < Layout.StickRadius * 0.2f ? Vector2.Zero : new Vector2(
            Math.Abs(offset.X) > Math.Abs(offset.Y) * slope ? Math.Sign(offset.X) : 0,
            Math.Abs(offset.Y) > Math.Abs(offset.X) * slope ? Math.Sign(offset.Y) : 0);
    }

    // Advance before the local soul reads input. A dropped frame must never swallow a press.
    // Repeated presses of one action require a neutral frame for the game's edge detectors.
    private sealed class Sequence(List<TouchStep> steps)
    {
        private readonly int[] _remaining = new int[steps.Count];
        private int _next, _elapsed;
        internal TouchAction Output { get; private set; }

        internal bool Tick(int deltaMs)
        {
            var previous = Output;
            Output = TouchAction.None;
            for (var i = 0; i < _next; i++)
                if ((_remaining[i] -= deltaMs) > 0)
                    Output |= steps[i].Action;

            if (_next > 0) _elapsed += deltaMs;
            var started = false;
            while (_next < steps.Count)
            {
                var step = steps[_next];
                if (_elapsed < step.DelayMs || (started && step.DelayMs != 0)) break;
                if (((Output | previous) & step.Action) != 0)
                {
                    _elapsed = step.DelayMs;
                    break;
                }
                _elapsed -= step.DelayMs;
                _remaining[_next++] = step.HoldMs;
                Output |= step.Action;
                started = true;
            }
            return _next < steps.Count || Output != TouchAction.None;
        }
    }
}
