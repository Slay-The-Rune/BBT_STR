using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Color PageBlack = new("05050d"), PageGold = new("efd16a"),
        PageMint = new("42ed9d"), PagePearl = new("fff6cf"), PageBrass = new("db9233"),
        Parchment = new("e1cfa6"), Bleed = new("de469a"), Turquoise = new("70c2cb");
    private static readonly Color[] EchoPaint = [
        new("ff142e"),new("39e890"),new("f8ce32"),new("37a6ff"),new("9844fa"),new("ef6511")
    ];
    private static readonly Color[] WashPaint = [
        new("df071c"),new("0bc09d"),new("ed850e"),new("244df8"),new("c00ed1"),new("fb3e0c"),new("d7092c")
    ];
    private const string Passage = "此事已成。做出选择。此事已成。此事已成。此事已成。请再读一遍。你的名字你的名字你的名字。上一句是你写的。你正在读我。我正在读你。读我读我。";
    private const string Signs = "∴∑ΩΨז∞₀∮ΦΨΔπ∴∇×∅人你目眼口手名字知见闻此事已成。";
    private static readonly string Alphabet = new((Passage + Signs).Distinct().ToArray());
    private static readonly int You = Alphabet.IndexOf('你'), Eye = Alphabet.IndexOf('目');
    private Texture2D? _plates;
    private static readonly Vector2[][][] Strokes = [
        [[new(-9f,3f), new(-8.72f,2.53f), new(-8.38f,2.13f), new(-7.97f,1.78f), new(-7.5f,1.5f), new(-6.97f,1.28f), new(-6.38f,1.13f), new(-5.72f,1.03f), new(-5f,1f), new(-4f,-6f), new(-3.7f,-6.92f), new(-3.31f,-7.69f), new(-2.83f,-8.3f), new(-2.25f,-8.75f), new(-1.58f,-9.05f), new(-0.81f,-9.19f), new(0.05f,-9.17f), new(1f,-9f), new(4f,-8f), new(3f,-4f), new(0f,-4f), new(-1f,5f), new(-5f,8f), new(-8f,6f)],
         [new(2f,2f), new(4f,0f), new(9f,5f), new(8f,9f), new(3f,6f)]],
        [[new(9f,-8f), new(9f,-6f), new(8.73f,-5.3f), new(8.44f,-4.69f), new(8.11f,-4.17f), new(7.75f,-3.75f), new(7.36f,-3.42f), new(6.94f,-3.19f), new(6.48f,-3.05f), new(6f,-3f), new(3f,-2f), new(4f,1f), new(1f,1f), new(0.06f,0.72f), new(-0.75f,0.38f), new(-1.44f,-0.03f), new(-2f,-0.5f), new(-2.44f,-1.03f), new(-2.75f,-1.63f), new(-2.94f,-2.28f), new(-3f,-3f), new(-2.92f,-3.72f), new(-2.69f,-4.38f), new(-2.3f,-4.97f), new(-1.75f,-5.5f), new(-1.05f,-5.97f), new(-0.19f,-6.38f), new(0.83f,-6.72f), new(2f,-7f)],
         [new(-10f,6f), new(-9f,4f), new(-6f,2f), new(0f,4f), new(5f,3f), new(7f,5f), new(4f,8f), new(1f,9f), new(-4f,8f), new(-10f,8f)]],
        [[new(-8f,-8f), new(-7.19f,-5.52f), new(-6.25f,-3.56f), new(-5.19f,-2.14f), new(-4f,-1.25f), new(-2.69f,-0.89f), new(-1.25f,-1.06f), new(0.31f,-1.77f), new(2f,-3f), new(6f,-6f), new(6f,6f), new(1f,8f)],
         [new(-7f,5f), new(-6f,6f)]],
        [[new(-8f,-8f), new(7f,-8f), new(0f,-4f), new(4f,3f)],
         [new(-7f,0f), new(-6.67f,1.39f), new(-6.19f,2.56f), new(-5.55f,3.52f), new(-4.75f,4.25f), new(-3.8f,4.77f), new(-2.69f,5.06f), new(-1.42f,5.14f), new(0f,5f), new(0f,9f)]],
        [[new(-8f,-4f), new(-6f,-5.3f), new(-4f,-6.19f), new(-2f,-6.67f), new(0f,-6.75f), new(2f,-6.42f), new(4f,-5.69f), new(6f,-4.55f), new(8f,-3f), new(5f,0f)],
         [new(0f,-6f), new(-1.09f,-4.03f), new(-1.88f,-2.13f), new(-2.34f,-0.28f), new(-2.5f,1.5f), new(-2.34f,3.22f), new(-1.88f,4.88f), new(-1.09f,6.47f), new(0f,8f)]],
        [[new(2f,-9f), new(-0.52f,-7.91f), new(-2.56f,-6.63f), new(-4.14f,-5.16f), new(-5.25f,-3.5f), new(-5.89f,-1.66f), new(-6.06f,0.38f), new(-5.77f,2.59f), new(-5f,5f), new(0f,8f)],
         [new(-1f,-2f), new(6f,-2f), new(6f,4f)]],
        [[new(-6f,-8f), new(-6f,7f), new(1f,2f)],
         [new(4f,-8f), new(6f,-1f)],
         [new(4f,6f), new(4f,7f)]],
        [[new(-7f,7f), new(-4f,-5f), new(1f,-2f), new(6f,-7f), new(5f,5f), new(-1f,7f)]],
        [[new(-6f,-8f), new(-2.59f,-6.66f), new(-1.06f,-4.97f), new(-0.94f,-3.04f), new(-1.75f,-1f), new(-3.03f,1.04f), new(-4.31f,2.97f), new(-5.13f,4.66f), new(-5f,6f), new(7f,4f)],
         [new(4f,-4f), new(7f,-2f)]],
        [[new(0f,-8f), new(-7f,-1f), new(-2f,0f), new(4f,7f), new(6f,-3f), new(1f,1f)]],
    ];

    private static float Grain(int n)
    {
        double f = Math.Sin(n * 197.131 + 17.8) * 1527.39;
        return (float)(f - Math.Floor(f));
    }

    private static Rect2 Cell(int index) => new(index % 48 * 32, index / 48 * 32, 32, 32);
    private static Rect2 Block(int round) => new(round % 4 * 384, 256 + round / 4 * 384, 384, 384);

    private void Engrave()
    {
        // Render the text and all ten hand-drawn symbols once. No screen readback
        // or per-letter font shaping on the live page.
        var plate = new SubViewport
        {
            Name = "PalmLeafPlates", Size = new Vector2I(1536, 1024),
            TransparentBg = true, Disable3D = true, GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        _sky!.AddChild(plate);
        var pen = new Node2D();
        plate.AddChild(pen);
        pen.Draw += () => DrawPlate(pen);
        _plates = plate.GetTexture();
    }

    private static void DrawPlate(Node2D c)
    {
        var face = new SystemFont
        {
            FontNames = ["Microsoft YaHei", "Noto Sans CJK SC", "SimSun", "Noto Sans"],
            FontWeight = 700, Fallbacks = [Typeface.Value]
        };
        for (int i = 0; i < Alphabet.Length; i++)
        {
            var glyph = Alphabet[i].ToString();
            float w = face.GetStringSize(glyph, fontSize: 27).X;
            var at = Cell(i).GetCenter() + new Vector2(-w / 2, (face.GetAscent(27) - face.GetDescent(27)) * .5f + 1);
            c.DrawString(face, at.Round(), glyph, HorizontalAlignment.Left, -1, 27, Colors.White);
        }
        for (int i = 0; i < 11; i++)
        {
            int k = i == 10 ? 1 : i;
            c.DrawSetTransform(new Vector2(64 + i * 128, 144), 0, Vector2.One * (128f / 24));
            foreach (var path in Strokes[k])
            {
                if (k < 2) c.DrawColoredPolygon(path, Colors.White);
                else
                {
                    c.DrawPolyline(path, Colors.White, 3.72f, true);
                    foreach (var p in path) c.DrawCircle(p, 1.86f, Colors.White);
                }
            }
            if (i == 1) c.DrawCircle(new Vector2(-7,-1), 2.42f, Colors.White);
        }
        c.DrawSetTransform(Vector2.Zero);
        c.DrawCircle(new Vector2(1472,144), 61, Colors.White, true, -1, true);
        for (int g = 0; g < 7; g++) DrawImpression(c, g);
        c.DrawSetTransform(Vector2.Zero);
    }

    private void Symbol(Node2D c, int symbol, Vector2 p, float angle, float size, Color tone, bool reflect = false)
    {
        if (_plates == null || tone.A < .005f || size < .01f) return;
        float width = size * 1.2f;
        c.DrawSetTransform(p, angle, reflect ? new Vector2(-1,1) : Vector2.One);
        c.DrawTextureRectRegion(_plates, new Rect2(-width * .5f, -width * .5f, width, width),
            new Rect2(symbol * 128,80,128,128),tone);
        c.DrawSetTransform(Vector2.Zero);
    }

    private void Print(Node2D c, int index, float x, float y, float size, Color color, float alpha)
    {
        if (_plates == null || alpha < .018f) return;
        c.DrawTextureRectRegion(_plates, new Rect2(x - size * .5f, y - size * .5f, size, size),
            Cell(index), A(color, alpha));
    }
}
