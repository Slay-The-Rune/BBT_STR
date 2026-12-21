using Godot;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>A viewport-space layer owned by one arena opening. Never emits global key events.</summary>
internal sealed class DanmakuTouchControls
{
    private readonly CanvasLayer _layer = new()
    {
        Name = "DanmakuTouchControls",
        Layer = 1,
        ProcessMode = Node.ProcessModeEnum.Always,
    };
    private readonly Node2D _art = new() { TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
    private readonly DanmakuArena _arena;
    private readonly SceneTree _tree;
    private readonly Viewport _viewport;
    private readonly Window _window;
    private readonly List<Control> _surfaces = [];
    private readonly List<TouchScheme> _saved;
    private bool _closed;
    private ulong _lastTick;
    internal DanmakuTouchPad Pad { get; } = new();

    internal static bool Mobile => OS.HasFeature("mobile") || OS.HasFeature("android") || OS.HasFeature("ios");

    internal static DanmakuTouchControls? Open(DanmakuArena arena)
    {
        var settings = DanmakuInput.GetSettings();
        var mode = settings.TouchControls;
        if (mode == TouchControlMode.Off ||
            (mode != TouchControlMode.On && !Mobile && !DisplayServer.IsTouchscreenAvailable()))
            return null;
        return new DanmakuTouchControls(arena, settings.TouchLayouts);
    }

    private DanmakuTouchControls(DanmakuArena arena, List<TouchScheme> saved)
    {
        _arena = arena;
        _saved = saved;
        _tree = arena.Node.GetTree();
        _viewport = arena.Node.GetViewport();
        _window = arena.Node.GetWindow();
        arena.Node.AddChild(_layer);
        _art.Draw += () => TouchPadView.Draw(_art, Pad);
        _layer.AddChild(_art);
        _viewport.SizeChanged += Resize;
        _window.FocusExited += ClearTouches;
        _tree.ProcessFrame += BeginFrame;
        _layer.TreeExiting += Disconnect;
        Resize();
        RefreshVisibility();
    }

    private TouchMode CurrentMode()
    {
        if (_arena.LocalSoul?.RightHalf != null) return TouchMode.Split;
        DanmakuSoulColorOverride.TryGetActive(out var color);
        return color switch
        {
            DanmakuSoulColor.Blue => TouchMode.Blue,
            DanmakuSoulColor.Green => TouchMode.Green,
            DanmakuSoulColor.Purple => TouchMode.Purple,
            DanmakuSoulColor.Cyan => TouchMode.Cyan,
            DanmakuSoulColor.Yellow => TouchMode.Yellow,
            DanmakuSoulColor.Orange => TouchMode.Orange,
            _ => TouchMode.Red,
        };
    }

    private void Resize()
    {
        var scheme = TouchScheme.Load(_saved, CurrentMode());
        var layout = new TouchLayout(TouchPadView.SafeArea(_viewport), scheme);
        Pad.Configure(layout);
        // Native GUI controls keep each finger's touch focus even beyond its starting rectangle.
        // Only the stick and visible buttons intercept the underlying HUD.
        while (_surfaces.Count <= scheme.Buttons.Count)
        {
            var surface = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
            surface.GuiInput += input => OnInput(surface.Position, input);
            _layer.AddChild(surface);
            _surfaces.Add(surface);
        }
        for (var i = 0; i < _surfaces.Count; i++)
        {
            var surface = _surfaces[i];
            surface.Visible = i <= scheme.Buttons.Count;
            if (!surface.Visible) continue;
            var key = i == 0 ? scheme.Stick : scheme.Buttons[i - 1];
            surface.Size = Vector2.One * (2 * layout.HitRadius(key));
            surface.Position = layout.Center(key) - surface.Size * 0.5f;
        }
        _lastTick = Time.GetTicksMsec();
        _art.QueueRedraw();
    }

    private bool CanUse() => !StrControlsPanel.IsOpen && DanmakuPhase.IsActive && DanmakuArenaHost.IsArenaOpen(_arena)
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
        RefreshVisibility();
        if (!_layer.Visible) return;
        if (Pad.Layout.Scheme.Mode != CurrentMode()) Resize();
        var now = Time.GetTicksMsec();
        if (Pad.BeginFrame((int)(now - _lastTick))) _art.QueueRedraw();
        _lastTick = now;
    }

    private void ClearTouches()
    {
        Pad.Reset();
        _lastTick = Time.GetTicksMsec();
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
        if (!_closed && _layer.Visible && CanUse() && TouchPadView.Route(Pad, origin, input))
            _art.QueueRedraw();
    }
}
