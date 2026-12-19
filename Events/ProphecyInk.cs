using Godot;

namespace BBT_STR.Events;

// Small integer masks. Red separates the two currents, green marks facets struck by light.
// No pixels from a game screenshot or imported prophecy template are required.
internal sealed class ProphecyInk(int width, int height)
{
    private readonly byte[] _pixels = new byte[width * height * 4];
    private const int Glass = 185;
    private const int Light = 255;

    private void Dot(int x, int y, int value, int alpha = 255)
    {
        x += width / 2;
        y += height / 2;
        if ((uint)x >= width || (uint)y >= height)
            return;
        int offset = (x + y * width) * 4;
        _pixels[offset] = (byte)value;
        _pixels[offset + 1] = value == Light ? (byte)255 : (byte)0;
        _pixels[offset + 3] = value == 0 ? (byte)0 : (byte)alpha;
    }

    private void Line(int x, int y, int X, int Y, int value = Glass, int thickness = 1)
    {
        int n = Math.Max(1, Math.Max(Math.Abs(X - x), Math.Abs(Y - y)));
        for (int i = 0; i <= n; i++)
            for (int w = 0; w < thickness; w++)
                Dot(x + i * (X - x) / n, y + i * (Y - y) / n + w, value);
    }

    private void Oval(int x, int y, int rx, int ry, int value = Glass)
    {
        for (int j = -ry; j <= ry; j++)
        {
            var r = (int)(rx * Math.Sqrt(Math.Max(0, 1 - j * j / (double)(ry * ry))));
            for (int i = -r; i <= r; i++)
                Dot(x + i, y + j, value);
        }
    }

    private void Diamond(int x, int y, int rx, int ry, int value = Glass)
    {
        for (int j = -ry; j <= ry; j++)
        {
            int r = rx * (ry - Math.Abs(j)) / ry;
            for (int i = -r; i <= r; i++)
                Dot(x + i, y + j, value);
        }
    }

    private void Star(int x, int y, int size)
    {
        Diamond(x, y, Math.Max(1, size / 3), size, Light);
        Diamond(x, y, size * 2 / 3, Math.Max(1, size / 4), Light);
    }

    private void Arch(int w, int y, int top, int value)
    {
        for (int x = -w; x <= w; x++)
        {
            var t = Math.Abs(x) / (float)w;
            int h = top + (int)((y - top) * (1 - MathF.Sqrt(1 - t)));
            Line(x, h, x, y, value);
        }
    }

    private ImageTexture Texture()
    {
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, _pixels);
        return ImageTexture.CreateFromImage(image);
    }

    internal static ImageTexture Seal()
    {
        var ink = new ProphecyInk(344, 266);
        ink.DrawSeal();
        return ink.Texture();
    }

    internal static ImageTexture Crest()
    {
        var ink = new ProphecyInk(210, 44);
        ink.Diamond(0, 0, 29, 13);
        ink.Diamond(0, 0, 23, 11, 0);
        ink.Star(0, 0, 17);
        foreach (int d in new[] { -1, 1 })
        {
            ink.Star(d * 41, 0, 5);
            ink.Diamond(d * 75, 0, 25, 1);
            ink.Diamond(d * 64, 5, 11, 1);
            for (int i = 0; i < 3; i++)
                ink.Line(d * (15 + i * 7), -9 + 3 * i, d * (19 + i * 9), -15 + i * 4, Light, 2);
        }
        return ink.Texture();
    }

    internal static ImageTexture Halo()
    {
        var ink = new ProphecyInk(160, 132);
        ink.DrawHalo(79, 65);
        return ink.Texture();
    }

    private void DrawHalo(int rx, int ry)
    {
        for (int y = -ry; y <= ry; y++)
            for (int x = -rx; x <= rx; x++)
            {
                float falloff = 1 - x * x / (float)(rx * rx) - y * y / (float)(ry * ry);
                if (falloff > 0)
                    Dot(x, y, 35, (int)(115 * falloff * falloff));
            }
    }

    private void DrawSeal()
    {
        // A high, narrow doorway above a stair that gets wider towards the viewer.
        DrawHalo(166, 125);
        for (int i = 0; i < 5; i++)
        {
            int w = 86 - i * 8;
            Arch(w, 5, -109 + i * 9, i == 2 ? Light : Glass);
            Arch(w - (i == 2 ? 1 : 4), 6, -105 + i * 9, 0);
        }

        foreach (int side in new[] { -1, 1 })
        {
            int X(int x) => side * x;
            for (int j = 0; j < 4; j++)
            {
                // Broken ascending fins on either side of the arch.
                int start = 66 + j * 8;
                for (int i = 0; i < 44; i++)
                {
                    int y = 55 - 13 * j - (int)(i * (0.38f + j * 0.32f));
                    int h = 2 + (int)(10 * MathF.Sin(i / 44f * MathF.PI));
                    Line(X(start + i), y - h, X(start + i), y, Glass);
                }
                Line(X(start), 56 - 13 * j, X(start + 43), 39 - 27 * j, j == 3 ? Light : 0);
            }
            for (int i = 0; i < 3; i++)
            {
                int x = X(53 + i * 12);
                Line(x, 4, x, 60 - i * 4, Glass);
                Diamond(x, 68 - i * 4, 2, 6, i == 0 ? Light : Glass);
            }
            Line(X(6), -99, X(6), -69, 0);
            Line(X(14), -83, X(14), -57, 0);
            for (int i = 0; i < 5; i++)
            {
                int x = X(18 + i * 10);
                int y = -52 + i * i;
                Line(x, y, x + X(6 + i * 2), y - (15 - 2 * i), Glass, 3);
            }
            Star(X(106), -55, 11);
            Star(X(80), -78, 4);
            Star(X(126), 34, 4);
            Diamond(X(103), 59, 2, 5);
            Diamond(X(40), 68, 2, 4);
        }

        // Two pointed lids, a cut-out iris and a hanging drop of glass.
        for (int x = -81; x <= 81; x++)
        {
            float q = x / 81f;
            int top = -13 - (int)(35 * (1 - q * q));
            int bottom = -13 + (int)(27 * (1 - q * q));
            Line(x, top, x, bottom, 0);
            Line(x, top, x, top + 5, Glass);
            Line(x, bottom - 2, x, bottom, Glass);
            if (Math.Abs(x) < 53)
                Dot(x, top + 1, Light);
        }
        Oval(0, -17, 25, 25, Glass);
        Oval(0, -17, 21, 21, 0);
        Oval(0, -17, 18, 18, Glass);
        Diamond(0, -17, 9, 20, 0);
        Star(0, -17, 7);
        Star(0, -107, 17);
        Line(0, -90, 0, -64, Light);
        Diamond(0, 30, 6, 13, Light);
        Diamond(0, 30, 3, 8, 0);
        for (int i = 0; i < 8; i++)
        {
            int y = 50 + i * 6 + i * i / 3;
            int r = 5 + i * 2 + i * i / 2;
            Line(-r, y, r, y, i == 0 ? Light : Glass, 1 + i / 2);
            Line(-r + 1, y, -r + r / 2, y, Light);
        }
        for (int i = 1; i <= 52; i++)
        {
            int x = i * 83 % 313 - 156, y = i * i * 31 % 207 - 102;
            if (Math.Abs(x) + Math.Abs(y) > 141)
                Star(x, y, i % 4 + 1);
        }
    }

    // A distinct pictogram for each family. The exact party is written underneath it.
    internal static ImageTexture Sign(string id, bool elite)
    {
        var ink = new ProphecyInk(82, 58);
        ink.DrawSign(id, elite);
        return ink.Texture();
    }

    private void DrawSign(string id, bool elite)
    {
        bool Has(string part) => id.Contains(part, StringComparison.OrdinalIgnoreCase);
        if (Has("NIBBIT"))
        {
            Oval(0, 4, 18, 16);
            Oval(0, 10, 14, 9, 0);
            Diamond(0, 6, 3, 8, Light);
        }
        else if (Has("PHROG"))
        {
            Oval(0, 4, 22, 11);
            Line(-14, 6, 14, 6, 0, 3);
            Diamond(0, -6, 4, 10, 0);
            Line(0, -6, -5, -16, Light);
            Line(-5, -16, 0, -21, Light);
        }
        else if (Has("BYRD"))
        {
            Diamond(0, 2, 9, 21);
            Diamond(0, -7, 10, 6, 0);
            Diamond(0, -3, 4, 9, Light);
        }
        else if (Has("SLIME") || Has("SLUG") || Has("INK") || Has("MOG") || Has("FOG"))
            Oval(0, 4, 17, 16);

        foreach (int d in new[] { -1, 1 })
        {
            if (elite)
            {
                Line(d * 19, -7, d * 36, -22, Light, 2);
                Line(d * 24, -4, d * 36, -13, Glass, 2);
                Diamond(d * 34, 0, 2, 4, Light);
            }

            if (Has("NIBBIT"))
            {
                Diamond(d * 13, -9, 5, 12);
                Oval(d * 8, -2, 4, 4, 0);
                Star(d * 8, -2, 2);
                Diamond(d * 9, 6, 3, 7);
                Oval(d * 17, 17, 7, 3);
            }
            else if (Has("PHROG"))
            {
                Oval(d * 12, -6, 9, 9);
                Oval(d * 12, -6, 6, 6, 0);
                Diamond(d * 12, -6, 4, 2, Light);
                Line(d * 25, 4, d * 16, 18, Glass, 4);
                Line(d * 14, 19, d * 28, 19, Light, 2);
            }
            else if (Has("BYRD"))
            {
                for (int i = 0; i < 4; i++)
                {
                    int tip = 28 - i * 3;
                    Line(d * 8, i * 4 - 1, d * tip, 8 * i - 12, Glass, 4);
                    Line(d * tip, 8 * i - 12, d * (tip + 3), 8 * i - 18, Light, 2);
                }
                Line(d * 3, 11, d * 9, 22, Light, 2);
            }
            else if (Has("COLONY"))
            {
                for (int i = 0; i < 3; i++)
                {
                    int x = d * (8 + i * 7), y = i * 9 - 10;
                    Oval(x, y, 8, 8);
                    Diamond(x, y, 6, 4, 0);
                    Star(x, y, 3);
                    Line(x, y + 6, d * (i * 7 + 3), 21 - i, Glass, 2);
                }
            }
            else if (Has("RUBY") || Has("MERC") || Has("CULTIST") || Has("GARDENER"))
            {
                Diamond(d * 19, 8, 10, 14);
                Oval(d * 19, 4, 6, 4, 0);
                Diamond(d * 19, 4, 2, 2, Light);
                Diamond(0, 0, 15, 22);
                Diamond(0, -2, 10, 13, 0);
                Diamond(0, -2, 4, 7, Light);
            }
            else if (Has("CRAWL") || Has("SHRINK") || Has("FLY") || Has("TOAD"))
            {
                Oval(d * 16, -5, 13, 10);
                Oval(d * 14, 7, 10, 7);
                Oval(d * 18, -5, 8, 5, 0);
                Diamond(d * 18, -5, 3, 3, Light);
                Diamond(0, 1, 7, 21);
                Line(0, -8, d * 11, -18, Light, 2);
            }
            else if (Has("CUBEX") || Has("PUNCH") || Has("EFFIGY") || Has("JAX"))
            {
                Diamond(0, 3, 23, 21);
                Diamond(0, 3, 16, 15, 0);
                Diamond(d * 25, 9, 4, 10);
                Line(d * 8, -8, d * 14, -18, Light, 2);
                Star(0, 3, 9);
            }
            else if (Has("SLIME") || Has("SLUG") || Has("INK") || Has("MOG") || Has("FOG"))
            {
                Oval(d * 18, 11, 12, 9);
                Oval(d * 6, 2, 3, 5, 0);
                Star(d * 18, -11, 5);
                Oval(d * 6, 0, 1, 2, Light);
            }
            else if (Has("EEL") || Has("STRANGLER") || Has("VINE") || Has("RAT") || Has("SLUDGE"))
            {
                for (int i = 0; i < 32; i++)
                    Oval((int)(d * (16 + Math.Sin(i / 5f) * 8)), i - 11, i / 9 + 1, 2);
                Diamond(0, 0, 13, 18);
                Diamond(0, 0, 9, 13, 0);
                Star(0, 0, 6);
            }
            else
            {
                Oval(0, 4, 21, 16);
                Diamond(d * 15, -7, 6, 13);
                Oval(d * 8, 2, 5, 5, 0);
                Line(d * 12, -2, d * 5, 3, Light);
                Diamond(d * 6, 13, 2, 5, 0);
            }
        }
        if (elite)
            Star(0, -21, 6);
    }
}
