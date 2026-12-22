using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

namespace BBT_STR.Achievements;

internal static class StrAchievementGallery
{
    private const string OverlayName = "BBT_STR_Gallery";

    private static readonly Action CloseAction = Close;

    private static Control? _overlay;

    private static NMainMenu? _menu;

    private static Action? _refresh;

    private static Action? _restoreHost;

    private static bool _opened;

    private static bool _hotkeysBound;

    internal static bool IsOpen => _opened;

    internal static void Open(NMainMenu menu)
    {
        OpenOn(menu, RestoreMainMenuChrome, hideMainMenuChrome: true);
    }

    internal static void OpenFromPause(NPauseMenu pause)
    {
        if (_opened) return;
        var panel = pause.GetNodeOrNull<Control>("PanelContainer");
        var pauseBack = pause.GetNodeOrNull<NBackButton>("%BackButton");
        if (panel != null)
            panel.Visible = false;
        TryDisableBack(pauseBack);

        OpenOn(pause, () =>
        {
            if (panel != null && GodotObject.IsInstanceValid(panel))
                panel.Visible = true;

            if (pause.Visible)
                TryEnableBack(pauseBack);
        }, hideMainMenuChrome: false);
    }

    private static void OpenOn(Control host, Action restoreHost, bool hideMainMenuChrome)
    {
        if (_opened)
            return;

        _menu = host as NMainMenu;
        _restoreHost = restoreHost;
        _opened = true;
        if (hideMainMenuChrome)
            SetMenuChromeVisible(false);

        try
        {
            var overlay = Build();
            _overlay = overlay;
            overlay.TreeExiting += () =>
            {
                if (ReferenceEquals(_overlay, overlay)) Disconnect();
            };
            host.AddChildSafely(overlay);
            overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            BindCloseHotkeys();
            StrAchievementService.Changed += Refresh;
        }
        catch (Exception ex)
        {
            Close();
            MainFile.Logger.Warn($"BBT_STR achievements: gallery could not open ({ex.Message})");
        }
    }

    private static void Disconnect()
    {
        StrAchievementService.Changed -= Refresh;
        UnbindCloseHotkeys();
        _refresh = null;
        _overlay = null;
        _opened = false;
        _menu = null;
        _restoreHost = null;
    }

    internal static void Close()
    {
        if (!_opened) return;
        var restore = _restoreHost;
        var overlay = _overlay;
        Disconnect();
        if (GodotObject.IsInstanceValid(overlay))
        {
            overlay!.Hide();
            overlay.QueueFree();
        }
        restore?.Invoke();
    }

    private static void RestoreMainMenuChrome()
    {
        var menu = NGame.Instance?.MainMenu;
        if (menu == null || !GodotObject.IsInstanceValid(menu))
            return;

        var submenusOpen = false;
        try
        {
            submenusOpen = menu.SubmenuStack.SubmenusOpen;
        }
        catch
        {
            // ignore
        }

        if (!submenusOpen)
        {
            _menu = menu;
            SetMenuChromeVisible(true);
            _menu = null;
        }
    }

    private static void Refresh() => _refresh?.Invoke();

    private static void TryDisableBack(NBackButton? button)
    {
        if (button == null || !GodotObject.IsInstanceValid(button))
            return;

        try
        {
            button.Disable();
        }
        catch
        {
            // pause menu may already be tearing down
        }
    }

    private static void TryEnableBack(NBackButton? button)
    {
        if (button == null || !GodotObject.IsInstanceValid(button))
            return;

        try
        {
            button.MoveToHidePosition();
            button.Enable();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR achievements: pause back restore failed ({ex.Message})");
        }
    }

    private static void SetMenuChromeVisible(bool visible)
    {
        if (_menu == null || !GodotObject.IsInstanceValid(_menu))
            return;

        var buttons = _menu.GetNodeOrNull<Control>("MainMenuTextButtons");
        if (buttons != null)
            buttons.Visible = visible;

        var blur = _menu.GetNodeOrNull<Control>("BlurBackstop");
        if (blur != null)
            blur.Visible = !visible;

        var patch = _menu.GetNodeOrNull<Control>("%PatchNotesButton");
        if (patch != null)
            patch.Visible = visible;

        var profile = _menu.GetNodeOrNull<Control>("%ChangeProfileButton");
        if (profile != null)
            profile.Visible = visible;
    }

    private static Control Build()
    {
        const int columns = 2, rows = 4, gap = 16;
        const int stride = StrAchievementVisuals.RowHeight + gap;
        const int pageHeight = stride * rows;
        var root = new ColorRect
        {
            Name = OverlayName, Color = new Color("000000ed"),
            ProcessMode = Node.ProcessModeEnum.Always,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        var panel = StrControlsTheme.WindowPanel();
        root.AddChild(panel);
        root.Resized += () =>
        {
            if (panel.IsInsideTree()) StrControlsTheme.FitWindow(panel);
        };

        void Place(Control child, int x, int y, int w, int h)
        {
            child.Position = new Vector2(x, y);
            child.Size = new Vector2(w, h);
            panel.AddChild(child);
        }

        Place(StrAchievementVisuals.Caption(StrAchievementLoc.Text("GALLERY.title"), 40, 260), 50, 90, 260, 56);
        var status = StrAchievementVisuals.Caption("", 28, 622);
        status.HorizontalAlignment = HorizontalAlignment.Right;
        Place(status, 320, 90, 622, 56);
        var meter = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        var total = StrAchievementService.TotalCount;
        int unlocked = 0;
        meter.Draw += () => StrAchievementVisuals.DrawMeter(meter, unlocked, total);
        Place(meter, 970, 107, 494, 22);
        var pct = StrAchievementVisuals.Caption("", 32, 110);
        pct.HorizontalAlignment = HorizontalAlignment.Right;
        Place(pct, 1480, 90, 110, 56);

        var scroll = new ScrollContainer
        {
            Name = "Achievements", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        scroll.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        Place(scroll, 48, 164, 1544, pageHeight - gap);
        var bar = scroll.GetVScrollBar();
        var track = StrControlsTheme.Box(0);
        track.ContentMarginLeft = track.ContentMarginRight = 10;
        bar.AddThemeStyleboxOverride("scroll", track);
        bar.AddThemeStyleboxOverride("scroll_focus", track);
        foreach (var part in new[] { "grabber", "grabber_highlight", "grabber_pressed" })
        {
            var thumb = StrControlsTheme.Box(0, true);
            thumb.BorderColor = Colors.Black;
            thumb.BorderWidthLeft = 6;
            thumb.BorderWidthRight = 2;
            bar.AddThemeStyleboxOverride(part, thumb);
        }
        var grid = new GridContainer
        {
            Columns = columns, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        grid.AddThemeConstantOverride("h_separation", 20);
        grid.AddThemeConstantOverride("v_separation", gap);
        scroll.AddChild(grid);

        var prev = StrControlsTheme.Button("<", 36);
        var next = StrControlsTheme.Button(">", 36);
        var range = StrAchievementVisuals.Caption("", 28, 216);
        range.HorizontalAlignment = HorizontalAlignment.Center;
        Place(prev, 48, 844, 92, 66);
        Place(range, 144, 844, 216, 66);
        Place(next, 364, 844, 92, 66);
        var back = StrControlsTheme.Button(StrAchievementLoc.Text("GALLERY.back"), 32);
        back.Name = "BackButton";
        back.Pressed += Close;
        Place(back, 1392, 844, 200, 66);
        var last = Math.Max(0, ((total + columns - 1) / columns - rows) * stride);

        void Page(int direction)
        {
            scroll.ScrollVertical = Math.Clamp(scroll.ScrollVertical + direction * pageHeight, 0, last);
        }

        prev.Pressed += () => Page(-1);
        next.Pressed += () => Page(1);
        void UpdateRange()
        {
            var offset = Math.Clamp(scroll.ScrollVertical, 0, last);
            var first = Mathf.RoundToInt((float)offset / stride) * columns;
            range.Text = $"{Math.Min(first + 1, total):00} - {Math.Min(first + rows * columns, total):00} / {total:00}";
            var moveLeft = next.HasFocus() && offset == last;
            var moveRight = prev.HasFocus() && offset == 0;
            prev.Disabled = offset == 0;
            next.Disabled = offset == last;
            if (moveLeft && !prev.Disabled) prev.GrabFocus();
            if (moveRight && !next.Disabled) next.GrabFocus();
        }
        foreach (var button in new[] { prev, next })
        {
            var disabled = StrControlsTheme.Box(3);
            disabled.BorderColor = Colors.DimGray;
            button.AddThemeStyleboxOverride("disabled", disabled);
            button.AddThemeColorOverride("font_disabled_color", Colors.Gray);
        }
        bar.ValueChanged += _ => UpdateRange();
        root.Ready += () =>
        {
            StrControlsTheme.FitWindow(panel);
            back.GrabFocus();
        };

        // Preserve the scroll offset, focused button and corner motion on an unlock.
        void Populate()
        {
            unlocked = StrAchievementService.UnlockedCount;
            status.Text = StrAchievementLoc.Format(
                total > 0 && unlocked == total ? "GALLERY.progressAll" : "GALLERY.progress",
                ("Unlocked", unlocked.ToString()), ("Total", total.ToString()));
            pct.Text = $"{(total == 0 ? 0 : Mathf.RoundToInt(100f * unlocked / total))}%";
            meter.QueueRedraw();
            foreach (var old in grid.GetChildren())
            {
                grid.RemoveChild(old);
                old.QueueFree();
            }
            foreach (var def in Ordered()) grid.AddChild(StrAchievementVisuals.CreateHolder(def));
            UpdateRange();
        }
        Populate();
        // Multiple progress changes can be raised in one frame (e.g. unlocking
        // a whole set). Rebuild once and never touch a dismissed gallery.
        var queued = false;
        _refresh = () =>
        {
            if (queued) return;
            queued = true;
            Callable.From(() =>
            {
                queued = false;
                if (ReferenceEquals(_overlay, root) && root.IsInsideTree()) Populate();
            }).CallDeferred();
        };
        return root;
    }

    private static void BindCloseHotkeys()
    {
        var manager = NHotkeyManager.Instance;
        if (manager == null || _overlay is not { } owner || _hotkeysBound)
            return;

        manager.AddBlockingScreen(owner);
        manager.PushHotkeyReleasedBinding(MegaInput.cancel, owner, CloseAction);
        manager.PushHotkeyReleasedBinding(MegaInput.pauseAndBack, owner, CloseAction);
        manager.PushHotkeyReleasedBinding(MegaInput.back, owner, CloseAction);
        _hotkeysBound = true;
    }

    private static void UnbindCloseHotkeys()
    {
        if (!_hotkeysBound || _overlay is not { } owner)
            return;

        var manager = NHotkeyManager.Instance;
        manager?.RemoveHotkeyReleasedBinding(MegaInput.cancel, owner, CloseAction);
        manager?.RemoveHotkeyReleasedBinding(MegaInput.pauseAndBack, owner, CloseAction);
        manager?.RemoveHotkeyReleasedBinding(MegaInput.back, owner, CloseAction);
        manager?.RemoveBlockingScreen(owner);
        _hotkeysBound = false;
    }

    private static IEnumerable<StrAchievementDef> Ordered()
    {
        var unlocked = new List<StrAchievementDef>();
        var locked = new List<StrAchievementDef>();
        foreach (var def in StrAchievementCatalog.All)
        {
            if (StrAchievementService.IsUnlocked(def.Id))
                unlocked.Add(def);
            else
                locked.Add(def);
        }

        return unlocked.Concat(locked);
    }
}
