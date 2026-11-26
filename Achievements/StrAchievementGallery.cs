using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;

namespace BBT_STR.Achievements;

internal static class StrAchievementGallery
{
    private const string OverlayName = "BBT_STR_Gallery";

    private static readonly Action CloseAction = Close;

    private static Control? _overlay;

    private static Control? _host;

    private static NMainMenu? _menu;

    private static NBackButton? _backButton;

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

        StrAchievementLoc.EnsureLocaleHooked();
        _host = host;
        _menu = host as NMainMenu;
        _restoreHost = restoreHost;
        _opened = true;
        if (hideMainMenuChrome)
            SetMenuChromeVisible(false);

        _overlay = Build();
        host.AddChildSafely(_overlay);
        EnableBackButton();
        BindCloseHotkeys();
        StrAchievementService.Changed += Refresh;
    }

    internal static void Close()
    {
        if (!_opened)
            return;

        StrAchievementService.Changed -= Refresh;
        UnbindCloseHotkeys();
        DisableBackButton();
        _overlay?.QueueFree();
        _overlay = null;
        _backButton = null;
        _opened = false;
        _host = null;
        _menu = null;

        var restore = _restoreHost;
        _restoreHost = null;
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

    private static void Refresh()
    {
        if (_overlay == null || _host == null || !GodotObject.IsInstanceValid(_overlay) || !GodotObject.IsInstanceValid(_host))
            return;

        var parent = _overlay.GetParent() ?? _host;
        UnbindCloseHotkeys();
        DisableBackButton();
        _overlay.QueueFree();
        _overlay = Build();
        parent?.AddChildSafely(_overlay);
        EnableBackButton();
        BindCloseHotkeys();
    }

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
        var root = new Control
        {
            Name = OverlayName,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var dim = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0.55f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChildSafely(dim);

        var title = new Label
        {
            Text = StrAchievementLoc.Text("GALLERY.title"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector2(0, 48),
            Size = new Vector2(1920, 64),
        };
        title.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        title.OffsetTop = 48;
        title.OffsetBottom = 112;
        title.OffsetLeft = 0;
        title.OffsetRight = 0;
        StrAchievementVisuals.ApplyFont(title, FontType.Bold, 42);
        title.AddThemeColorOverride("font_color", StrAchievementVisuals.Gold);
        root.AddChildSafely(title);

        var progress = CreateOverallProgress();
        progress.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        progress.OffsetTop = 108;
        progress.OffsetBottom = 186;
        progress.OffsetLeft = 240;
        progress.OffsetRight = -240;
        root.AddChildSafely(progress);

        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        scroll.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.KeepSize, 0);
        scroll.OffsetTop = 200;
        scroll.OffsetBottom = -110;
        scroll.OffsetLeft = 240;
        scroll.OffsetRight = -240;
        root.AddChildSafely(scroll);

        var list = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        list.AddThemeConstantOverride("separation", 8);
        scroll.AddChildSafely(list);

        foreach (var def in Ordered())
            list.AddChildSafely(StrAchievementVisuals.CreateHolder(def));

        _backButton = TryCreateBackButton();
        if (_backButton != null)
        {
            _backButton.Name = "BackButton";
            root.AddChildSafely(_backButton);
            _backButton.Connect(
                NClickableControl.SignalName.Released,
                Callable.From<NButton>(_ => Close()));
        }

        return root;
    }

    private static Control CreateOverallProgress()
    {
        var unlocked = StrAchievementService.UnlockedCount;
        var total = StrAchievementService.TotalCount;
        var all = total > 0 && unlocked >= total;
        var ratio = total <= 0 ? 0f : Math.Clamp(unlocked / (float)total, 0f, 1f);
        var percent = Mathf.RoundToInt(ratio * 100f);

        var root = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        root.AddThemeConstantOverride("separation", 10);

        var line = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var status = new Label
        {
            Text = StrAchievementLoc.Format(
                all ? "GALLERY.progressAll" : "GALLERY.progress",
                ("Unlocked", unlocked.ToString()),
                ("Total", total.ToString())),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        StrAchievementVisuals.ApplyFont(status, FontType.Bold, 22);
        status.AddThemeColorOverride("font_color", all ? StrAchievementVisuals.Gold : StrAchievementVisuals.Cream);
        line.AddChildSafely(status);

        var pct = new Label
        {
            Text = $"({percent}%)",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        StrAchievementVisuals.ApplyFont(pct, FontType.Bold, 22);
        pct.AddThemeColorOverride("font_color", StrAchievementVisuals.SteamBar);
        line.AddChildSafely(pct);
        root.AddChildSafely(line);

        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = ratio,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 12),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = StrAchievementVisuals.SteamBarTrack });
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = StrAchievementVisuals.SteamBar });
        root.AddChildSafely(bar);
        return root;
    }

    private static NBackButton? TryCreateBackButton()
    {
        try
        {
            if (!ResourceLoader.Exists("res://scenes/ui/back_button.tscn"))
            {
                MainFile.Logger.Warn("BBT_STR achievements: back_button.tscn missing.");
                return null;
            }

            return SceneHelper.Instantiate<NBackButton>("ui/back_button");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR achievements: failed to create back button ({ex.Message})");
            return null;
        }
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

    private static void EnableBackButton()
    {
        if (_backButton == null || !GodotObject.IsInstanceValid(_backButton))
            return;

        try
        {
            _backButton.MoveToHidePosition();
            _backButton.Enable();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR achievements: back button enable failed ({ex.Message})");
        }
    }

    private static void DisableBackButton()
    {
        if (_backButton == null || !GodotObject.IsInstanceValid(_backButton))
            return;

        try
        {
            _backButton.Disable();
        }
        catch
        {
            // overlay already tearing down
        }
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
