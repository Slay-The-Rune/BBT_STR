using System.Text.Json;
using BBT_STR.Combat;
using Godot;

internal static class TouchPadScenarios
{
    internal static void Run(Action<bool, string> check)
    {
        var defaults = new DanmakuSettingsDto();
        check(defaults.Jump.Contains("action:ui_accept") && defaults.Shoot.Contains("action:ui_accept"),
            "jump and shoot retain the game action binding");
        check(DanmakuBinding.Parse("ACTION: Test+Action ").Action == "Test+Action", "preserve action case");
        check(DanmakuBinding.Parse("Control + z").Keys.SequenceEqual([Key.Ctrl, Key.Z]), "chord");
        check(DanmakuBinding.Parse("1").Keys.SequenceEqual([Key.Key1]), "digit key");
        check(DanmakuBinding.Parse("Shift").Keys.SequenceEqual([Key.Shift]), "standalone modifier");
        check(DanmakuBinding.Normalize("KP Enter") == "KpEnter" && DanmakuBinding.Normalize("Return") == "Enter",
            "saved aliases");
        check(DanmakuBinding.Parse("Ctrl+bogus").Keys.Length == 0
            && DanmakuBinding.Parse("action: ").Action == null, "invalid bindings stay inactive");

        var pad = new DanmakuTouchPad();
        var blue = TouchScheme.Default(TouchMode.Blue);
        var area = new Rect2(0, 0, 1920, 1080);
        foreach (var size in new Vector2[] { new(1920, 1080), new(1080, 810), new(2400, 1080), new(680, 900) })
        {
            var space = new Rect2(new Vector2(65, 31), size);
            var inset = new TouchLayout(space, blue);
            check(space.Grow(-inset.HitRadius(blue.Stick)).HasPoint(inset.Stick)
                && blue.Buttons.All(k => space.Grow(-inset.HitRadius(k)).HasPoint(inset.Center(k))
                    && inset.Hit(inset.Center(k)) == k && inset.Fits(k)), $"touch controls fit safe area {size}");
        }

        var layout = new TouchLayout(area, blue);
        pad.Configure(layout);
        var stick = layout.Stick;
        var radius = layout.StickRadius;
        var jump = layout.Center(blue.Buttons[0]);
        var grab = layout.Center(blue.Buttons[1]);
        var dash = layout.Center(blue.Buttons[2]);
        check(!pad.Press(3, area.GetCenter()) && !pad.Drag(3, jump) && !pad.Release(3, false),
            "outside touches remain unclaimed even when dragged over a button");
        check(pad.Press(1, stick + Vector2.Right * (radius * 0.1f)) && pad.Direction == Vector2.Zero,
            "stick dead zone prevents drift");
        pad.Press(6, stick + Vector2.Left * radius);
        pad.Drag(6, stick + Vector2.Down * radius);
        check(pad.Direction == Vector2.Zero && pad.Drag(1, stick + new Vector2(3, -3) * radius)
            && pad.Direction == new Vector2(1, -1) && pad.ThumbOffset.Length() < radius,
            "stick keeps its original finger and clamps diagonal drags outside the base");
        pad.Press(7, jump);
        pad.Press(9, grab);
        pad.BeginFrame(16);
        check(pad.Output == (TouchAction.Jump | TouchAction.Grab) && pad.Direction == new Vector2(1, -1),
            "no shoot, time stop, split or slow input leaks from blue jump and grab");
        pad.Drag(7, dash);
        check(pad.Held == (TouchAction.Dash | TouchAction.Grab), "slide between jump and dash");
        pad.Press(4, dash);
        pad.Release(7, true);
        pad.Drag(9, stick);
        check(pad.Held == TouchAction.Dash && pad.Direction == new Vector2(1, -1),
            "two fingers on one button release independently and a drag cannot take over movement");
        pad.Drag(1, stick + new Vector2(-1, 0.15f) * radius);
        check(pad.Direction == Vector2.Left && pad.Release(1, false) && pad.Direction == Vector2.Zero
            && !pad.StickDown && pad.IsDown(TouchAction.Dash), "lifting the stick does not release dash");
        pad.Reset();
        pad.Press(7, jump);
        pad.Release(7, false);
        pad.BeginFrame(16);
        check(pad.IsDown(TouchAction.Jump), "short tap survives until the soul polls");
        pad.BeginFrame(16);
        pad.Press(8, dash);
        pad.Release(8, true);
        check(pad.Output == TouchAction.None, "no repeat after tap or canceled press");

        pad.Press(0, jump);
        pad.Press(9, stick + Vector2.Right * radius);
        pad.Press(17, stick);
        for (var frame = 0; frame < 180; frame++) pad.BeginFrame(16);
        check(pad.Direction == Vector2.Right && pad.IsDown(TouchAction.Jump) && pad.PointerCount == 3,
            "button before joystick and long stationary holds stay independent");
        check(pad.Release(17, false) && pad.Release(0, false) && pad.Direction == Vector2.Right
            && pad.Held == TouchAction.None, "the second stick finger cannot release the first");
        pad.Press(0, grab);
        pad.Release(0, false);
        pad.Press(0, jump);
        pad.BeginFrame(16);
        pad.Release(0, false);
        pad.BeginFrame(16);
        check(pad.Output == TouchAction.None && pad.StickDown && pad.PointerCount == 1,
            "rapidly reusing a finger id for grab then jump leaves no stuck button");
        pad.Press(2, grab);
        pad.Release(9, true);
        check(pad.Direction == Vector2.Zero && pad.IsDown(TouchAction.Grab),
            "canceling the original stick finger does not cancel grab");
        check(!pad.Press(2, area.GetCenter()) && !pad.Owns(2) && pad.Output == TouchAction.None,
            "a recycled id outside the pad clears an orphaned press without claiming the new touch");

        var macro = TouchButton.SuperDash();
        check(layout.PlaceNew(macro), "macro gets a free position");
        blue.Buttons.Add(macro);
        var target = layout.Center(macro);
        pad.Press(1, stick + Vector2.Right * radius);
        pad.Press(2, target);
        pad.Release(2, false);
        pad.BeginFrame(16);
        check(pad.Output == TouchAction.Dash && pad.Direction == Vector2.Right, "one tap starts dash without stealing aim");
        pad.BeginFrame(49);
        check(pad.Output == TouchAction.Dash, "dash still held at 49ms");
        pad.BeginFrame(1);
        check(pad.Output == TouchAction.None, "dash released at 50ms");
        pad.BeginFrame(29);
        check(pad.Output == TouchAction.None, "jump waits for the selected interval");
        pad.BeginFrame(1);
        check(pad.Output == TouchAction.Jump, "jump starts 80ms after dash");
        pad.Press(3, jump);
        pad.BeginFrame(90);
        pad.BeginFrame(60);
        check(pad.IsDown(TouchAction.Jump) && !pad.Lit(macro), "macro ending preserves a manual hold");
        pad.Release(3, false);
        check(!pad.IsDown(TouchAction.Jump), "manual release after macro");
        macro.Steps[1].DelayMs = 0;
        pad.Press(2, target);
        pad.BeginFrame(25);
        check(pad.Output == (TouchAction.Jump | TouchAction.Dash), "zero interval gives simultaneous input");
        pad.Release(2, true);
        check(pad.Output == TouchAction.None, "canceled pointer stops its running macro");
        macro.Steps[1] = new TouchStep { Action = TouchAction.Dash, HoldMs = 10, DelayMs = 15 };
        pad.Press(4, target);
        pad.BeginFrame(16);
        pad.BeginFrame(65);
        check(pad.Output == TouchAction.None, "a repeated action gets a release frame even after a frame drop");
        pad.BeginFrame(16);
        check(pad.Output == TouchAction.Dash, "repeat starts on a new press edge");
        pad.BeginFrame(16);
        check(pad.Output == TouchAction.None, "holding a macro button never loops");
        pad.Release(4, false);
        pad.Press(5, target);
        pad.BeginFrame(16);
        pad.Configure(new TouchLayout(area, TouchScheme.Default(TouchMode.Red)));
        pad.BeginFrame(90);
        check(!pad.StickDown && pad.Output == TouchAction.None && !pad.Drag(1, grab) && !pad.Drag(5, dash),
            "layout changes clear pointers and pending steps");

        var draft = TouchScheme.Load([blue], TouchMode.Blue);
        var editor = new TouchLayout(area, draft);
        check(editor.TrySwap(draft.Buttons[0], grab) && editor.Hit(jump)?.Action == TouchAction.Grab
            && editor.Hit(grab)?.Action == TouchAction.Jump && !editor.TrySwap(draft.Buttons[0], stick),
            "dropping jump onto grab exchanges their positions without moving the stick");
        editor.TrySwap(draft.Buttons[0], jump);
        draft.Buttons[0].Steps[0].Action = TouchAction.Grab;
        draft.Buttons[1].Steps[0].Action = TouchAction.Jump;
        draft.Buttons[3].Name = "Double";
        draft.Buttons[3].Size = 125;
        check(blue.Buttons[0].Action == TouchAction.Jump && macro.Name == "SuperDash", "editing uses a detached copy");
        var custom = new TouchLayout(area, draft);
        custom.Move(draft.Buttons[3], custom.Stick);
        check(!custom.Fits(draft.Buttons[3]), "reject a button overlapping the stick");
        custom.Move(draft.Buttons[3], new Vector2(480, 540));
        var saved = JsonSerializer.Deserialize<List<TouchScheme>>(JsonSerializer.Serialize(new[] { draft }));
        var loaded = TouchScheme.Load(saved, TouchMode.Blue);
        var restored = new TouchLayout(new Rect2(0, 0, 960, 540), loaded);
        pad.Configure(restored);
        pad.Press(8, restored.Center(loaded.Buttons[0]));
        check(pad.Output == TouchAction.Grab, "reassigned button executes its displayed action after reload");
        check(loaded.Buttons[3].Name == "Double" && loaded.Buttons[3].Size == 125 &&
            restored.Center(loaded.Buttons[3]) == new Vector2(240, 270) && loaded.Buttons[3].Steps[1].DelayMs == 15,
            "custom name, position, size and timing survive serialization and rescaling");
        check(TouchScheme.Load(saved, TouchMode.Yellow).Buttons.First().Action == TouchAction.Shoot
            && TouchScheme.Load(null, TouchMode.Green).Buttons.Count == 0, "new and missing modes use their own defaults");
        foreach (var mode in Enum.GetValues<TouchMode>())
        {
            var preset = TouchScheme.Default(mode);
            foreach (var original in preset.Buttons)
            {
                original.CustomLabel = "  My key  ";
                var copy = JsonSerializer.Deserialize<TouchScheme>(JsonSerializer.Serialize(preset))!;
                var named = TouchScheme.Load([copy], mode);
                var button = named.Buttons[preset.Buttons.IndexOf(original)];
                check(!button.Macro && button.CustomLabel == "My key" && button.Action == original.Action,
                    $"renamed {mode} {original.Action} keeps its action");
                var namedLayout = new TouchLayout(area, named);
                pad.Configure(namedLayout);
                pad.Press(1, namedLayout.Center(button));
                for (int i = 0; i < 10; i++) pad.BeginFrame(50);
                check(pad.Output == original.Action, $"renamed {mode} {original.Action} remains held");
                pad.Release(1, false);
                pad.BeginFrame(16);
                check(pad.Output == TouchAction.None, $"renamed {mode} releases normally");
                button.Name = "Combo";
                button.Steps.Add(new TouchStep { Action = TouchAction.Up, DelayMs = 100 });
                var macroCopy = TouchScheme.CopyButton(button, mode);
                check(macroCopy.Macro && macroCopy.Steps.Count == 2 && macroCopy.Action == original.Action,
                    $"converted {mode} stores all steps");
                macroCopy.KeepFirstAction();
                check(!macroCopy.Macro && macroCopy.Steps.Count == 1 && macroCopy.Action == original.Action
                    && macroCopy.CustomLabel == "My key" && macroCopy.X == original.X && macroCopy.Y == original.Y
                    && macroCopy.Size == original.Size && button.Macro && button.Steps.Count == 2,
                    $"restoring {mode} leaves the existing combo untouched until commit");
            }
        }
        draft.Buttons.Clear();
        check(TouchScheme.Load([draft], TouchMode.Blue).Buttons.Count == 0, "deliberately removed buttons stay removed");
    }
}
