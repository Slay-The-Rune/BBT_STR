using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly Vector2[] _stream = new Vector2[33];
    private readonly List<Echo> _echoes = [];
    private sealed record Echo(Texture2D Whole, Texture2D Split, Texture2D[] Shards, Color Tint, Color Light);

    private void LoadEchoes()
    {
        const string root = "res://BBT_STR/images/danmaku/soul/";
        void Load(string path, DanmakuSoulColor color, Color tint)
        {
            var fill = color == DanmakuSoulColor.Red ? new Color("ff232c") : DanmakuSoulColorPalette.GetFill(color);
            var whole = GD.Load<Texture2D>(root + path + ".png");
            var split = DanmakuSoulTexture.GetTinted(root + "death/heartbreak.png", fill);
            Texture2D[] shards = new Texture2D[4];
            for (int i = 0; i < 4; i++) shards[i] = DanmakuSoulTexture.GetTinted(root + "death/heartshards_" + i + ".png", fill);
            _echoes.Add(new Echo(whole, split, shards, tint, fill));
        }
        Load("red/redheart", DanmakuSoulColor.Red, Colors.White);
        Load("yellow/yellowheart_0", DanmakuSoulColor.Yellow, Colors.White);
        Load("purple/purpleheart", DanmakuSoulColor.Purple, Colors.White);
        Load("orange/spr_orangeheart_white_0", DanmakuSoulColor.Orange, DanmakuOrangeSoulAssets.GmOrange);
    }

    private void Dream()
    {
        if (_disposed || _sky == null) return;
        var canvas = _sky;
        if (_vision == Vision.Pull)
        {
            Accretion(canvas);
            return;
        }
        canvas.DrawRect(new Rect2(Vector2.Zero, Screen), Colors.Black);
        if (_vision == Vision.Cloud) Nebula(canvas);
        else if (_night > 0)
        {
            if (_vision != Vision.Ash) Currents(canvas);
            Apparitions(canvas);
        }
    }

    private void Accretion(Node2D canvas)
    {
        var strength = Ease(_t * 3) * (1 - Ease((_t - .78f) / .22f));
        if (strength < .002f) return;
        for (int i = 0; i < 90; i++)
        {
            var side = i % 7;
            var z = Hash(i, 3);
            var theta = side * (Mathf.Tau / 7) + z * .84f - _t * 1.98f;
            var t = Mathf.PosMod(_t * (1.3f + z) + Hash(i, 2), 1);
            var color = i % 10 == 0 ? Ivory : i % 5 == 0 ? KnowledgeThreads.Red : KnowledgeThreads.Green;
            for (int j = 0; j < _stream.Length; j++)
            {
                var u = Sat(t - (1 - j / 32f) * .58f);
                var m = 1 - u;
                _stream[j] = _brain + Dir(theta + u * (2.36f + .56f * z)) * (m * m * Screen.X + 36);
            }
            var fade = strength * Ease(t * 6) * (1 - Ease((t - .81f) / .19f));
            canvas.DrawPolyline(_stream, A(color, fade * (.22f + z * .51f)), i % 12 == 0 ? 4.4f : 1.16f, true);
            if (i % 3 == 0) Star(canvas, _stream[^1], 3 + z * 3, A(Ivory, fade));
        }
    }

    private void Nebula(Node2D canvas)
    {
        var origin = Screen / 2;
        var field = Screen.Y;
        var form = _galaxy;
        var scale = .71f + _t * .40f;
        var glow = Ease(_t * 5);
        Light(canvas, origin, field * .43f, A(new Color("492675"), form * .65f));
        Light(canvas, origin, field * .22f, A(Sea, form * .50f));
        Light(canvas, origin, field * .075f, A(Ivory, form * .70f));
        for (var i = 0; i < 456; i++)
        {
            float x = Hash(i, 19), h = Hash(i, 26), z = Hash(i, 5);
            var emergence = Ease((_t * 6 - z * .56f) / .86f);
            if (emergence <= .001f) continue;
            var cloud = new Vector2((i % 19 + x * .81f) / 19 - .5f, (i / 19 + h * .86f) / 24 - .5f) * Screen;
            cloud += Dir(_t * 3 + i) * h * 34;
            float r = .025f + Mathf.Pow((i + .5f) / 456, 1.04f);
            float angle = i % 4 * Mathf.Pi * .5f + r * 5.8f - _t * 3.12f + (x - .5f) * (.119f + .25f * z);
            var pos = Dir(angle) * (field * r * .91f);
            pos.Y = pos.Y * .67f + (h - .5f) * field * .059f;
            var disk = pos.Rotated(-.34f);
            var p = origin + cloud.Lerp(disk, form) * (1.65f - .65f * emergence) * scale;
            if (p.X < -80 || p.X > Screen.X + 80 || p.Y < -40 || p.Y > Screen.Y + 40) continue;
            var tint = (i % 10) switch { 0 => Gold, 1 => Plum, 2 => Berry, 3 => Sea, _ => Ivory.Lerp(Jade, x) };
            var alpha = (.26f + .71f * z * z + form * (.41f - .36f * r)) * emergence * glow;
            var size = (int)Mathf.Lerp(16 + 31 * z * z, 9 + 12 * z + 6 * r, form);
            if (form > .03f)
            {
                var wisp = p + Dir(i * 2.4f + _t * .86f) * (7 + h * 78);
                canvas.DrawCircle(wisp, .76f + z, A(tint, form * (.09f + .51f * h)));
                if (i % 3 == 1) Light(canvas, p, 62 + z * 52, A(tint, form * .105f));
            }
            canvas.DrawSetTransform(p, form * .4f * Mathf.Sin(angle));
            Text(canvas, Vector2.Zero, Word(i), size, A(tint, alpha), size * 4.7f);
            canvas.DrawSetTransform(Vector2.Zero);
            if (i % 5 == 0 && form > .04f) Star(canvas, p + Right * 16, 1 + z * 5, A(tint, form * alpha));
        }
    }

    private void Currents(Node2D canvas)
    {
        var t = _night;
        var wave = (int)(t / .57f);
        var local = Mathf.PosMod(t, .57f) / .57f;
        if (wave is 1 or 5 or 8) return;
        var pulse = Ease(local * 8) * (1 - Ease((local - .78f) / .22f));
        var rivers = wave is 0 or 3 or 6 ? 29 : 8;
        for (int i = 0; i < rivers; i++)
        {
            var index = i + wave * 97;
            var angle = Hash(index, 1) * Mathf.Tau;
            var axis = Dir(angle);
            var normal = axis.Orthogonal();
            var route = Screen / 2 + (Hash(index, 2) - .5f) * normal * Screen.Y * 1.58f;
            var bend = (Hash(index, 9) - .5f) * Screen.Y;
            var s = Hash(index, 4);
            var t0 = route - axis * Screen.X * .71f;
            var t1 = route + axis * Screen.X * .71f;
            var a = t0 + axis * Screen.X * .4f + normal * (bend + local * 240);
            var b = t1 - axis * Screen.X * .39f - normal * (bend * .81f + local * 268);
            var hue = i % 2 == 0 ? KnowledgeThreads.Red : KnowledgeThreads.Green;
            var head = local * 1.68f;
            for (int j = 0; j < 6; j++)
            {
                var advance = Mathf.Max(0, head - .17f * Hash(index, j + 29));
                var lo = Sat(advance - .64f);
                var hi = Sat(advance);
                if (hi - lo <= .002f) continue;
                for (int k = 0; k < _stream.Length; k++)
                {
                    var u = Mathf.Lerp(lo, hi, k / 32f);
                    var drift = Mathf.Sin(11 * u + i - 7 * local + j * .27f);
                    var offset = (j - 2.5f) * (2.5f + s * 2) + drift * (6 + 21 * s);
                    _stream[k] = t0.BezierInterpolate(a, b, t1, u) + normal * offset;
                }
                if (j == 0) canvas.DrawPolyline(_stream, A(hue, pulse * .086f), 16, true);
                canvas.DrawPolyline(_stream, A(hue, pulse * (.24f + .41f * s)), j == 2 ? 2.3f : .92f, true);
                if (j == 2) Light(canvas, _stream[^1], 9, A(hue, pulse));
            }
        }
    }

    private void Apparitions(Node2D canvas)
    {
        for (int i = 0; i < 196; i++)
        {
            var z = Hash(i, 41);
            var h = Hash(i, 13);
            var birth = i < 133 ? h * .78f : 1.46f + h * 1.54f;
            var age = _night - birth;
            var near = i == 2 || i == 135;
            var end = (i < 133 ? .74f : .81f) + Hash(i, 24) * (i < 133 ? 2.68f : 1.69f);
            if (near)
            {
                age = _night - (i == 2 ? .16f : 1.51f);
                end = i == 2 ? .88f : 1.99f;
            }
            var crack = age - end;
            if (age < 0 || crack > .82f) continue;
            var soul = _echoes[i % 4];
            var depth = .26f + .64f * z;
            var width = 14 + z * z * 51;
            if (near) { depth = .97f; width = 93; }
            var entrance = Ease(age * 3.1f);
            var anchor = Screen * new Vector2(Hash(i, 28), Hash(i, 62));
            if (near) anchor = Screen * (i == 2 ? new Vector2(.26f, .44f) : new Vector2(.72f, .61f));
            var drift = Dir(i + age * 2) * depth * 71 - Down * age * 13;
            var struggle = Dir(age * 18 + i) * Mathf.Sin(age * 21 + i) * 14 * depth;
            var p = anchor + drift + struggle;
            var strength = depth * entrance;
            if (crack <= .15f)
            {
                var broken = crack > 0;
                var tex = broken ? soul.Split : soul.Whole;
                var tint = broken ? Colors.White : soul.Tint;
                var tilt = Mathf.Sin(i + age * 5) * .38f;
                canvas.DrawSetTransform(p, tilt);
                var bounds = new Rect2(-Vector2.One * width * .5f, Vector2.One * width);
                for (int j = 2; j >= 0; j--)
                {
                    var r = bounds;
                    r.Position -= struggle * j * .81f;
                    var opacity = j == 0 ? strength : strength * .19f;
                    canvas.DrawTextureRect(tex, r, false, A(tint, opacity));
                }
                canvas.DrawSetTransform(Vector2.Zero);
                if (broken) Light(canvas, p, width * 1.42f, A(soul.Light, .74f * strength));
            }
            else
            {
                var u = Sat((crack - .15f) / .67f);
                for (int k = 0; k < 7; k++)
                {
                    var dir = Dir(i + k * .8976f);
                    var fragment = width * (.16f + .15f * Hash(i, k + 1));
                    var q = p + dir * (width * .51f + u * (48 + z * 98)) + Down * u * u * 65;
                    canvas.DrawSetTransform(q, i + u * 7);
                    canvas.DrawTextureRect(soul.Shards[(i + k) % 4], new Rect2(-Vector2.One * fragment / 2, Vector2.One * fragment),
                        false, new Color(1, 1, 1, strength * (1 - u)));
                    canvas.DrawSetTransform(Vector2.Zero);
                }
            }
        }
    }
}
