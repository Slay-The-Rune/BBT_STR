using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly Vector2[] _stream = new Vector2[33];
    private readonly List<Echo> _echoes = [];
    private sealed record Echo(Texture2D Whole, Texture2D Split, Texture2D[] Shards, Color Tint, Color Light);

    private Texture2D? _shield, _spear;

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
        Load("green/greenheart", DanmakuSoulColor.Green, Colors.White);
        Load("blue/blueheart_0", DanmakuSoulColor.Blue, Colors.White);
        _shield = DanmakuGreenSoulAssets.Shield;
        _spear = DanmakuGreenSoulAssets.SpearArrow;
    }

    private void Dream()
    {
        if (_disposed || _sky == null) return;
        var canvas = _sky;
        if (_vision == Vision.Entry)
        {
            EchoRim(canvas, 1);
            Mandala(canvas);
            return;
        }
        if (_vision == Vision.Pull)
        {
            Accretion(canvas);
            EchoRim(canvas, 1 - Ease(_world / Inhale));
        }
        else canvas.DrawRect(new Rect2(Vector2.Zero, Screen), Colors.Black);
        if (_vision is Vision.Void && _night > .16f) Currents(canvas);
        if (_vision is not (Vision.Ash or Vision.Exit))
        {
            Dimensions(canvas);
            ProcessionsInFlight(canvas);
            LostFrames(canvas);
            Mandala(canvas);
            PalmLight(canvas);
        }
    }

    private void EchoRim(Node2D canvas, float weight)
    {
        var phase = _vision == Vision.Entry ? _t * .26f : _world + .26f;
        for (int i = 1; i <= 21; i++)
        {
            var a = i / 21f;
            var d = Dir(i * 2.399963f + phase * .28f);
            var view = Center + d * Screen.Y * (a * .73f + .052f) * phase;
            var size = Vector2.One * (360 * (1 - a * .78f));
            var pos = view - size / 2;
            canvas.DrawRect(new Rect2(pos, size), A(i % 2 == 0 ? Jade : Sea, weight * (1 - a + .1f) * .38f), false, 2.4f);
            canvas.DrawRect(new Rect2(pos + d * 8, size), A(Berry, weight * (1 - a) * .22f), false, 1.3f);
            var lane = i % _echoes.Count;
            var soul = view + (_memoryHeart - Mid) * (1 - a * .78f);
            _plane = Transform2D.Identity;
            Heart(canvas, lane, soul, weight * .58f, .84f * (1 - a * .78f));
        }
    }

    private void Accretion(Node2D canvas)
    {
        float t = Sat(_world / Inhale);
        var strength = Ease(t * 3) * (1 - Ease((t - .78f) / .22f));
        if (strength < .002f) return;
        for (int i = 0; i < 90; i++)
        {
            var side = i % 7;
            var z = Hash(i, 3);
            var theta = side * (Mathf.Tau / 7) + z * .84f - t * 1.98f;
            var sample = Mathf.PosMod(t * (1.3f + z) + Hash(i, 2), 1);
            var color = i % 10 == 0 ? Ivory : i % 5 == 0 ? KnowledgeThreads.Red : KnowledgeThreads.Green;
            for (int j = 0; j < _stream.Length; j++)
            {
                var u = Sat(sample - (1 - j / 32f) * .58f);
                var m = 1 - u;
                _stream[j] = _brain + Dir(theta + u * (2.36f + .56f * z)) * (m * m * Screen.X + 36);
            }
            var fade = strength * Ease(sample * 6) * (1 - Ease((sample - .81f) / .19f));
            canvas.DrawPolyline(_stream, A(color, fade * (.22f + z * .51f)), i % 12 == 0 ? 4.4f : 1.16f, true);
            if (i % 3 == 0) Star(canvas, _stream[^1], 3 + z * 3, A(Ivory, fade));
        }
    }

    private void Currents(Node2D canvas)
    {
        var t = _night;
        var wave = (int)(t / .57f);
        var local = Mathf.PosMod(t, .57f) / .57f;
        if (wave is 1 or 5 or 8) return;
        var pulse = .32f * Ease(local * 8) * (1 - Ease((local - .78f) / .22f)) * (1 - .86f * Ease((_formation - .41f) / .46f));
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

    // Orthogonal rotations in XW and YZ, then two perspective projections.
    // The true field never participates in the parallax.
    private void Dimensions(Node2D canvas)
    {
        var appear = .71f * Ease((_world - 2.85f) / 1.44f) * (1 - Ease((_world - (SealAt - 1.03f)) / 1.68f));
        if (appear < .001f) return;
        for (int pass = 0; pass < 3; pass++)
        {
            var hyper = _cubes[pass];
            var tilt = _world * .61f + pass * .75f;
            var pole = Screen * new Vector2(pass == 0 ? .52f : pass == 1 ? .84f : .15f, .5f) +
                (Mid - _memoryHeart) * (.29f + pass * .17f) + Dir(tilt * 1.6f) * 53;
            var stretch = pass == 0 ? .46f : .22f;
            var color = pass == 0 ? new Color("6396ed") : pass == 1 ? Plum : Sea;
            for (int i = 0; i < 16; i++)
            {
                float S(int bit) => (i & bit) == 0 ? -1 : 1;
                var xw = new Vector2(S(1), S(8)).Rotated(tilt);
                var yz = new Vector2(S(2), S(4)).Rotated(-tilt * .83f);
                var xz = new Vector2(xw.X, yz.Y).Rotated(tilt * .66f);
                var scale = 2.4f / (3.5f - xw.Y);
                var xy = new Vector2(xz.X, yz.X) * scale;
                var depth = 2.8f / (4 - xz.Y * scale);
                hyper[i] = pole + xy.Rotated(tilt * .55f) * Screen.Y * depth * stretch;
            }
            for (int i = 0; i < 16; i++)
            {
                var a = hyper[i];
                for (int bit = 1; bit < 16; bit *= 2)
                {
                    if ((i & bit) != 0) continue;
                    var b = hyper[i | bit];
                    var z = Sat(a.DistanceTo(b) / 550);
                    Line(canvas, a, b, A(color, appear * (.088f + .21f * z)), 1.18f);
                    var p = a.Lerp(b, Mathf.PosMod(_world * .39f + Hash(i, bit), 1));
                    var v = (b - a).Normalized();
                    Line(canvas, p, p + v * 13, A(Ivory, .63f * appear), 1.7f);
                    if (bit == 8) Line(canvas, a + Right * 5, b - Right * 5, A(Berry, .26f * appear), 1.4f);
                }
                Light(canvas, a, 21, A(color, .36f * appear));
                Star(canvas, a, 4, A(color, .83f * appear));
            }
        }
    }

    private void PalmLight(Node2D canvas)
    {
        for (int i = 0; i < 6; i++)
        {
            var reaching = i == 0 && _grasp != null && _spread > 0;
            var light = reaching ? _spread : _fades[i];
            if (light < .001f) continue;
            var r = i == 0 ? 1 + _spread : 1;
            var p = reaching ? _wrists[0].Lerp(_grip, _spread) : _palms[i];
            Light(canvas, p, r * 171, A(new Color("3b6780"), light * .58f));
            if (i == 0 && _spread > 0)
            {
                Light(canvas, p + Down * 86, 244, A(Colors.Black, _spread * light * .93f));
                Light(canvas, p, 242, A(new Color("c49da4"), _curl * light * .53f));
            }
            var inhale = (1 - Ease((_world - (SealAt - .2f)) / .67f)) * light;
            for (int n = 0; n < 9 && inhale > .01f; n++)
            {
                var q = Dir(_world * 2 + i + n * 2.41f) * Mathf.PosMod(n * 1.1f - _world * .66f, 1);
                Line(canvas, p + q * 140, p + q * 90, A(n % 2 == 0 ? Sea : Gold, .52f * inhale), 1.3f);
            }
        }
    }
}
