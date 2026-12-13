using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Shop;

internal sealed partial class MoonlitShop
{
    internal const string NodeName = "MoonlitShop";
    private const string FontPath = "res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf";
    private const string BackgroundPath = "BBT_STR/images/ui/moonlit_shop.png";
    private readonly NMerchantInventory _screen;
    private readonly MerchantInventory _inventory;
    private readonly IReadOnlyList<MerchantEntry>[] _shelves;
    private readonly string[] _tabs = [Text("cards"), Text("colorless"), Text("remove"), Text("relics"), Text("potions")];
    private readonly Control _root = new() { Name = NodeName, MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Control _menu = new() { Name = "Counter", MouseFilter = Control.MouseFilterEnum.Stop };
    private readonly Label _speech = new()
    {
        Name = "Shopkeeper", Position = new(576, 408), Size = new(984, 72),
        VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore
    };
    private readonly MegaRichTextLabel _description = new()
    {
        Name = "Description", Position = new(1236, 136), Size = new(592, 162),
        BbcodeEnabled = true, ScrollActive = false, MinFontSize = 18, MaxFontSize = 32,
        MouseFilter = Control.MouseFilterEnum.Stop
    };
    private readonly Font _font;
    private readonly Texture2D _background;
    private ShopOffer[] _offers = [];
    private int _tab;
    private int _preview;
    private bool _busy;
    private Tween? _typing;
    private int _hoverTab = -1;
    private bool _hoverBack;
    private (MouseButton Button, int Tab, ShopOffer? Item, bool Back) _pressed;

    internal static string Text(string key) => MainFile.Localization.Get($"UI.shop.{key}", key);

    internal MoonlitShop(NMerchantInventory screen, MerchantInventory inventory)
    {
        _screen = screen;
        _inventory = inventory;
        _shelves = [inventory.CharacterCardEntries, inventory.ColorlessCardEntries,
            inventory.CardRemovalEntry == null ? [] : [inventory.CardRemovalEntry],
            inventory.RelicEntries, inventory.PotionEntries];
        _background = LoadBackground();
        var language = LocManager.Instance.Language;
        _font = (language is "zhs" or "eng" ? GD.Load<Font>(FontPath) : FontManager.GetSubstituteFont(language, FontType.Regular))
            ?? ThemeDB.FallbackFont;
        _description.AddThemeFontOverride("normal_font", _font);
        _description.AddThemeConstantOverride("line_separation", 8);
        _description.AddThemeConstantOverride("paragraph_separation", 8);
        _description.AddThemeColorOverride("default_color", Colors.White);
        _description.MouseEntered += ShowKeywords;
        _description.MouseExited += ClearKeywords;
        _speech.AddThemeFontOverride("font", _font);
        _speech.AddThemeColorOverride("font_color", White);
        _root.Draw += DrawBackdrop;
        _root.Resized += Layout;
        _menu.Draw += DrawMenu;
        _menu.GuiInput += OnInput;
        _menu.MouseExited += ResetPointer;
        _root.AddChild(_menu);
        _menu.AddChild(_description);
        _menu.AddChild(_speech);
        Refresh();
    }

    private static Texture2D LoadBackground()
    {
        using var stream = typeof(MoonlitShop).Assembly.GetManifestResourceStream(BackgroundPath)!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok)
            throw new InvalidDataException(BackgroundPath);
        return ImageTexture.CreateFromImage(image);
    }

    internal void Attach()
    {
        var slots = _screen.GetNode<Control>("%SlotsContainer");
        var dialogue = _screen.GetNode<CanvasItem>("%Dialogue");
        var back = _screen.GetNode<Control>("%BackButton");
        var blocker = _screen.GetNode<Control>("%InputBlocker");
        var backstop = _screen.GetNode<Control>("Backstop");
        // Keep native slots connected for purchase VFX, removal, and restocks. Keep the
        // original input blocker above us for automatic purchases (Lord's Parasol).
        _screen.AddChild(_root);
        // MegaRichTextLabel substitutes its own locale font when it enters the tree.
        _description.AddThemeFontOverride("normal_font", _font);
        _screen.MoveChild(_root, blocker.GetIndex());
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Layout();
        slots.Hide();
        dialogue.Hide();
        backstop.Hide();
        _screen.MerchantHand.GetParent<CanvasItem>().Hide();
        back.Modulate = Colors.Transparent; // Retain the game's own back hotkey.
        _screen.InventoryClosed += _root.Hide;
        _root.VisibilityChanged += OnVisibilityChanged;
        _inventory.Player.GoldChanged += _menu.QueueRedraw;
        foreach (var entry in _inventory.AllEntries)
        {
            entry.PurchaseFailed += Failed;
            entry.PurchaseCompleted += Purchased;
        }
        _root.TreeExiting += Detach;
        Say("welcome");
    }

    private void Detach()
    {
        _screen.InventoryClosed -= _root.Hide;
        _root.VisibilityChanged -= OnVisibilityChanged;
        _inventory.Player.GoldChanged -= _menu.QueueRedraw;
        foreach (var entry in _inventory.AllEntries)
        {
            entry.PurchaseFailed -= Failed;
            entry.PurchaseCompleted -= Purchased;
        }
    }

    private void OnVisibilityChanged()
    {
        ClearKeywords();
        ResetPointer();
        if (!_root.IsVisibleInTree()) return;
        Refresh();
        Say("welcome");
    }

    private void ResetPointer()
    {
        _pressed = default;
        _hoverTab = -1;
        _hoverBack = false;
        _menu.MouseDefaultCursorShape = Control.CursorShape.Arrow;
        _menu.QueueRedraw();
    }

    private void Refresh()
    {
        _offers = _shelves[_tab].Select(ShopOffer.Read).ToArray();
        Select(Array.FindIndex(_offers, offer => offer.Entry.IsStocked));
    }

    private void Select(int index)
    {
        ClearKeywords();
        _preview = index;
        _description.Text = index >= 0 ? _offers[index].Description : "";
        _menu.QueueRedraw();
    }

    private void ShowKeywords()
    {
        if (_preview < 0 || _busy || !ActiveScreenContext.Instance.IsCurrent(_screen)) return;
        IEnumerable<IHoverTip> tips = _offers[_preview].Entry switch
        {
            MerchantCardEntry { CreationResult.Card: var card } => card.HoverTips,
            MerchantRelicEntry { Model: { } relic } => relic.HoverTipsExcludingRelic,
            MerchantPotionEntry { Model: { } potion } => potion.ExtraHoverTips,
            _ => []
        };
        var keywords = tips.ToArray();
        if (keywords.Length > 0)
        {
            // Put keyword tips on the shelves above the counter, clear of the price list.
            var anchor = _menu.GetGlobalTransformWithCanvas() * new Vector2(1440, -364);
            NHoverTipSet.CreateAndShow(_description, keywords)?.SetAlignmentBelow(anchor);
        }
    }

    private void ClearKeywords() => NHoverTipSet.Remove(_description);

    private void OnInput(InputEvent input)
    {
        if (_busy || !_screen.IsOpen || !ActiveScreenContext.Instance.IsCurrent(_screen)
            || input is not InputEventMouse mouse)
            return;

        var pos = mouse.Position;
        int tab = HitTestTab(pos);
        bool back = BackRect.HasPoint(pos);
        int row = -1;
        for (int i = 0; i < _offers.Length; i++)
        {
            if (ItemRect(i).HasPoint(pos) && _offers[i].Entry.IsStocked)
            {
                row = i;
                break;
            }
        }
        var item = row < 0 ? null : _offers[row];
        _menu.MouseDefaultCursorShape = back || tab >= 0 || item != null
            ? Control.CursorShape.PointingHand : Control.CursorShape.Arrow;
        if (row >= 0 && row != _preview) Select(row);
        if (tab != _hoverTab || back != _hoverBack)
        {
            _hoverTab = tab;
            _hoverBack = back;
            _menu.QueueRedraw();
        }
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click)
            return;

        var target = (click.ButtonIndex, tab, item, back);
        if (click.Pressed)
        {
            _pressed = target;
            return;
        }
        // Dragging off a row or changing stock between press and release cancels the click.
        bool matched = _pressed == target;
        _pressed = default;
        if (!matched) return;
        if (click.ButtonIndex == MouseButton.Right)
        {
            item?.Inspect();
        }
        else if (back)
        {
            SfxCmd.Play("event:/sfx/ui/clicks/ui_back");
            _screen.Close();
        }
        else if (tab >= 0)
        {
            SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
            _tab = tab;
            Refresh();
            Say(TabLines[tab]);
        }
        else if (item != null)
            TaskHelper.RunSafely(Purchase(item.Entry));
    }

    private static int HitTestTab(Vector2 pos)
    {
        for (int i = 0; i < TabRects.Length; i++)
            if (TabRects[i].HasPoint(pos)) return i;
        return -1;
    }

    private async Task Purchase(MerchantEntry entry)
    {
        _busy = true;
        try
        {
            await RunManager.Instance.MerchantSynchronizer.PurchaseLocalEntry(entry);
        }
        finally
        {
            _busy = false;
        }
    }

    private void Purchased(PurchaseStatus status, MerchantEntry entry)
    {
        Refresh();
        Say(entry is MerchantCardRemovalEntry ? "removed" : "thanks");
    }

    private void Failed(PurchaseStatus status) => Say(status switch
    {
        PurchaseStatus.FailureGold => "poor",
        PurchaseStatus.FailureSpace => "full",
        PurchaseStatus.FailureOutOfStock => "sold",
        _ => "forbidden"
    });

    private void Say(string key)
    {
        _typing?.Kill();
        _speech.Text = Text(key);
        var length = _font.GetStringSize(_speech.Text, fontSize: 32).X;
        _speech.AddThemeFontSizeOverride("font_size", length > 984 ? Mathf.FloorToInt(32 * 984 / length) : 32);
        _typing = _speech.CreateTween();
        _typing.TweenProperty(_speech, "visible_ratio", 1f, Math.Min(0.58, _speech.Text.Length * 0.025)).From(0f);
    }
}
