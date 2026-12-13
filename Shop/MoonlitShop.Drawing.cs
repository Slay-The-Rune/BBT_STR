using Godot;
using MegaCrit.Sts2.Core.Entities.Merchant;

namespace BBT_STR.Shop;

internal sealed partial class MoonlitShop
{
    private static readonly Color Gold = new("ffe65c");
    private static readonly Color Mint = new("73f6dc");
    private static readonly Color Violet = new("c7abff");
    private static readonly Color Muted = new("877a9f");
    private static readonly Color Ink = new("090511");
    private static readonly Color Highlight = new("30184d");
    private static readonly Color Rose = new("ff8195");
    private static readonly Color White = new("fff8ed");
    private static readonly string[] TabLines = ["cardsLine", "colorlessLine", "removeLine", "relicsLine", "potionsLine"];
    private static readonly Rect2[] TabRects = Enumerable.Range(0, 5).Select(i => new Rect2(72, 24 + 68 * i, 366, 68)).ToArray();
    private static readonly Rect2 BackRect = new(52, 400, 406, 88);
    private static readonly Vector2 MenuSize = new(1920, 512);

    private Rect2 ItemRect(int i)
    {
        float height = 340f / Math.Max(5, _offers.Length);
        return new(492, 24 + height * i, 672, height);
    }

    private void Layout()
    {
        var size = _root.Size;
        float scale = Math.Min(size.X / MenuSize.X, size.Y / 1080);
        _menu.Size = MenuSize;
        _menu.Scale = Vector2.One * scale;
        _menu.Position = new Vector2((size.X - MenuSize.X * scale) / 2, size.Y - MenuSize.Y * scale).Round();
        _root.QueueRedraw();
    }

    private void DrawBackdrop()
    {
        _root.DrawRect(new Rect2(Vector2.Zero, _root.Size), Ink);
        float height = _menu.Position.Y + 20 * _menu.Scale.Y;
        float width = Math.Min(_root.Size.X, height * 3.4f);
        float h = Math.Min(height / 0.91f, width / 3);
        _root.DrawTextureRect(_background, new Rect2((_root.Size.X - width) / 2, height - h * 0.91f, width, h), false);
    }

    private void DrawMenu()
    {
        _menu.DrawRect(new Rect2(0, 20, 1920, 492), Ink);
        Frame(new(52, 4, 406, 380));
        Frame(new(472, 4, 712, 380));
        Frame(new(1198, 4, 670, 380));
        Frame(BackRect);
        Frame(new(472, 400, 1396, 88));
        for (int i = 0; i < _tabs.Length; i++)
        {
            Rect2 rect = TabRects[i];
            bool selected = i == _tab;
            int count = _shelves[i].Count(e => e.IsStocked);
            Color color = selected ? Gold : i == _hoverTab ? Mint : count == 0 ? Muted : White;
            if (selected || i == _hoverTab)
                _menu.DrawRect(rect.Grow(-2), selected ? Highlight : new Color("172339"));
            if (selected)
                Pixels(Arrow, rect.Position + new Vector2(12, 20), 4, Gold);
            Pixels(Icons[i], rect.Position + new Vector2(50, 16), 3, color);
            Print(_tabs[i], rect.Position + new Vector2(108, 34), 194, 36, color);
            Print(count.ToString(), rect.Position + new Vector2(310, 34), 32, 32, selected ? Gold : Muted, HorizontalAlignment.Right);
        }

        for (int i = 0; i < _offers.Length; i++)
            DrawItem(i);
        if (_offers.Length == 0)
            Print(Text("sold"), new(492, 194), 672, 36, Muted, HorizontalAlignment.Center);
        if (_preview >= 0)
            DrawDetails(_offers[_preview]);
        else
            Print(Text("empty"), new(1236, 194), 592, 32, Violet, HorizontalAlignment.Center);

        var backColor = _hoverBack ? Gold : White;
        Pixels(Return, new(142, 426), 3, backColor);
        Print(Text("back"), new(208, 444), 202, 36, backColor);
        Pixels(Spark, new(513, 426), 4, Gold);
        _menu.DrawRect(new(1596, 422, 4, 44), Highlight);
        Pixels(Coin, new(1630, 426), 3, Gold);
        Print($"{_inventory.Player.Gold} G", new(1680, 444), 148, 36, Gold, HorizontalAlignment.Right);
    }

    private void DrawItem(int index)
    {
        var item = _offers[index];
        var rect = ItemRect(index);
        float y = rect.GetCenter().Y;
        bool selected = _preview == index;
        if (selected)
        {
            _menu.DrawRect(rect.Grow(-2), Highlight);
            _menu.DrawRect(new(rect.Position.X + 2, rect.Position.Y + 2, 6, rect.Size.Y - 4), Gold);
        }
        if (!item.Entry.IsStocked)
        {
            Print("—", new(536, y), 68, 32, Muted);
            Print(Text("sold"), new(624, y), 300, 32, Muted);
            return;
        }

        DrawIcon(item, new Rect2(516, y - 26, 88, 52));
        Print(item.Title, new(624, y), item.OnSale ? 292 : 366, 34, selected ? Gold : White);
        if (item.OnSale)
        {
            _menu.DrawRect(new(930, y - 20, 84, 40), Mint);
            Print(Text("sale"), new(934, y), 76, 26, Ink, HorizontalAlignment.Center);
        }
        var priceColor = item.Price > _inventory.Player.Gold ? Rose : item.OnSale ? Mint : Gold;
        Print($"{item.Price} G", new(1024, y), 116, 34, priceColor, HorizontalAlignment.Right);
    }

    private void DrawDetails(ShopOffer item)
    {
        DrawIcon(item, new(1236, 34, 128, 84));
        Print(item.Title, new(1392, 52), 436, 38, Gold);
        Print(item.Subtitle, new(1392, 98), 436, 26, Mint);
        _menu.DrawRect(new(1236, 304, 592, 4), Highlight);
        var action = item.Entry is MerchantCardRemovalEntry ? "choose" : "buy";
        Print(Text(action), new(1236, 338), 280, 28, Violet);
        if (item.CanInspect)
            Print(Text("inspect"), new(1536, 338), 292, 28, Violet, HorizontalAlignment.Right);
    }

    private void DrawIcon(ShopOffer item, Rect2 rect)
    {
        if (item.Icon is not { } texture)
        {
            int unit = (int)(rect.Size.Y / 12);
            Pixels(Icons[2], rect.GetCenter() - Vector2.One * 6 * unit, unit, Rose);
            return;
        }
        var size = texture.GetSize();
        size *= Math.Min(rect.Size.X / size.X, rect.Size.Y / size.Y);
        _menu.DrawTextureRect(texture, new((rect.GetCenter() - size / 2).Round(), size.Round()), false);
    }

    private void Print(string value, Vector2 centerLeft, float width, int size, Color color,
        HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var length = _font.GetStringSize(value, fontSize: size).X;
        if (length > width)
            size = Math.Max(16, Mathf.FloorToInt(size * width / length));
        centerLeft.Y += (_font.GetAscent(size) - _font.GetDescent(size)) / 2;
        _menu.DrawString(_font, centerLeft.Round(), value, align, width, size, color);
    }

    private void Frame(Rect2 rect)
    {
        _menu.DrawRect(rect, new Color("673db0"));
        _menu.DrawRect(rect.Grow(-4), Violet);
        _menu.DrawRect(rect.Grow(-8), Ink);
        foreach (var x in new[] { rect.Position.X, rect.End.X - 16 })
        foreach (var y in new[] { rect.Position.Y, rect.End.Y - 16 })
            _menu.DrawRect(new(x, y, 16, 16), White);
    }

    private void Pixels(int[] rows, Vector2 pos, int unit, Color color)
    {
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < 12; x++)
            if ((rows[y] & (1 << (11 - x))) != 0)
                _menu.DrawRect(new(pos.X + x * unit, pos.Y + y * unit, unit, unit), color);
    }

    private static readonly int[] Arrow = [0x800, 0xc00, 0xe00, 0xf80, 0xe00, 0xc00, 0x800];
    private static readonly int[] Return = [0, 0x080, 0x180, 0x380, 0x7fc, 0xffe, 0x7ff, 0x383, 0x183, 0x086, 0x00c];
    private static readonly int[] Spark = [0x080, 0x080, 0x1c0, 0x3e0, 0xff8, 0x3e0, 0x1c0, 0x080, 0x080];
    private static readonly int[] Coin = [0x0f0, 0x3fc, 0x706, 0x663, 0xc63, 0xc63, 0xc63, 0xc63, 0x666, 0x70e, 0x3fc, 0x0f0];
    private static readonly int[][] Icons =
    [
        [0x7f8, 0x408, 0x42a, 0x47a, 0x4ea, 0x5ca, 0x58a, 0x40a, 0x7fa, 0x002, 0x1fe, 0],
        [0x3fc, 0x204, 0x204, 0x264, 0x2f4, 0x2f4, 0x264, 0x204, 0x204, 0x3fc, 0, 0],
        [0x7fe, 0x402, 0x50a, 0x492, 0x462, 0x462, 0x492, 0x50a, 0x402, 0x402, 0x7fe, 0],
        [0, 0x3fc, 0x666, 0xc63, 0xfff, 0x666, 0x666, 0x36c, 0x198, 0x0f0, 0x060, 0],
        [0x0f0, 0x0f0, 0x090, 0x090, 0x198, 0x30c, 0x606, 0x7fe, 0x77e, 0x3fc, 0x1f8, 0]
    ];
}
