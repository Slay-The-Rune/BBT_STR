using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

public static partial class LiveCombatProbe
{
    private static bool _touch;
    private static int _touchFrame;
    private static float _startX;

    private static object? TouchPad => ModType("DanmakuArenaHost").GetProperty("TouchPad", Static)!.GetValue(null);
    private static object Poll(string method) => ModType("DanmakuInput").GetMethod(method, Static)!.Invoke(null, null)!;

    private static void CheckTouchTurn(bool host)
    {
        Check(TouchPad == null && (Vector2)Poll("ReadMoveDirection") == Vector2.Zero
            && !(bool)Poll("IsSlowMoveHeld"), "touch input survived into card play");
        if (_endedRound == 1)
        {
            var settings = Poll("GetSettings");
            var mode = settings.GetType().GetProperty("TouchControls")!;
            Check(mode.GetValue(settings)!.ToString() == "Auto", "unexpected touch default");
            if (host) mode.SetValue(settings, Enum.Parse(mode.PropertyType, "On"));
        }
        else
        {
            Check(_touchFrame >= 18, "touch scenario ended before all checks");
            _touchFrame = 0;
        }
        GD.Print($"BBT_SMOKE Touch turn {_endedRound} clear host={host}");
    }

    private static void ObserveTouch(bool host)
    {
        if (_arena.GetValue(null) is not { } arena) return;
        var root = (Control)ReadKin(arena, "Node");
        if (!host)
        {
            Check(TouchPad == null && (Vector2)Poll("ReadMoveDirection") == Vector2.Zero,
                "desktop guest received the host's pad or movement");
            _touchFrame++;
            return;
        }
        if (TouchPad is not { } pad || _touchFrame >= 90) return;
        var layer = root.GetNode<CanvasLayer>("DanmakuTouchControls");
        var soul = ReadKin(arena, "LocalSoul");
        if (_touchFrame == 0 && !(bool)soul.GetType().GetField("_inputEnabled", Instance)!.GetValue(soul)!) return;
        var node = (Control)ReadKin(soul, "Node");
        var view = root.GetViewport();
        var layout = ReadKin(pad, "Layout");
        var center = (Vector2)ReadKin(layout, "Stick");
        Vector2 KeyAt(string name) => (Vector2)layout.GetType().GetMethod("Center", Instance)!
            .Invoke(layout, [Enum.Parse(ModType("TouchKey"), name)])!;
        void Send(InputEvent ev)
        {
            using (ev) view.PushInput(ev, true);
        }
        void Press(int id, Vector2 at) => Send(new InputEventScreenTouch { Index = id, Position = at, Pressed = true });
        void Shot(string name)
        {
            if (!CommandLineHelper.HasArg("bbt-touch-shots")) return;
            using var image = view.GetTexture().GetImage();
            Check(image.SavePng($"user://Touch-{_endedRound}-{name}.png") == Error.Ok, "touch screenshot");
        }

        switch (++_touchFrame)
        {
            case 1:
                Check(layer.Visible && (Vector2)Poll("ReadMoveDirection") == Vector2.Zero
                    && !(bool)Poll("IsSlowMoveHeld"), "pad was hidden or carried a previous hold");
                _startX = node.Position.X;
                Press(1, center);
                Send(new InputEventScreenDrag { Index = 1, Position = center + Vector2.Right * 90 });
                Press(2, KeyAt("X"));
                Press(3, KeyAt("Z"));
                Check((Vector2)Poll("ReadMoveDirection") == Vector2.Right && (bool)Poll("IsSlowMoveHeld")
                    && (bool)Poll("IsGrabHeld") && (bool)Poll("IsJumpHeld") && (bool)Poll("IsShootHeld")
                    && (bool)Poll("IsSplitSwitchHeld") && (bool)Poll("IsTimeStopHeld"), "multi-touch bindings");
                break;
            case 5:
                Shot("held");
                Check(node.Position.X > _startX, "synthetic drag did not move the local soul");
                Send(new InputEventScreenDrag { Index = 3, Position = KeyAt("C") });
                Check((bool)Poll("IsDashHeld") && !(bool)Poll("IsJumpHeld"), "slide Z to C");
                layer.GetWindow().EmitSignal(Window.SignalName.FocusExited);
                Check(!(bool)Poll("IsDashHeld") && !(bool)Poll("IsSlowMoveHeld")
                    && (Vector2)Poll("ReadMoveDirection") == Vector2.Zero, "focus loss did not release fingers");
                break;
            case 6:
                foreach (var down in new[] { true, false })
                    Send(new InputEventMouseButton { Device = (int)InputEvent.DeviceIdEmulation,
                        ButtonIndex = MouseButton.Left, Position = KeyAt("C"), Pressed = down });
                Check(!(bool)Poll("IsDashHeld"), "touch-to-mouse echo repeated a press");
                break;
            case 7:
                Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = KeyAt("C"), Pressed = true });
                Check((bool)Poll("IsDashHeld"), "single-pointer fallback missed C");
                Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = KeyAt("C"), Pressed = false });
                break;
            case 9:
                Check(!(bool)Poll("IsDashHeld"), "single-pointer fallback did not release C");
                Shot("idle");
                Press(2, KeyAt("X"));
                Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
                break;
            case 13:
                Check(!layer.Visible && !(bool)Poll("IsSlowMoveHeld"), "pause did not clear the pad");
                if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack
                    || stack.Stack.Peek() is not NPauseMenu menu)
                    throw new InvalidOperationException("pause menu did not open during touch input");
                Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
                break;
            case 18:
                Check(layer.Visible && !(bool)Poll("IsSlowMoveHeld"), "pad did not resume neutral");
                Press(2, KeyAt("X")); // Deliberately omit the release before the next card turn.
                GD.Print("BBT_SMOKE Touch movement, actions, mouse fallback, focus and pause passed");
                break;
            case 90:
                Shot("combat");
                break;
        }
    }
}
