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
    private static bool _macroDash, _macroJump;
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
            if (host)
            {
                mode.SetValue(settings, Enum.Parse(mode.PropertyType, "On"));
                // Deliberately reverse physical jump/grab. Touch labels still identify their own actions.
                settings.GetType().GetProperty("Jump")!.SetValue(settings, new List<string> { "X" });
                settings.GetType().GetProperty("Grab")!.SetValue(settings, new List<string> { "Z" });
                var blue = ModType("TouchScheme").GetMethod("Default", Static)!
                    .Invoke(null, [Enum.Parse(ModType("TouchMode"), "Blue")])!;
                var macro = ModType("TouchButton").GetMethod("SuperDash", Static)!.Invoke(null, null)!;
                macro.GetType().GetProperty("X")!.SetValue(macro, 0.81f);
                macro.GetType().GetProperty("Y")!.SetValue(macro, 0.65f);
                var buttons = (System.Collections.IList)ReadKin(blue, "Buttons");
                ModType("TouchButton").GetProperty("CustomLabel")!.SetValue(buttons[1], "攀爬");
                buttons.Add(macro);
                ((System.Collections.IList)ReadKin(settings, "TouchLayouts")).Add(blue);
            }
        }
        else
        {
            Check(_touchFrame >= 33, "touch scenario ended before all checks");
            if (host) Check(_macroDash && _macroJump, "macro did not issue a dash followed by jump");
            if (host && _endedRound == 2)
            {
                var settings = Poll("GetSettings");
                settings.GetType().GetProperty("ToggleSouls")!.SetValue(settings, new List<string> { "J" });
                ModType("DanmakuInput").GetMethod("UseSettings", Static)!.Invoke(null, [settings]);
            }
            _touchFrame = 0;
            _macroDash = _macroJump = false;
        }
        if (host && _endedRound < 3)
            ModType("DanmakuSoulColorOverride").GetMethod("TrySet", Static)!
                .Invoke(null, [Enum.Parse(ModType("DanmakuSoulColor"), "Blue")]);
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
        var scheme = ReadKin(layout, "Scheme");
        var buttons = (System.Collections.IList)ReadKin(scheme, "Buttons");
        Vector2 KeyAt(int slot) => (Vector2)layout.GetType().GetMethod("Center", Instance)!
            .Invoke(layout, [buttons[slot]])!;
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

        void Toggle(bool down)
        {
            var code = _endedRound == 1 ? Key.H : Key.J;
            using var ev = new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = down };
            Input.ParseInputEvent(ev);
        }
        void CheckAlly(bool visible)
        {
            var other = ((System.Collections.IEnumerable)ReadKin(arena, "Souls")).Cast<object>()
                .Single(s => !ReferenceEquals(s, soul));
            Check(((Control)ReadKin(other, "Node")).Visible == visible && node.Visible,
                "ally visibility must toggle once per press and leave the local SOUL alone");
        }

        if (_touchFrame >= 18)
        {
            if ((bool)Poll("IsDashHeld")) _macroDash = true;
            if (_macroDash && (bool)Poll("IsJumpHeld")) _macroJump = true;
        }
        switch (++_touchFrame)
        {
            case 1:
                Check(layer.Visible && (Vector2)Poll("ReadMoveDirection") == Vector2.Zero
                    && !(bool)Poll("IsSlowMoveHeld"), "pad was hidden or carried a previous hold");
                _startX = node.Position.X;
                Press(1, center);
                Send(new InputEventScreenDrag { Index = 1, Position = center + Vector2.Right * 90 });
                Check(buttons.Count == 4 && ReadKin(scheme, "Mode").ToString() == "Blue", "expected custom blue pad");
                Check((string)ReadKin(buttons[1]!, "CustomLabel") == "攀爬", "lost touch label in battle");
                Press(2, KeyAt(1));
                Check((bool)Poll("IsGrabHeld") && !(bool)Poll("IsJumpHeld"), "grab must not jump");
                Press(3, KeyAt(0));
                Check((Vector2)Poll("ReadMoveDirection") == Vector2.Right && !(bool)Poll("IsSlowMoveHeld")
                    && (bool)Poll("IsGrabHeld") && (bool)Poll("IsJumpHeld") && !(bool)Poll("IsShootHeld")
                    && !(bool)Poll("IsSplitSwitchHeld") && !(bool)Poll("IsTimeStopHeld"), "multi-touch bindings");
                break;
            case 5:
                Shot("held");
                Check(node.Position.X > _startX, "synthetic drag did not move the local soul");
                Send(new InputEventScreenTouch { Index = 2, Position = center, Pressed = false });
                Check(!(bool)Poll("IsGrabHeld") && (bool)Poll("IsJumpHeld") &&
                    (Vector2)Poll("ReadMoveDirection") == Vector2.Right, "releasing grab outside stole the other fingers");
                Send(new InputEventScreenDrag { Index = 3, Position = KeyAt(2) });
                Check((bool)Poll("IsDashHeld") && !(bool)Poll("IsJumpHeld"), "slide jump to dash");
                Press(2, KeyAt(1));
                Check((bool)Poll("IsGrabHeld") && (bool)Poll("IsDashHeld"), "reusing a released touch id");
                var trace = (string)ModType("TouchLog").GetMethod("Snapshot", Static)!.Invoke(null, null)!;
                Check(trace.Contains("battle/Blue input up id=2") && trace.Contains("pointers=3"),
                    "battle fingers did not reach the pre-GUI receiver");
                layer.GetWindow().EmitSignal(Window.SignalName.FocusExited);
                Check(!(bool)Poll("IsDashHeld") && !(bool)Poll("IsGrabHeld")
                    && (Vector2)Poll("ReadMoveDirection") == Vector2.Zero, "focus loss did not release fingers");
                break;
            case 6:
                foreach (var down in new[] { true, false })
                    Send(new InputEventMouseButton { Device = (int)InputEvent.DeviceIdEmulation,
                        ButtonIndex = MouseButton.Left, Position = KeyAt(2), Pressed = down });
                Check(!(bool)Poll("IsDashHeld"), "touch-to-mouse echo repeated a press");
                break;
            case 7:
                Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = KeyAt(2), Pressed = true });
                Check((bool)Poll("IsDashHeld"), "single-pointer fallback missed dash");
                Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = KeyAt(2), Pressed = false });
                break;
            case 9:
                Check(!(bool)Poll("IsDashHeld"), "single-pointer fallback did not release dash");
                Shot("idle");
                Press(2, KeyAt(1));
                Press(4, KeyAt(3));
                Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
                break;
            case 13:
                Check(!layer.Visible && !(bool)Poll("IsGrabHeld") && !(bool)Poll("IsDashHeld"), "pause did not clear the pad");
                if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack
                    || stack.Stack.Peek() is not NPauseMenu menu)
                    throw new InvalidOperationException("pause menu did not open during touch input");
                Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
                break;
            case 18:
                Check(layer.Visible && !(bool)Poll("IsGrabHeld") && !(bool)Poll("IsJumpHeld"), "pad did not resume neutral");
                Press(2, KeyAt(1)); // Deliberately omit the release before the next card turn.
                Press(4, KeyAt(3));
                Send(new InputEventScreenTouch { Index = 4, Position = KeyAt(3), Pressed = false });
                GD.Print("BBT_SMOKE Touch movement, actions, mouse fallback, focus and pause passed");
                break;
            case 22:
                CheckAlly(true);
                Toggle(true);
                break;
            case 26:
                CheckAlly(false);
                Toggle(false);
                break;
            case 29:
                CheckAlly(false);
                Toggle(true);
                break;
            case 33:
                Toggle(false);
                CheckAlly(true);
                GD.Print($"BBT_SMOKE ally visibility round {_endedRound} passed");
                break;
            case 90:
                Shot("combat");
                break;
        }
    }
}
