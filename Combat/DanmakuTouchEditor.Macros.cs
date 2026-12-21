using Godot;
using static BBT_STR.Combat.TouchPadView;

namespace BBT_STR.Combat;

internal sealed partial class DanmakuTouchEditor
{
    private void AddMacro()
    {
        if (Scheme.Buttons.Count >= TouchScheme.MaxButtons) { Warn("full"); return; }
        EditMacro(null);
    }

    private void EditMacro(TouchButton? original)
    {
        var actions = TouchScheme.Actions(Scheme.Mode);
        var draft = original != null ? TouchScheme.CopyButton(original, Scheme.Mode) :
            Scheme.Mode == TouchMode.Blue ? TouchButton.SuperDash() : new TouchButton
            {
                Name = Text("macro") + " " + (Scheme.Buttons.Count + 1),
                Steps = [new() { Action = actions[0] }, new() { Action = actions[1], DelayMs = 100 }],
            };
        if (original == null && !_pad.Layout.PlaceNew(draft)) { Warn("full"); return; }
        var steps = draft.Steps;
        const int perPage = 4;
        var page = 0;

        void Render()
        {
            var panel = Dialog(1660, 976, Text(Scheme.Mode.ToString()) + "   ·   " + Text("macro"));
            var name = new LineEdit
            {
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Text = draft.Name, MaxLength = TouchScheme.MaxName, PlaceholderText = Text("name"),
                Position = new Vector2(42, 108), Size = new Vector2(586, 84),
                Alignment = HorizontalAlignment.Center, ClearButtonEnabled = true,
            };
            name.AddThemeFontOverride("font", StrControlsTheme.Font);
            name.AddThemeFontSizeOverride("font_size", 36);
            name.AddThemeColorOverride("font_color", Colors.White);
            name.AddThemeStyleboxOverride("normal", StrControlsTheme.Box(3));
            name.TextChanged += text => draft.Name = text;
            panel.AddChild(name);
            ButtonAt(panel, "ABC", 642, 108, 142, 84, () => EditName(draft, Render), Emphasis.Accent);
            SizeControl(panel, draft, 992, 108, 620);
            Caption(panel, Text("action"), 104, 205, 284, 67, 29);
            Caption(panel, Text("delay"), 411, 205, 406, 67, 29);
            Caption(panel, Text("hold"), 833, 205, 406, 67, 29);
            Caption(panel, Text("order"), 1250, 205, 242, 67, 29);
            for (var row = 0; row < perPage && page * perPage + row < steps.Count; row++)
            {
                var i = page * perPage + row;
                var step = steps[i];
                var y = 280 + row * 106;
                Caption(panel, (i + 1).ToString(), 30, y, 70, 88, 30, "ffffff");
                ButtonAt(panel, Label(step.Action) + "  ›", 106, y, 284, 88,
                    () => PickAction(step.Action, a => { step.Action = a; Render(); }, Render), Emphasis.Accent);
                if (i == 0) Caption(panel, "0", 411, y, 406, 88, 32, "aaaaaa");
                else Timing(panel, 411, y, false, step.DelayMs, value => step.DelayMs = value, Render);
                Timing(panel, 833, y, true, step.HoldMs, value => step.HoldMs = value, Render);
                ButtonAt(panel, "↑", 1260, y, 104, 88, () => Swap(i, i - 1)).Disabled = i == 0;
                ButtonAt(panel, "↓", 1375, y, 104, 88, () => Swap(i, i + 1)).Disabled = i == steps.Count - 1;
                ButtonAt(panel, "×", 1514, y, 100, 88, () =>
                {
                    steps.RemoveAt(i);
                    steps[0].DelayMs = 0;
                    page = Math.Min(page, (steps.Count - 1) / perPage);
                    Render();
                }, Emphasis.Danger).Disabled = steps.Count == 1;
            }

            ButtonAt(panel, "+ " + Text("step"), 42, 715, 300, 85, () =>
                PickAction(TouchAction.None, a =>
                {
                    steps.Add(new TouchStep { Action = a, DelayMs = 100 });
                    page = (steps.Count - 1) / perPage;
                    Render();
                }, Render)).Disabled = steps.Count == TouchScheme.MaxSteps;
            Caption(panel, Text("timing"), 352, 716, 935, 82, 26, "ffffff");
            var last = (steps.Count - 1) / perPage;
            ButtonAt(panel, "‹", 1306, 715, 86, 85, () => { page--; Render(); }).Disabled = page == 0;
            Caption(panel, $"{page + 1}/{last + 1}", 1398, 715, 126, 85);
            ButtonAt(panel, "›", 1530, 715, 86, 85, () => { page++; Render(); }).Disabled = page == last;
            var error = Caption(panel, "", 38, 802, 1584, 45, 26, "ffb391");
            if (original != null)
                ButtonAt(panel, Text("remove"), 42, 852, 270, 86, () => Remove(original), Emphasis.Danger);
            ButtonAt(panel, Text("cancel"), 1042, 852, 270, 86, Dismiss).Name = "CancelMacro";
            ButtonAt(panel, Text("apply"), 1344, 852, 270, 86, () =>
            {
                draft.Name = TouchScheme.CleanName(name.Text);
                if (draft.Name.Length == 0) { error.Text = Text("name"); return; }
                Commit(original, draft, error);
            }, Emphasis.Confirm);
        }

        void Swap(int from, int to)
        {
            // Keep the timing slots in place; swap the actions and their hold durations.
            var a = steps[from];
            var b = steps[to];
            (a.Action, b.Action) = (b.Action, a.Action);
            (a.HoldMs, b.HoldMs) = (b.HoldMs, a.HoldMs);
            page = to / perPage;
            Render();
        }
        Render();
    }

    private void Timing(Panel panel, int x, int y, bool duration, int value, Action<int> set, Action render)
    {
        var number = ButtonAt(panel, value.ToString(), x + 101, y, 204, 88, () =>
            NumberPad(duration, value, set, render), Emphasis.Normal, 36);
        void Adjust(int by)
        {
            value = Math.Clamp(value + by, duration ? 10 : 0, TouchScheme.MaxDelay);
            set(value);
            number.Text = value.ToString();
        }
        ButtonAt(panel, "−", x, y, 90, 88, () => Adjust(-10));
        ButtonAt(panel, "+", x + 316, y, 90, 88, () => Adjust(10));
    }

    private void NumberPad(bool duration, int current, Action<int> set, Action render)
    {
        var min = duration ? 10 : 0;
        var panel = Dialog(834, 890, Text(duration ? "hold" : "delay") + $"   {min}–{TouchScheme.MaxDelay}");
        var display = Caption(panel, current.ToString(), 45, 102, 744, 104, 54, "ffffff");
        var clear = true;
        void Digit(int digit)
        {
            var next = (clear ? 0 : int.Parse(display.Text)) * 10 + digit;
            display.Text = Math.Min(TouchScheme.MaxDelay, next).ToString();
            clear = false;
        }
        for (var i = 0; i < 9; i++)
        {
            var digit = i + 1;
            ButtonAt(panel, digit.ToString(), 45 + i % 3 * 252, 222 + i / 3 * 124, 240, 110, () => Digit(digit));
        }
        ButtonAt(panel, "0", 45, 594, 492, 110, () => Digit(0));
        ButtonAt(panel, "←", 549, 594, 240, 110, () =>
        {
            clear = false;
            display.Text = (int.Parse(display.Text) / 10).ToString();
        }, Emphasis.Accent);
        ButtonAt(panel, Text("cancel"), 45, 744, 360, 104, render);
        ButtonAt(panel, Text("apply"), 429, 744, 360, 104,
            () => { set(Math.Max(min, int.Parse(display.Text))); render(); }, Emphasis.Confirm);
    }

    // Some Android ports don't expose an IME. Keep a compact name pad alongside normal text entry.
    private void EditName(TouchButton draft, Action render)
    {
        var panel = Dialog(1540, 838, Text("name"));
        var display = Caption(panel, draft.Name, 44, 100, 1452, 93, 44, "ffffff");
        var letters = new List<Button>();
        var caps = false;
        string[] rows = ["1234567890", "QWERTYUIOP", "ASDFGHJKL-", "ZXCVBNM_ ."];
        for (var row = 0; row < rows.Length; row++)
        for (var i = 0; i < rows[row].Length; i++)
        {
            var ch = rows[row][i];
            var b = ButtonAt(panel, ch == ' ' ? "␣" : char.ToLowerInvariant(ch).ToString(),
                36 + 148 * i, 212 + 110 * row, 136, 96, () =>
                {
                    if (display.Text.Length < TouchScheme.MaxName)
                        display.Text += caps ? ch : char.ToLowerInvariant(ch);
                });
            if (char.IsLetter(ch)) letters.Add(b);
        }
        ButtonAt(panel, "Aa", 36, 693, 196, 100, () =>
        {
            caps = !caps;
            foreach (var b in letters) b.Text = caps ? b.Text.ToUpperInvariant() : b.Text.ToLowerInvariant();
        }, Emphasis.Accent);
        ButtonAt(panel, "←", 245, 693, 190, 100, () =>
        {
            var text = display.Text;
            if (text.Length != 0) display.Text = text[..^(char.IsSurrogatePair(text, Math.Max(0, text.Length - 2)) ? 2 : 1)];
        });
        ButtonAt(panel, Text("clear"), 448, 693, 228, 100, () => display.Text = "", Emphasis.Danger);
        ButtonAt(panel, Text("cancel"), 944, 693, 268, 100, render);
        ButtonAt(panel, Text("apply"), 1224, 693, 280, 100, () =>
        {
            draft.Name = TouchScheme.CleanName(display.Text);
            render();
        }, Emphasis.Confirm);
    }
}
