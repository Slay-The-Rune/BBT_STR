using Godot;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>A viewport-space layer owned by one arena opening. Never emits global key events.</summary>
internal sealed class DanmakuTouchControls
{
    private const int MousePointer = -1;
    private readonly CanvasLayer _layer = new()
    {
        Name = "DanmakuTouchControls",
        Layer = 1,
        ProcessMode = Node.ProcessModeEnum.Always,
    };
    private readonly Node2D _art = new();
    private readonly DanmakuArena _arena;
    private readonly SceneTree _tree;
    private readonly Viewport _viewport;
    private readonly Window _window;
    private readonly Control _stick, _z, _x, _c;
    private bool _closed;
    internal DanmakuTouchPad Pad { get; } = new();

    internal static bool Mobile => OS.HasFeature("mobile") || OS.HasFeature("android") || OS.HasFeature("ios");

    internal static DanmakuTouchControls? Open(DanmakuArena arena)
    {
        var mode = DanmakuInput.GetSettings().TouchControls;
        if (mode == TouchControlMode.Off ||
            (mode != TouchControlMode.On && !Mobile && !DisplayServer.IsTouchscreenAvailable()))
            return null;
        return new DanmakuTouchControls(arena);
    }

    private DanmakuTouchControls(DanmakuArena arena)
    {
        _arena = arena;
        _tree = arena.Node.GetTree();
        _viewport = arena.Node.GetViewport();
        _window = arena.Node.GetWindow();
        arena.Node.AddChild(_layer);
        _art.Draw += DrawPad;
        _layer.AddChild(_art);
        _stick = AddSurface("Stick");
        _z = AddSurface("Z");
        _x = AddSurface("X");
        _c = AddSurface("C");
        _viewport.SizeChanged += Resize;
        _window.FocusExited += ClearTouches;
        _tree.ProcessFrame += BeginFrame;
        _layer.TreeExiting += Disconnect;
        Resize();
        RefreshVisibility();
    }

    // Native controls retain each touch focus until release, including drags outside the initial hit area.
    // No full-screen input surface sits between the player and the game's UI.
    private Control AddSurface(string name)
    {
        var surface = new Control { Name = name, MouseFilter = Control.MouseFilterEnum.Stop };
        surface.GuiInput += input => OnInput(surface.Position, input);
        _layer.AddChild(surface);
        return surface;
    }

    private void Resize()
    {
        var area = _viewport.GetVisibleRect();
        if (Mobile)
        {
            var safe = _viewport.GetScreenTransform().AffineInverse() * (Rect2)DisplayServer.GetDisplaySafeArea();
            if (area.Intersects(safe)) area = area.Intersection(safe);
        }
        Pad.SetArea(area);
        var layout = Pad.Layout;
        Place(_stick, layout.Stick, layout.StickRadius);
        Place(_z, layout.Center(TouchKey.Z), layout.KeyRadius);
        Place(_x, layout.Center(TouchKey.X), layout.KeyRadius);
        Place(_c, layout.Center(TouchKey.C), layout.KeyRadius);
        _art.QueueRedraw();

        static void Place(Control surface, Vector2 center, float radius)
        {
            surface.Size = Vector2.One * (2.32f * radius);
            surface.Position = center - surface.Size * 0.5f;
        }
    }

    private bool CanUse() => DanmakuPhase.IsActive && DanmakuArenaHost.IsArenaOpen(_arena)
        && _arena.Node.IsVisibleInTree() && !DanmakuArenaHost.IsOverlayBlocking()
        && !DanmakuDeathPresentationGate.IsBlocking && !DanmakuDeathHandler.IsAwaitingAllDeathDecision
        && RunManager.Instance?.IsPaused != true && (!_tree.Paused || DanmakuTimeStopController.IsActive)
        && _arena.LocalSoul is { ParticipatesInDanmaku: true } soul && DanmakuGreenSoulTurn.ShouldAppear(soul);

    internal void RefreshVisibility()
    {
        if (_closed) return;
        var show = CanUse();
        if (_layer.Visible == show) return;
        _layer.Visible = show;
        ClearTouches();
    }

    private void BeginFrame()
    {
        Pad.BeginFrame();
        RefreshVisibility();
    }

    private void ClearTouches()
    {
        Pad.Reset();
        _art.QueueRedraw();
    }

    internal void Close()
    {
        if (_closed) return;
        Disconnect();
        _layer.Visible = false;
        _layer.QueueFree();
    }

    private void Disconnect()
    {
        if (_closed) return;
        _closed = true;
        Pad.Reset();
        _tree.ProcessFrame -= BeginFrame;
        _viewport.SizeChanged -= Resize;
        _window.FocusExited -= ClearTouches;
        _layer.TreeExiting -= Disconnect;
    }

    private void OnInput(Vector2 origin, InputEvent input)
    {
        // The GUI surface absorbs Godot's mouse echo. Never turn it into a second finger.
        if (_closed || input.Device == InputEvent.DeviceIdEmulation || !_layer.Visible || !CanUse()) return;
        var captured = input switch
        {
            InputEventScreenTouch touch => touch.Pressed && !touch.Canceled
                ? Pad.Press(touch.Index, origin + touch.Position) : Pad.Release(touch.Index, touch.Canceled),
            InputEventScreenDrag drag => Pad.Drag(drag.Index, origin + drag.Position),
            InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse => mouse.Pressed && !mouse.Canceled
                ? Pad.Press(MousePointer, origin + mouse.Position) : Pad.Release(MousePointer, mouse.Canceled),
            InputEventMouseMotion mouse => Pad.Drag(MousePointer, origin + mouse.Position),
            _ => false,
        };
        if (captured) _art.QueueRedraw();
    }

    private static readonly Color Ink = new("080b19aa"), Rim = new("fff9ebba"), Light = new("fff9ebf0");

    private void DrawPad()
    {
        var layout = Pad.Layout;
        var s = layout.Scale;
        if (s <= 0) return;
        var center = layout.Stick;
        var radius = layout.StickRadius;
        _art.DrawCircle(center, radius, Ink, antialiased: true);
        _art.DrawCircle(center, radius, Pad.StickDown ? Light : Rim, false, 5 * s, true);
        foreach (var axis in Directions)
        {
            var tip = center + axis * (radius - 16 * s);
            var tail = tip - axis * (18 * s);
            var side = axis.Orthogonal() * (18 * s);
            _art.DrawColoredPolygon([tip, tail + side, tail - side],
                Pad.Direction.Dot(axis) > 0 ? Colors.Gold : Rim);
        }
        var thumb = center + Pad.ThumbOffset;
        _art.DrawCircle(thumb, 56 * s, Pad.StickDown ? Light : Rim, antialiased: true);
        _art.DrawCircle(thumb, 46 * s, Ink, false, 4 * s, true);

        DrawKey(TouchKey.Z, new Color("ffdf68"), [31, 1, 2, 4, 8, 16, 31]);
        DrawKey(TouchKey.X, new Color("73eaff"), [17, 17, 10, 4, 10, 17, 17]);
        DrawKey(TouchKey.C, new Color("ff9bc8"), [14, 17, 16, 16, 16, 17, 14]);
    }

    private static readonly Vector2[] Directions = [Vector2.Up, Vector2.Right, Vector2.Down, Vector2.Left];

    private void DrawKey(TouchKey key, Color accent, ReadOnlySpan<byte> glyph)
    {
        var layout = Pad.Layout;
        var center = layout.Center(key);
        var down = (Pad.Held & key) != 0;
        var radius = layout.KeyRadius;
        _art.DrawCircle(center, radius, down ? accent : Ink, antialiased: true);
        _art.DrawCircle(center, radius, down ? Colors.White : Rim, false, (down ? 8 : 5) * layout.Scale, true);
        var unit = 9 * layout.Scale;
        var origin = center - new Vector2(2.5f, 3.5f) * unit;
        for (var y = 0; y < glyph.Length; y++)
        for (var x = 0; x < 5; x++)
            if ((glyph[y] & (16 >> x)) != 0)
                _art.DrawRect(new Rect2(origin + new Vector2(x, y) * unit, Vector2.One * (unit + 0.5f)),
                    down ? Colors.Black : accent);
    }
}
