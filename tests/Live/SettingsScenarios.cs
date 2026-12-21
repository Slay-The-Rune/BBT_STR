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
        await Shot("controls");
        Press("Add_moveUp");
        await Frames(3);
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
        Press("SaveLayouts");
        await Frames(3);
        Press("Save");
        await Frames(3);
        settings = Poll("GetSettings");
        Check(Keys(settings, "MoveUp").SequenceEqual(["Q", "Up", "K"]) && Keys(settings, "Dash").Contains("Alt"),
            "new virtual and physical bindings");
        Check((float)Poll("GetMultiplayerSoulAlpha") == 0.4f
            && ReadKin(settings, "TouchControls").ToString() == "On"
            && ((System.Collections.IList)ReadKin(settings, "TouchLayouts")).Count == 8, "lost mode, opacity or layouts");
        Press("BBT_STR_Controls");
        await Frames(2);
        Press("Key_moveUp_0");
        await Frames(2);
        Send(Key.Escape, true);
        Send(Key.Escape, false);
        await Frames(2);
        Check(opener.FindChild("DanmakuBindingKeyboard", true, false) == null, "escape left keyboard open");
        Press("Key_moveUp_2");
        await Frames(2);
        Press("BindDelete");
        await Frames(2);
        Check(opener.FindChild("Key_moveUp_2", true, false) == null, "binding deletion did not update the row");
        Press("Reset");
        Press("Cancel");
        await Frames(2);
        Check(Keys(Poll("GetSettings"), "MoveUp").SequenceEqual(["Q", "Up", "K"]),
            "cancel overwrote saved controls");
        menu.SubmenuStack.Pop();
        await Frames(35);
        GD.Print("BBT_SMOKE independent settings, keyboard, layouts, legacy import and profile isolation passed");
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
        ((Button)opener.FindChild("Cancel", true, false)!).EmitSignal(BaseButton.SignalName.Pressed);
        stack.Stack.Pop();
        await Until(() => stack.Stack.Peek() == menu, "return to pause");
        Invoke(menu, "OnBackOrResumeButtonPressed", menu.GetNode<NPauseMenuButton>("%ButtonContainer/Resume"));
        GD.Print("BBT_SMOKE paused settings passed");
    }
}
