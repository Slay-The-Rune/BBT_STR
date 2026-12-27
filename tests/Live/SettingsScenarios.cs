using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using MegaCrit.Sts2.Core.Saves;

public static partial class LiveCombatProbe
{
    private static async Task CheckCorners(Control frame)
    {
        var corners = new List<(ColorRect Soul, float Angle, float Scale)>();
        foreach (var bottom in new[] { false, true })
        foreach (var right in new[] { false, true })
        {
            var soul = frame.GetNode<ColorRect>((bottom ? "Bottom" : "Top") + (right ? "RightSoul" : "LeftSoul"));
            var corner = new Vector2(right ? frame.Size.X : 0, bottom ? frame.Size.Y : 0);
            Check(soul.IsVisibleInTree() && (soul.Position + soul.PivotOffset).DistanceTo(corner) < 16,
                $"SOUL misplaced on {frame.Name}: {soul.Position} vs {corner}");
            corners.Add((soul, soul.Rotation, soul.Scale.X));
        }
        var turned = new HashSet<ColorRect>();
        var breathed = new HashSet<ColorRect>();
        for (int i = 0; i < 16; ++i)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            foreach (var (soul, angle, scale) in corners)
            {
                if (Math.Abs(soul.Rotation - angle) > 0.001f) turned.Add(soul);
                if (Math.Abs(soul.Scale.X - scale) > 0.0001f) breathed.Add(soul);
                Check(soul.Scale.X is >= 0.94f and <= 1.06f && soul.Scale.X == soul.Scale.Y, "corner scale");
            }
        }
        Check(turned.Count == 4 && breathed.Count == 4, $"stationary SOUL on {frame.Name}");
    }

    private static async Task CheckSettings()
    {
        var menu = NGame.Instance!.MainMenu!;
        var saves = SaveManager.Instance;
        var data = _mod.GetType("BBT_STR.Persistence.StrData", true)!;
        object Stored(string name)
        {
            var file = data.GetProperty(name, Static)!.GetValue(null)!;
            return file.GetType().GetProperty("Value", Instance)!.GetValue(file)!;
        }
        bool Tutorial()
        {
            var value = Stored("Tutorial");
            return (bool)value.GetType().GetProperty("ClearedByrdonisEntry")!.GetValue(value)!;
        }
        static List<string> Keys(object dto, string field) =>
            (List<string>)dto.GetType().GetProperty(field)!.GetValue(dto)!;
        var settings = Poll("GetSettings");
        Check(Keys(settings, "MoveUp").SequenceEqual(["R", "Up"]), "did not import saved bindings");
        Check(Tutorial(), "legacy tutorial missing");
        saves.SwitchProfileId(2);
        Check(!Tutorial() && settings == Stored("Controls"), "profile switch mixed account and tutorial scopes");
        saves.SwitchProfileId(1);
        Check(Tutorial(), "profile one did not rehydrate");
        var debug = _mod.GetType("BBT_STR.Equipments.SoulEquipmentDebug", true)!;
        Check(debug.GetProperty("IsEnabled", Static)!.GetValue(null) is true, "debug toggle was lost");
        Check(debug.GetMethod("Toggle", Static)!.Invoke(null, null) is false, "debug toggle did not persist");

        async Task Frames(int n)
        {
            while (n-- > 0)
                await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
        async Task Shot(string name)
        {
            if (!CommandLineHelper.HasArg("bbt-settings-shots")) return;
            await Frames(15);
            using var image = _tree.Root.GetTexture().GetImage();
            Check(image.SavePng($"user://RR-{name}.png") == Error.Ok, $"save {name} screenshot");
        }
        menu.OpenSettingsMenu();
        await Until(() => menu.SubmenuStack.Peek() is NSettingsScreen, "open settings");
        var screen = menu.SubmenuStack.Peek()!;
        await Frames(50);
        var opener = screen.FindChild("BBT_STR_Controls", true, false) as Button;
        Check(opener is { Visible: true } && opener.IsVisibleInTree(), "missing settings entry");
        await Shot("entry");

        await CheckCorners(opener!);
        await CheckYellowShots(Key.Z, fire: true, charge: true);

        void Press(string name)
        {
            var button = screen.FindChild(name, true, false) as Button;
            Check(button != null && button.IsVisibleInTree(), "missing control " + name);
            button!.EmitSignal(BaseButton.SignalName.Pressed);
        }
        void Send(Key code, bool down)
        {
            using var ev = new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = down };
            _tree.Root.PushInput(ev, true);
        }
        Press("BBT_STR_Controls");
        await Frames(3);
        await CheckCorners(opener!.FindChild("Opacity", true, false).GetParent<Control>());
        await Shot("controls");
        HSlider Channel(string channel) => (HSlider)opener.FindChild("RedSoul" + channel, true, false)!;
        Texture2D Preview() => ((TextureRect)opener.FindChild("RedSoulPreview", true, false)!).Texture;
        var originalHeart = Preview();
        Check(Channel("R").Value == 255 && Channel("G").Value == 0 && Channel("B").Value == 0,
            "legacy red SOUL default");
        Channel("R").Value = 0;
        if (CommandLineHelper.HasArg("bbt-settings-shots"))
        {
            using var black = Preview().GetImage();
            Check(black.GetPixel(20, 20) == Colors.Black && black.GetPixel(0, 20) == Colors.White
                && black.GetPixel(0, 0).A == 0, "black fill needs a visible edge and transparent corners");
            await Shot("dark-soul");
        }
        Press("ResetRedSoul");
        Check(Preview() == originalHeart, "color-only reset should restore the original asset");
        Channel("R").Value = 37;
        Channel("G").Value = 206;
        Channel("B").Value = 175;
        Check(Preview() != originalHeart && (string)ReadKin(Poll("GetSettings"), "RedSoulColor") == "FF0000",
            "preview should change only the draft");
        await Shot("custom-soul");
        Press("BindingPage");
        await Frames(3);
        await Shot("debug-keys");
        Press("Key_debugHit_0");
        Press("BindU");
        await Frames(2);
        Press("BindingPage");
        var customKeys = new (string Row, Key Code, string Poll)[]
        {
            ("slowMove", Key.R, "IsSlowMoveHeld"),
            ("toggleSouls", Key.J, "IsToggleSoulsHeld"),
            ("splitSwitch", Key.B, "IsSplitSwitchHeld"),
            ("yellowCharge", Key.Y, "IsYellowChargeHeld"),
            ("orangeCharge", Key.O, "IsOrangeChargeHeld"),
        };
        foreach (var (row, code, _) in customKeys)
        {
            Press($"Key_{row}_0");
            Press("Bind" + code);
            await Frames(2);
        }
        Press("Add_moveUp");
        await Frames(3);
        await CheckCorners(opener!.FindChild("BindK", true, false).GetParent<Control>());
        await Shot("keyboard");
        Press("BindK");
        await Frames(2);
        Press("Key_moveUp_0");
        Send(Key.Q, true);
        Send(Key.Q, false);
        await Frames(2);
        Press("Add_dash");
        Send(Key.Alt, true);
        Send(Key.Alt, false);
        await Frames(3);
        Press("Touch_On");
        var slider = (HSlider)opener!.FindChild("Opacity", true, false)!;
        Check(slider.Value == 7, "old opacity");
        slider.Value = 4;
        Press("EditLayouts");
        await Frames(3);
        Check(opener.FindChild("TouchLayoutEditor", true, false) != null, "missing layout editor");
        var editor = opener.FindChild("TouchLayoutEditor", true, false)!;
        var arena = (Control)editor.FindChild("NDanmakuArena", true, false)!;
        var heart = arena.GetNode<Control>("Interior/Soul");
        var origin = heart.Position;
        Check(heart.IsVisibleInTree() && arena.HasNode("Border"), "missing practice frame or SOUL");
        await Shot("layout");
        Press("TestLayout");
        await Until(() => heart.Position.Y > origin.Y + 130, "practice gravity");
        var bounds = _tree.Root.GetVisibleRect();
        var stick = bounds.Position + bounds.Size * new Vector2(370f / 1920, 1 - 184f / 1080);
        var jump = bounds.Position + bounds.Size * new Vector2(1 - 478f / 1920, 1 - 124f / 1080);
        void TouchAt(int id, Vector2 point, bool down)
        {
            using var input = new InputEventScreenTouch { Index = id, Position = point, Pressed = down };
            _tree.Root.PushInput(input, true);
        }
        // The fall uses real elapsed time. A fixed frame count can still be midair on a fast client.
        var previousY = heart.Position.Y;
        var settled = 0;
        for (var i = 0; i < 300 && settled < 4; i++)
        {
            await Frames(1);
            settled = Mathf.IsEqualApprox(previousY, heart.Position.Y) ? settled + 1 : 0;
            previousY = heart.Position.Y;
        }
        Check(settled == 4, "practice did not reach the floor");
        var ground = heart.Position;
        TouchAt(0, stick + Vector2.Right * bounds.Size.Y * 0.06f, true);
        TouchAt(1, jump, true);
        await Frames(5);
        Check(heart.Position.X > ground.X && heart.Position.Y < ground.Y,
            $"practice jump and steer {ground} -> {heart.Position} at {stick} / {jump}");
        await Shot("layout-pressed");
        TouchAt(1, jump, false);
        TouchAt(0, stick, false);
        await Frames(2);
        var grab = bounds.Position + bounds.Size * new Vector2(1 - 296f / 1920, 1 - 150f / 1080);
        var outside = bounds.GetCenter();
        TouchAt(4, grab, true);
        TouchAt(8, stick + Vector2.Right * 60, true);
        TouchAt(4, outside, false);
        TouchAt(4, jump, true);
        TouchAt(4, outside, false);
        using (var cancel = new InputEventScreenTouch { Index = 8, Position = outside, Canceled = true })
            _tree.Root.PushInput(cancel, true);
        await Frames(2);
        string Trace() => (string)ModType("TouchLog").GetMethod("Snapshot", Static)!.Invoke(null, null)!;
        var trace = Trace();
        Check(trace.Contains("practice/Blue input down id=8") && trace.Contains("input up id=4")
            && trace.Contains("input cancel id=8") && trace.Contains("pointers=2") &&
            trace.TrimEnd().Split('\n')[^1].Contains("pointers=0 stick=False"),
            "practice must receive each finger before GUI dispatch and release outside the pad");
        GD.Print("BBT_SMOKE practice pre-GUI touch, reused finger, release outside and cancellation passed");
        Press("TestLayout");
        await Frames(2);
        GD.Print($"BBT_SMOKE practice reset: {origin} -> {heart.Position}, size={heart.Size}");
        // Control offsets can round by a few ULPs when a real viewport is resized.
        Check(heart.Position.DistanceTo(origin) < 0.001f, $"practice did not reset {origin} -> {heart.Position}");
        Press("AddMacro");
        await Frames(3);
        await Shot("macro");
        Press("CancelMacro");
        await Frames(2);
        for (var i = 0; i < 8; i++)
        {
            Press("NextSoul");
            await Frames(2);
            // Each SOUL mode creates a new isolated practice session.
            var current = editor.FindChild("NDanmakuArena", true, false) as Control;
            Check(current?.GetNodeOrNull<Control>("Interior/Soul")?.IsVisibleInTree() == true,
                "switching layouts lost the SOUL");
            if (current!.FindChild("CyanPracticePearl", true, false) == null) continue;
            Press("TestLayout");
            await Frames(3);
            var field = current.GetNode<Control>("Interior/BulletField");
            // The thaw effect is a ColorRect attached to the same field.
            int Pearls() => field.GetChildren().Count(n => n.GetType() == typeof(Control));
            Check(Pearls() == 13, "practice has the full free-choice field");
            var stop = bounds.Position + bounds.Size * new Vector2(1 - 296f / 1920, 1 - 150f / 1080);
            TouchAt(9,stop,true);
            await Frames(4);
            TouchAt(9,stop,false);
            await Until(() => field.HasNode("CyanKnife"), "missing practice blade");
            // The watch assembles before movement unlocks. Wait until the
            // actual practice blade starts its reverse sweep from XII.
            await Until(() => editor.FindChild("CounterclockwiseBlade",true,false) is Node2D { Rotation: < -0.08f },
                "practice did not reach the watch countdown");
            await Frames(8);
            Check(!Frozen && !_tree.Paused && Cuts == null, "practice borrowed the combat timer");
            Check(editor.FindChild("CyanPendulum",true,false) is Node2D { Visible: true },
                "missing isolated pocket watch");
            TouchAt(9,stop,true);
            await Frames(5);
            await Shot("cyan-practice");
            TouchAt(9,stop,false);
            await Frames(7);
            Check(Pearls() == 13 && !Frozen && !_tree.Paused, "practice broke pearls before thaw");
            await Until(() => Pearls()==5, "practice failed to slice eight after thaw");
            Check(!current.HasNode("CyanTimeStopWave") && field.GetNodeOrNull<ColorRect>("CyanThawRim") is { Visible: true },
                "missing practice thaw");
            await Shot("cyan-thaw");
            Press("TestLayout");
            await Frames(3);
            Check(Pearls() == 13 && !field.HasNode("CyanKnife") && !field.HasNode("CyanThawRim") && !current.HasNode("CyanTimeStopWave")
                && editor.FindChild("CyanPendulum",true,false) == null,
                "practice did not clear active freeze");
            GD.Print("BBT_SMOKE Cyan practice stopped, cut eight and reset in isolation");
        }
        async Task EditAt(Vector2 point)
        {
            TouchAt(3, point, true);
            TouchAt(3, point, false);
            await Frames(3);
        }
        void NameKey(string text)
        {
            var input = (LineEdit)editor.FindChild("TouchName", true, false)!;
            input.Text = text;
            input.EmitSignal(LineEdit.SignalName.TextChanged, text);
        }
        await EditAt(jump);
        NameKey("Hop");
        await Shot("button-name");
        Press("ApplyButton");
        await Frames(3);
        await EditAt(jump);
        Press("ToMacro");
        await Frames(3);
        Press("AddStep");
        await Frames(3);
        Press("Choose_Dash");
        await Frames(3);
        NameKey("HopDash");
        await Shot("converted");
        Press("ApplyMacro");
        await Frames(3);
        await Shot("custom");
        await EditAt(jump);
        Press("ToSingle");
        await Frames(3);
        await Shot("restore-button");
        Press("CancelButton");
        await Frames(3);
        await EditAt(jump);
        Check(((LineEdit)editor.FindChild("TouchName", true, false)!).Text == "HopDash",
            "cancelling conversion changed the macro");
        Press("ToSingle");
        await Frames(3);
        Press("ApplyButton");
        await Frames(3);
        var dash = bounds.Position + bounds.Size * new Vector2(1 - 128f / 1920, 1 - 204f / 1080);
        await EditAt(dash);
        Press("ToMacro");
        await Frames(3);
        NameKey("Burst");
        Press("ApplyMacro");
        await Frames(3);
        Press("SaveLayouts");
        await Frames(3);
        Press("ExportTouchLog");
        var export = Directory.EnumerateFiles(ProjectSettings.GlobalizePath("user://"), "BBT_STR-touch-*.txt").Single();
        var exported = File.ReadAllText(export);
        Check(exported.Contains("practice/Blue input down id=8") && exported.Contains("input cancel id=8")
            && !exported.Contains("HopDash"), "export must include pad events without custom names");
        GD.Print("BBT_SMOKE touch log export passed");
        Press("Save");
        await Frames(3);
        settings = Poll("GetSettings");
        Check((string)ReadKin(settings, "RedSoulColor") == "25CEAF", "saved red SOUL color");
        Check(Keys(settings, "MoveUp").SequenceEqual(["Q", "Up", "K"]) && Keys(settings, "Dash").Contains("Alt"),
            "new virtual and physical bindings");
        Check(Keys(settings, "DebugHit").SequenceEqual(["U"]), "debug page lost key");
        var storedLayout = ((System.Collections.IList)ReadKin(Stored("Controls"), "TouchLayouts"))[0]!;
        var buttons = (System.Collections.IList)ReadKin(storedLayout, "Buttons");
        Check(buttons.Count == 3 && (string)ReadKin(buttons[0]!, "CustomLabel") == "Hop"
            && (string)ReadKin(buttons[0]!, "Name") == ""
            && ((System.Collections.IList)ReadKin(buttons[0]!, "Steps")).Count == 1
            && (string)ReadKin(buttons[2]!, "Name") == "Burst", "rename or in-place conversion lost on save");
        GD.Print("BBT_SMOKE renamed touch key, macro conversion, revert and cancellation passed");
        var actions = customKeys.Append(("shoot", Key.Z, "IsShootHeld")).ToArray();
        foreach (var (_, code, expected) in actions)
        {
            using var ev = new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = true };
            Input.ParseInputEvent(ev);
            await Frames(2);
            foreach (var (_, _, method) in actions)
                Check((bool)Poll(method) == (expected == method), $"unexpected {method} for {code}");
            ev.Pressed = false;
            Input.ParseInputEvent(ev);
            await Frames(2);
            Check(!(bool)Poll(expected), "key release " + expected);
        }
        await CheckYellowShots(Key.Z, fire: true, charge: false);
        await CheckYellowShots(Key.Y, fire: false, charge: true);
        Check((float)Poll("GetMultiplayerSoulAlpha") == 0.4f
            && ReadKin(settings, "TouchControls").ToString() == "On"
            && ((System.Collections.IList)ReadKin(settings, "TouchLayouts")).Count == 8, "lost mode, opacity or layouts");
        Press("BBT_STR_Controls");
        await Frames(2);
        // Escape targets the open keyboard. Focus loss can close it between frames.
        Press("Key_moveUp_0");
        Check(opener.FindChild("DanmakuBindingKeyboard", true, false) != null, "keyboard did not open");
        Send(Key.Escape, true);
        Send(Key.Escape, false);
        await Frames(2);
        Check(opener.FindChild("DanmakuBindingKeyboard", true, false) == null, "escape left keyboard open");
        Press("Key_moveUp_2");
        Press("BindDelete");
        await Frames(2);
        Check(opener.FindChild("Key_moveUp_2", true, false) == null, "binding deletion did not update the row");
        Press("Reset");
        Check(Preview() == originalHeart, "full reset should restore the original heart");
        Check(opener.FindChild("Key_toggleSouls_0", true, false) is Button { Text: "H" } &&
            opener.FindChild("Key_slowMove_0", true, false) is Button { Text: "X" } &&
            opener.FindChild("Key_yellowCharge_0", true, false) is Button { Text: "Z" }, "reset new controls");
        Press("Cancel");
        await Frames(2);
        Check((string)ReadKin(Poll("GetSettings"), "RedSoulColor") == "25CEAF", "cancel overwrote saved color");
        Check(Keys(Poll("GetSettings"), "MoveUp").SequenceEqual(["Q", "Up", "K"]),
            "cancel overwrote saved controls");
        menu.SubmenuStack.Pop();
        await Frames(35);
        GD.Print("BBT_SMOKE independent settings, keyboard, layouts, legacy import and profile isolation passed");
    }

    // Use the presentation path so real projectiles and charge timing run without starting a fight.
    private static async Task CheckYellowShots(Key key, bool fire, bool charge)
    {
        var host = new Control { Visible = false };
        _tree.Root.AddChild(host);
        var soul = ModType("DanmakuSoul").GetMethod("Create", Static)!.Invoke(null, null)!;
        host.AddChild((Control)ReadKin(soul, "Node"));
        var yellow = ModType("DanmakuYellowSoulGameplay");
        var tick = yellow.GetMethod("Tick", Static)!;
        var field = ModType("DanmakuYellowShotField");
        using var ev = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true };
        try
        {
            field.GetMethod("SetExternalParent", Static)!.Invoke(null, [host]);
            yellow.GetMethod("BeginPresentation", Static)!.Invoke(null, [Vector2.Right]);
            Input.ParseInputEvent(ev);
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            for (var i = 0; i < 65; i++)
                tick.Invoke(null, [soul, 1d / 60]);
            Check((host.FindChild("YellowShot", true, false) != null) == fire, $"normal shot on {key}");
            Check((float)yellow.GetProperty("Charge01", Static)!.GetValue(null)! == (charge ? 1f : 0f),
                $"charge on {key}");
            ev.Pressed = false;
            Input.ParseInputEvent(ev);
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            tick.Invoke(null, [soul, 1d / 60]);
            Check((host.FindChild("YellowBigShot", true, false) != null) == charge, $"big shot on releasing {key}");
            GD.Print($"BBT_SMOKE yellow {key} fire={fire} charge={charge} passed");
        }
        finally
        {
            if (ev.Pressed)
            {
                ev.Pressed = false;
                Input.ParseInputEvent(ev);
            }
            yellow.GetMethod("EndPresentation", Static)!.Invoke(null, null);
            host.QueueFree();
        }
    }

    private static async Task CheckPausedControls()
    {
        Invoke(NRun.Instance!.GlobalUi.TopBar.Pause, "OnRelease");
        if (NCapstoneContainer.Instance?.CurrentCapstoneScreen is not NCapstoneSubmenuStack stack ||
            stack.Stack.Peek() is not NPauseMenu menu)
            throw new InvalidOperationException("Cannot open pause settings");
        Invoke(menu, "OnSettingsButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Settings"));
        await Until(() => stack.Stack.Peek() is NSettingsScreen, "paused settings absent");
        var screen = stack.Stack.Peek()!;
        var opener = (Button)screen.FindChild("BBT_STR_Controls", true, false)!;
        await Until(opener.IsVisibleInTree, "paused controls opener invisible");
        opener.EmitSignal(BaseButton.SignalName.Pressed);
        await Until(() => opener.FindChild("Key_moveUp_0", true, false) is Button { Text: "Q" }, "lost key in pause");
        await CheckCorners(opener.FindChild("Opacity", true, false).GetParent<Control>());
        ((Button)opener.FindChild("Cancel", true, false)!).EmitSignal(BaseButton.SignalName.Pressed);
        stack.Stack.Pop();
        await Until(() => stack.Stack.Peek() == menu, "return to pause");
        Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
        GD.Print("BBT_SMOKE paused settings passed");
    }
}
