using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanPocketWatch
{
    // A cast serpent fitted between the minute track and the four luminous arcs.
    // Bake the overlapping scales once. Mip filtering keeps their fine engraved
    // edges from sparkling as the chain passes through the bottom of its arc.
    private static readonly Lazy<ImageTexture> SerpentCoil = new(() =>
    {
        const int size = 1150;
        const float unit = 460f / size;
        var rgba = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            float u = (x + 0.5f) * unit - 230, v = (y + 0.5f) * unit - 230;
            var rr = u * u + v * v;
            if (rr < 194 * 194 || rr > 229 * 229) continue;
            var a = MathF.Atan2(u, -v);
            if (a < 0) a += MathF.Tau;
            var s = a * 214;
            if (s < 8 || s > MathF.Tau * 214 - 32) continue;
            var taper = 1 - MathF.Exp(-s / 63);
            var spine = 214 - 15 * MathF.Exp(-Math.Max(0, s - 30) / 49)
                + 1.1f * MathF.Sin(5 * a) + 0.45f * MathF.Sin(9 * a);
            var across = (MathF.Sqrt(rr) - spine) / (11.6f * taper);
            if (MathF.Abs(across) > 1.06f) continue;
            // Brushed silver facing the key light, warmer bronze at the belly.
            var light = MathF.Cos(a + 0.78f);
            var glint = 0.28f + 0.68f * light * light + 0.08f * light;
            var phase = s / 15.6f + 0.13f * MathF.Sin(7 * a) - 1.9f * MathF.Exp(-s / 85);
            var metal = SerpentRelief(phase, across, glint);
            var p = (y * size + x) * 4;
            rgba[p] = (byte)metal.R8;
            rgba[p + 1] = (byte)metal.G8;
            rgba[p + 2] = (byte)metal.B8;
            rgba[p + 3] = 255;
        }
        using var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, rgba);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    });

    private static Color SerpentRelief(float phase, float v, float light)
    {
        static float Frac(float x) => x - MathF.Floor(x);
        var ink = new Color(0.035f, 0.054f, 0.075f);
        var silver = new Color(0.88f, 0.94f, 0.98f);
        if (MathF.Abs(v) > 0.99f) return ink;
        if (v > 0.89f) return ink.Lerp(silver, 0.26f + light * 0.64f);
        if (v < -0.59f)
        {
            // Scutes turn underneath the body in shorter, oblique plates.
            var joint = Frac(phase * 1.5f + v * 0.48f);
            var h = Math.Clamp((-v - 0.6f) * 3, 0, 1);
            var value = joint < 0.11f ? 0 : joint < 0.21f ? 0.78f : 0.52f - joint * 0.31f;
            var sheen = Math.Min(1f, light * value * h + (v < -0.92f ? 0.4f : 0));
            return ink.Lerp(new Color(0.93f, 0.73f, 0.5f), sheen);
        }
        // Three staggered rows, with a pointed lip overhanging the next scale.
        // Looking back along the coil points every tip towards the tail.
        float row = (v - 0.14f) * 1.72f;
        float lane = MathF.Round(row);
        float flank = (row - lane) * 2;
        float d = MathF.Abs(flank);
        float x = Frac(phase + lane * 0.5f - 0.31f * d - 0.19f * d * d);
        if (x < 0.078f || d > 0.94f) return ink;
        float facet = (flank > 0 ? 0.61f : 0.31f) * (1 - x * 0.71f);
        if (x < 0.18f) facet = flank > 0 ? 1 : 0.66f;
        else if (d < 0.13f) facet = 0.9f - x * 0.52f;
        else if (x < 0.31f && d > 0.27f) facet *= 0.48f;
        float crown = lane == 0 ? 1 : lane > 0 ? 0.81f : 0.61f;
        return ink.Lerp(silver, Math.Min(1, facet * crown * (0.29f + 0.82f * light)));
    }

    private static void DrawSerpent(Node2D c)
    {
        c.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
        c.DrawTextureRect(SerpentCoil.Value, new Rect2(-230, -230, 460, 460), false);
        var ink = new Color("070e16");
        var dark = new Color("223240");
        var metal = new Color("566d7d");
        var edge = new Color("a9bfcb");
        var silver = new Color("e1eff5");
        var bronze = new Color("af8251");
        void Plate(Color color, params Vector2[] points) => c.DrawColoredPolygon(points, color);
        void Etch(Color color, float width, params Vector2[] points) => c.DrawPolyline(points, color, width, true);

        // Lower jaw and the tapered tip lying inside the open mouth.
        Plate(ink, new(-49,-209), new(-30,-214), new(-2,-208), new(9,-201),
            new(36,-200), new(33,-194), new(18,-185), new(4,-183), new(-13,-185), new(-34,-195));
        Plate(metal, new(-40,-205), new(-17,-205), new(-5,-196), new(14,-193),
            new(34,-199), new(31,-195), new(17,-187), new(5,-185), new(-12,-187), new(-30,-196));
        Plate(dark, new(-24,-200), new(-5,-194), new(14,-191), new(28,-195),
            new(15,-188), new(3,-187), new(-10,-189));
        Etch(edge, 1.6f, new(-25,-195), new(-10,-188), new(5,-186), new(17,-188), new(31,-196));
        for (var i=0; i<6; i++)
        {
            var x = -10 + 5 * i;
            var y = -193 - 0.023f * x * x;
            Etch(ink, 1, new(x,y), new(x+3,y+4));
        }
        Plate(bronze, new(-10,-200), new(18,-204), new(36,-205),
            new(41,-201), new(36,-198), new(30,-197), new(16,-197));
        Plate(new Color("6c4e36"), new(-7,-200), new(38,-201), new(34,-198), new(16,-197));
        Etch(edge, 1.35f, new(-7,-200), new(19,-203), new(32,-204));
        Plate(dark, new(36,-205), new(44,-205), new(40,-202), new(47,-199),
            new(37,-198), new(35,-200), new(39,-201));
        Etch(metal, 1, new(39,-204), new(35,-201), new(38,-199));
        for (var i=0; i<5; i++)
        {
            var x = 7 + i * 6;
            Etch(dark, 1.1f, new(x,-202), new(x-2,-200), new(x,-198));
        }

        // Recurved fangs cast a narrow shadow over the old copper tail.
        Plate(ink, new(16,-210), new(28,-209), new(25,-200), new(16,-193), new(19,-201));
        Plate(edge, new(18,-209), new(26,-208), new(24,-201), new(18,-195), new(21,-202));
        Plate(silver, new(23,-207), new(26,-208), new(24,-201), new(18,-195));
        Plate(silver, new(9,-208), new(14,-208), new(11,-202), new(8,-200));

        // Wedge-shaped skull. Leave a strong silhouette around the nose and eye
        // so the bite is legible even on the far side of the swing.
        Plate(ink, new(-50,-209), new(-43,-218), new(-30,-226), new(-13,-230),
            new(1,-228), new(15,-222), new(30,-222), new(39,-217), new(41,-210),
            new(37,-205), new(20,-206), new(8,-205), new(-13,-198), new(-30,-198));
        Plate(metal, new(-46,-211), new(-37,-220), new(-27,-224), new(-12,-228),
            new(1,-226), new(15,-220), new(29,-220), new(37,-216), new(39,-211),
            new(35,-207), new(19,-208), new(6,-207), new(-14,-200), new(-29,-200));
        Plate(dark, new(-40,-215), new(-25,-223), new(-9,-226), new(-20,-216),
            new(-11,-206), new(-26,-201), new(-39,-207));
        Plate(new Color("354956"), new(-36,-219), new(-26,-224), new(-14,-225),
            new(-23,-216), new(-34,-212));
        Plate(new Color("334451"), new(-41,-208), new(-26,-202), new(-12,-206),
            new(-7,-203), new(-14,-200), new(-29,-200));
        Plate(edge, new(-36,-221), new(-14,-228), new(1,-226), new(16,-220),
            new(1,-222), new(-12,-224));
        Plate(dark, new(-17,-224), new(2,-220), new(18,-216), new(35,-214), new(26,-210),
            new(8,-208), new(-12,-201), new(-3,-208));
        Plate(edge, new(11,-216), new(21,-220), new(30,-220), new(37,-216),
            new(29,-217), new(23,-214));
        Etch(silver, 1, new(18,-219), new(28,-220), new(34,-218));
        Etch(metal, 1, new(14,-213), new(21,-211), new(24,-213));
        Plate(ink, new(25,-213), new(33,-216), new(32,-212), new(28,-211));
        Etch(silver, 1.3f, new(16,-208), new(35,-207), new(38,-210));
        for (var i=0; i<4; i++)
        {
            var x = -42 + 5 * i;
            var y = -213 - 2 * i;
            Etch(metal, 1.4f, new(x,y-1), new(x+4,y+4), new(x+1,y+8));
            Etch(edge, 0.8f, new(x+1,y-1), new(x+4,y+3));
        }
        Etch(ink, 1.7f, new(-24,-206), new(-14,-211), new(-19,-218), new(-13,-225));
        Etch(bronze, 1.25f, new(-26,-204), new(-17,-209), new(-23,-217));
        Etch(silver, 1.2f, new(-24,-222), new(-12,-227), new(0,-225));

        // Cabochon eye with a vertical pupil aligned to the heart and blade.
        Plate(ink, new(-15,-221), new(-4,-221), new(13,-214), new(5,-208), new(-7,-209));
        Plate(new Color("097289"), new(-9,-219), new(2,-217), new(9,-214),
            new(3,-209), new(-5,-210));
        Plate(new Color("40fbff"), new(-8,-218), new(3,-216), new(8,-214),
            new(3,-211), new(-4,-211));
        Plate(ink, new(0,-218), new(1.8f,-214), new(0,-210), new(-1.4f,-214));
        Etch(new Color("dcffff"), 1.1f, new(-6,-217), new(-2,-216));
        Etch(silver, 1.7f, new(-13,-222), new(-3,-221), new(11,-215));
    }
}
