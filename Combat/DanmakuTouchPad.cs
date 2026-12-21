using Godot;

namespace BBT_STR.Combat;

internal enum TouchControlMode { Auto, On, Off }

[Flags]
internal enum TouchKey { None = 0, Z = 1, X = 2, C = 4 }

/// <summary>Coordinates are in the same viewport space as Godot's screen touches.</summary>
internal readonly record struct TouchLayout(Rect2 Area)
{
    internal float Scale => Math.Min(Area.Size.Y / 1080f, Area.Size.X / 1600f);
    internal Vector2 Stick => Area.Position + new Vector2(370 * Scale, Area.Size.Y - 184 * Scale);
    internal float StickRadius => 132 * Scale;
    internal float KeyRadius => 74 * Scale;

    internal Vector2 Center(TouchKey key) => Area.End - Scale * (key switch
    {
        TouchKey.Z => new Vector2(478, 124),
        TouchKey.X => new Vector2(296, 150),
        TouchKey.C => new Vector2(128, 204),
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    });

    internal TouchKey HitKey(Vector2 point)
    {
        var radius = KeyRadius * 1.16f;
        if (point.DistanceSquaredTo(Center(TouchKey.Z)) <= radius * radius) return TouchKey.Z;
        if (point.DistanceSquaredTo(Center(TouchKey.X)) <= radius * radius) return TouchKey.X;
        if (point.DistanceSquaredTo(Center(TouchKey.C)) <= radius * radius) return TouchKey.C;
        return TouchKey.None;
    }

    internal bool HitStick(Vector2 point) => point.DistanceTo(Stick) <= StickRadius * 1.16f;
}

/// <summary>One owner for the stick. Button fingers can slide between keys independently.</summary>
internal sealed class DanmakuTouchPad
{
    private readonly Dictionary<int, TouchKey> _fingers = [];
    private int? _stickFinger;
    private TouchKey _pressed;
    private TouchKey _framePress;

    internal TouchLayout Layout { get; private set; }
    internal Vector2 Direction { get; private set; }
    internal Vector2 ThumbOffset { get; private set; }
    internal bool StickDown => _stickFinger.HasValue;
    internal TouchKey Held { get; private set; }

    internal bool IsDown(TouchKey key) => ((Held | _pressed | _framePress) & key) != 0;

    // The soul polls on SceneTree.ProcessFrame. Preserve taps that start and end between polls.
    internal void BeginFrame()
    {
        _framePress = _pressed;
        _pressed = TouchKey.None;
    }

    internal void SetArea(Rect2 area)
    {
        Reset();
        Layout = new TouchLayout(area);
    }

    internal void Reset()
    {
        _fingers.Clear();
        _stickFinger = null;
        Direction = ThumbOffset = Vector2.Zero;
        Held = _pressed = _framePress = TouchKey.None;
    }

    internal bool Press(int id, Vector2 point)
    {
        Release(id, canceled: true);
        if (Layout.HitStick(point))
        {
            if (_stickFinger == null)
            {
                _stickFinger = id;
                MoveStick(point);
            }
            return true;
        }

        var key = Layout.HitKey(point);
        if (key == TouchKey.None) return false;
        _fingers[id] = key;
        Held |= key;
        _pressed |= key;
        return true;
    }

    internal bool Drag(int id, Vector2 point)
    {
        if (id == _stickFinger)
        {
            MoveStick(point);
            return true;
        }

        if (!_fingers.TryGetValue(id, out var previous)) return false;
        var key = Layout.HitKey(point);
        if (key == previous) return true;
        _fingers[id] = key;
        _pressed = (_pressed & ~previous) | key;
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
        if (!_fingers.Remove(id, out var key)) return false;
        if (canceled)
        {
            _pressed &= ~key;
            _framePress &= ~key;
        }
        UpdateHeld();
        return true;
    }

    private void UpdateHeld()
    {
        Held = TouchKey.None;
        foreach (var key in _fingers.Values)
            Held |= key;
    }

    private void MoveStick(Vector2 point)
    {
        var offset = point - Layout.Stick;
        ThumbOffset = offset.LimitLength(Layout.StickRadius * 0.62f);
        // Eight keyboard-equivalent sectors keep diagonals and blue soul dashes predictable.
        const float slope = 0.41421356f; // tan(22.5°)
        Direction = offset.Length() < Layout.StickRadius * 0.2f ? Vector2.Zero : new Vector2(
            Math.Abs(offset.X) > Math.Abs(offset.Y) * slope ? Math.Sign(offset.X) : 0,
            Math.Abs(offset.Y) > Math.Abs(offset.X) * slope ? Math.Sign(offset.Y) : 0);
    }
}
