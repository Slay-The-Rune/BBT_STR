using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private const int TypeCell = 96;
    private static readonly Color Cinder = new("fd4d18"), Ember = new("ffa02a"),
        ColdType = new("70fbd1"), WhiteHeat = new("fff6d7");
    private const string LooseType = "∴∑⊥ζ≡∇∂道Ψ言⊕∮∵λφ心∞≋真≠Δω名≌π§分Ω∫記";

    // Each line is a hand. Wide words have the two wider bodies on that hand.
    // The final cell lights the other eleven. Match the size table in Letter.
    private static readonly string[] Kindling =
    [
        "火", "FEU", "炎", "🔥", "焱", "△", "灬", "FIRE", "火", "pixel", "燚", "火",
        "불", "FOGO", "火", "pixel", "炎", "火", "焱", "FUEGO", "△", "🔥", "灬", "oracle",
        "炎", "IGNIS", "灬", "🔥", "火", "焱", "oracle", "ОГОНЬ", "燚", "pixel", "火", "炎",
        "火", "FUOCO", "oracle", "🔥", "△", "불", "炎", "FEU", "火", "🔥", "焱", "pixel",
        "灬", "FIRE", "燚", "pixel", "火", "불", "焱", "IGNIS", "炎", "🔥", "△", "燃",
        "火", "ОГОНЬ", "焱", "pixel", "灬", "炎", "火", "FUEGO", "oracle", "🔥", "燚", "🔥"
    ];
    private Texture2D? _sorts;
    private readonly Rect2[] _cold = new Rect2[KnowledgeWildfire.Waves * KnowledgeWildfire.Batch];
    private readonly Rect2[] _burnt = new Rect2[KnowledgeWildfire.Waves * KnowledgeWildfire.Batch];
    private readonly Rect2[] _flicker = new Rect2[2];

    private void PrepareWildfireInk()
    {
        if (_sorts != null || DisplayServer.GetName() == "headless") return;
        // Shape once. A single texture also keeps the colour emoji independent
        // of a particular operating system's emoji font or font renderer.
        var plate = new SubViewport
        {
            Name = "WildfireType", Size = new Vector2I(16 * TypeCell, 4 * TypeCell),
            TransparentBg = true, Disable3D = true, GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        _ink.AddChild(plate);
        var pen = new Node2D();
        plate.AddChild(pen);
        pen.Draw += () => SetFireType(pen);
        _sorts = plate.GetTexture();
    }

    private void SetFireType(Node2D c)
    {
        var face = new SystemFont
        {
            FontNames = ["Microsoft YaHei", "Noto Sans CJK SC", "Noto Sans", "SimSun"],
            FontWeight = 700, Fallbacks = [Typeface.Value]
        };
        var cells = new Dictionary<string, Rect2>();
        Rect2 Set(string sign)
        {
            if (cells.TryGetValue(sign, out var existing)) return existing;
            var cell = new Rect2(cells.Count % 16 * TypeCell, cells.Count / 16 * TypeCell, TypeCell, TypeCell);
            cells.Add(sign, cell);
            var mid = cell.GetCenter();
            if (sign == "🔥") PaintFlame(c, mid);
            else if (sign is "pixel" or "pixel2") PaintPixels(c, mid, sign == "pixel2");
            else if (sign == "oracle")
            {
                foreach (int side in new[] { -1, 1 })
                {
                    var d = Right * side;
                    c.DrawPolyline([mid - Down * 37, mid - d * 6, mid + d * 11 + Down * 18, mid + d * 34 + Down * 32],
                        Colors.White, 7, true);
                    c.DrawPolyline([mid + d * 34 - Down * 18, mid + d * 29 - Down * 4, mid + d * 18 + Down * 5],
                        Colors.White, 7, true);
                }
                Line(c, mid + Down * 15, mid + Down * 32, Colors.White, 7);
            }
            else
            {
                int size = 68;
                float measured = face.GetStringSize(sign, fontSize: size).X;
                if (measured > 89) size = (int)(89 * size / measured);
                float width = face.GetStringSize(sign, fontSize: size).X;
                var p = mid + new Vector2(-width * .5f, (face.GetAscent(size) - face.GetDescent(size)) * .5f);
                c.DrawString(face, p.Round(), sign, HorizontalAlignment.Left, -1, size, Colors.White);
            }
            return cell;
        }

        for (int i = 0; i < _cold.Length; i++)
        {
            _cold[i] = Set(LooseType[(i * 7 + 13) % LooseType.Length].ToString());
            _burnt[i] = Set(Kindling[i]);
        }
        _flicker[0] = Set("pixel");
        _flicker[1] = Set("pixel2");
    }

    private static void PaintFlame(Node2D c, Vector2 p)
    {
        // Small two-tone flame with an asymmetric tongue and a curled tip.
        c.DrawColoredPolygon([p + new Vector2(-10,-42),p + new Vector2(6,-32),
            p + new Vector2(20,-12),p + new Vector2(23,-22),p + new Vector2(33,-5),
            p + new Vector2(35,12),p + new Vector2(30,26),p + new Vector2(18,37),
            p + new Vector2(2,42),p + new Vector2(-16,39),p + new Vector2(-30,28),
            p + new Vector2(-36,10),p + new Vector2(-33,-7),p + new Vector2(-25,-20),
            p + new Vector2(-24,-5),p + new Vector2(-14,-16),p + new Vector2(-9,-31)], Cinder);
        c.DrawCircle(p + Down * 12, 27, Ember);
        var yellow = new Color("ffe359");
        c.DrawColoredPolygon([p + new Vector2(1,-19),p + new Vector2(10,6),
            p + new Vector2(15,1),p + new Vector2(20,25),p + new Vector2(-20,25),
            p + new Vector2(-15,8),p + new Vector2(-7,1)], yellow);
        c.DrawCircle(p + Down * 21, 20, yellow);
        c.DrawCircle(p + Down * 28, 11, WhiteHeat);
    }

    private static void PaintPixels(Node2D c, Vector2 mid, bool flip)
    {
        string[] rows = flip
            ? ["     x  ","   x xx ","   xxxx "," x xxxx "," xxxxyxx","xxxyyyxx","xxyyyxyx","xyywwyyx"," yywwyy ","   wy   "]
            : ["   x    ","  xx    ","  xx  x "," xxx xx "," xxyxxx ","xxyyyxxx","xxyyyyxx","xyywwyyx"," yywwyy ","  yw    "];
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
        {
            char value = rows[y][x];
            if (value == ' ') continue;
            c.DrawRect(new Rect2(mid + new Vector2(x - 4, y - 5) * 8, Vector2.One * 8),
                value == 'x' ? Cinder : value == 'y' ? Gold : WhiteHeat);
        }
    }

    private void DrawWildfire(Node2D c, KnowledgeWildfire fire, float time)
    {
        if (_sorts == null || time >= KnowledgeWildfire.Stop + .8f) return;
        float rise = Ease((time - 2.4f) / 10f);
        float fade = 1 - Ease((time - KnowledgeWildfire.Stop) / .64f);
        var floor = Down * (KnowledgeWildfire.Height * .5f);
        Light(c, floor, 240, A(Cinder, .27f * rise * fade));
        for (int i = 0; i < 68; i++)
        {
            float u = (Grain(i + 134) + time * (.06f + .11f * Grain(i))) % 1;
            var p = floor + new Vector2((Grain(i + 7) - .5f) * KnowledgeWildfire.Width, -u * KnowledgeWildfire.Height);
            c.DrawRect(new Rect2(p, Vector2.One * (1 + Grain(i + 35))), A(Ember, fade * (.2f + .36f * rise) * Mathf.Sin(Mathf.Pi * u)));
        }
        var blaze = Ease((time - 12.26f) / 1.05f) * (1 - Ease((time - KnowledgeWildfire.Stop) / .32f));
        if (blaze > .01f)
        {
            // Firelight climbs the glass from the hot pile. Only the moving
            // pieces, never these softer tongues at the foot, have hitboxes.
            Light(c, floor, 134, A(Cinder, blaze * .67f));
            for (int j = 0; j < 31; j++)
            {
                var p = floor + Right * ((j - 15) * 5.3f);
                var u = Mathf.PosMod(time * (1.3f + Grain(j + 5)) + Grain(j * 7), 1);
                var height = (12 + 48 * Grain(j * 3)) * Mathf.Sin(Mathf.Pi * u) * blaze;
                var drift = Right * (5 * MathF.Sin(j + time * 8));
                var top = p - Down * height + drift;
                Line(c, p, top, A(Cinder, .55f * blaze), 5.2f);
                Line(c, p, p.Lerp(top, .58f), A(Ember, .56f * blaze), 3);
                c.DrawCircle(top - Down * (17 * u), 1.3f, A(Gold, (1 - u) * blaze));
            }
            for (int i = 0; i < 3; i++)
            {
                var patch = DanmakuBoxSplitterAssets.FlameBig(((int)(time * 14) + 2 * i) % DanmakuBoxSplitterAssets.FlameBigFrames);
                if (patch != null) c.DrawTextureRect(patch, new Rect2(floor + new Vector2(-87 + i * 58,-25),
                    new Vector2(59,25)), false, A(Ember, .86f * blaze));
            }
        }
        // Draw the sparks below the solids, then the live sort over the cold one.
        for (int i = 0; i < fire.Born; i++)
        {
            var l = fire.Letters[i];
            var p = l.Position;
            int age = fire.Tick - l.Lit;
            if (age is >= -13 and < 0 && l.Source >= 0)
            {
                var end = l.Origin.Lerp(p, 1f + age / 13f);
                Line(c, l.Origin, end, Ember, 1.6f);
                Star(c, end, 6, Ivory);
            }
            if (age >= 0)
            {
                Light(c, p, (float)l.Size * 2.6f, A(l.Dangerous ? Cinder : Ember, .8f * fade));
                if (age < 27) Star(c, p, 23 * (1 - age / 27f), A(Gold, .94f));
            }
            else if (l.Wick)
            {
                Light(c, p, 26, Gold);
                Star(c, p, 18, Gold);
                c.DrawCircle(p, 10, Ink);
            }
            float u = (fire.Tick - l.Impact) / 21f;
            if (u >= 1) continue;
            var normal = Mathf.Abs(l.Rebound.X) > 65 ? -Math.Sign(l.Rebound.X) * Right : -Math.Sign(l.Rebound.Y) * Down;
            for (int j = -1; j <= 1; j++)
            {
                var d = normal.Rotated(.77f * j + .33f * Mathf.Sin(i));
                var q = l.Rebound + d * (31 * u);
                Line(c, q, q - d * (6 * (1 - u)), A(j == 0 ? Gold : Cinder, (1 - u) * fade), 1.5f);
            }
        }
        for (int i = 0; i < fire.Born; i++) DrawSort(c, fire.Letters[i], fire.Tick, time);
        c.DrawSetTransform(Vector2.Zero);
        if (time < KnowledgeWildfire.Stop && fire.Active > 0 && Soul is { } soul && !soul.IsTransitioning)
            Light(c, P - Mid, 25, new Color(.004f, .008f, .014f, .85f));
    }

    private void DrawSort(Node2D c, KnowledgeWildfire.Letter l, int tick, float time)
    {
        int id = l.Id, age = tick - l.Lit;
        float fade = Ease((tick - l.Start) / 7f) * (1 - Ease((time - KnowledgeWildfire.Stop - .14f - Grain(id) * .22f) / .35f));
        if (fade < .004f) return;
        float flip = Ease(age / 35f);
        float radius = (float)l.Size * (1 + .35f * Mathf.Sin(Mathf.Pi * Sat(age / 36f)));
        var p = l.Position;
        var text = Kindling[id];
        bool sprite = text is "pixel" or "🔥";
        bool word = text.Length > 2 && text is not ("pixel" or "oracle");
        float spin = word || sprite ? .58f * Mathf.Sin(l.Spin) : l.Spin;
        if (l.Dangerous)
        {
            var v = new Vector2((float)l.U, (float)l.V);
            if (v.LengthSquared() > 10000) Line(c, p, p - v.LimitLength(490) * .052f, A(Cinder, .36f), 3.2f);
            float u = Mathf.PosMod(id * .22f + time * 2.7f, 1);
            var spark = p - Down * (radius * (.44f + 1.3f * u)) + Right * (MathF.Sin(id + time * 10) * radius * .4f);
            c.DrawCircle(spark, 1.3f, A(Ember, 1 - u));
        }
        if (age is >= 0 and < KnowledgeWildfire.Warm)
        {
            float warm = age / (float)KnowledgeWildfire.Warm;
            c.DrawArc(p, radius * (1.21f - .25f * warm), -1.57f, -.57f + 5.28f * warm, 20, Ember, 1.4f, true);
        }
        c.DrawSetTransform(p, spin, Vector2.One);
        float size = radius * (word ? 2.23f : 2.35f);
        var dest = new Rect2(-size / 2,-size / 2,size,size);
        if (flip < 1)
            c.DrawTextureRectRegion(_sorts!, dest, _cold[id], A(l.Wick ? Gold : ColdType, fade * (1 - flip)));
        if (flip > 0)
        {
            var cell = text == "pixel" ? _flicker[(int)(time * 9 + id) % 2] : _burnt[id];
            Color color = l.Dangerous ? (id % 3 == 1 ? Gold : WhiteHeat) : Ember;
            if (l.Dangerous && !sprite)
                c.DrawTextureRectRegion(_sorts!, new Rect2(dest.Position + Down * 1.8f, dest.Size), cell, A(Cinder, .92f));
            if (sprite) color = Colors.White;
            if (time >= KnowledgeWildfire.Stop) color = new Color("695751");
            c.DrawTextureRectRegion(_sorts!, dest, cell, A(color, fade * flip));
        }
        c.DrawSetTransform(Vector2.Zero);
        if (l.Dangerous) c.DrawCircle(p + Down * (.78f * radius), 1.6f, Ivory);
    }
}
