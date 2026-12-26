using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private Texture2D? _liturgy;
    private readonly Vector2[] _signal = new Vector2[27];
    private readonly Vector2[] _shatterAt = new Vector2[6];
    private readonly bool[] _marked = new bool[6];

    private void LoadMandala()
    {
        if (DisplayServer.GetName() == "headless") return;
        _imprintHeart = DanmakuSoulTexture.GetTinted("res://BBT_STR/images/danmaku/soul/red/redheart.png", Gold);
        // Only sample the matching installed Spine page at runtime. If the
        // atlas layout changes the engraved circles still have a drawn rim.
        const string page = "res://animations/monsters/knowledge_demon/knowledge_demon.png";
        if (ResourceLoader.Exists(page) && GD.Load<Texture2D>(page) is { } tex &&
            tex.GetWidth() == 1873 && tex.GetHeight() == 1032) _liturgy = tex;
    }

    private void Mandala(Node2D c)
    {
        float t = _vision == Vision.Entry ? (_t - 1) * .36f : _world;
        if (t >= 8.44f) return;
        Vector2 center = Center;
        if (t < 1.62f) Consecration(c, t);
        if (t < -.035f) return;

        float lift = Ease((t + .035f) / .42f);
        float disappear = 1 - Ease((t - 7.59f) / .83f);
        float strength = lift * disappear * (1 - .49f * Ease((t - 5.18f) / .57f));
        float spark = 0;
        foreach (var curtain in KnowledgeVespers.Choir)
            spark = Mathf.Max(spark, 1 - Ease(Mathf.Abs(t - curtain.At - .245f) / .24f));
        float radius = 248 * (1 + .012f * spark - .13f * (1 - lift));
        float angle = t * .114f;
        float outside = Ease((t - .31f) / .32f) * disappear * (1 - .28f * _formation);
        Light(c, center, 443, A(new Color("15584c"), .32f * strength));
        c.DrawCircle(center, radius + 48, A(new Color("03070e"), .68f * strength), true, -1, true);
        if (_liturgy != null)
        {
            void Region(Rect2 block, float rotation, float size, Color ink)
            {
                if (ink.A <= .002f) return;
                c.DrawSetTransform(center, rotation);
                c.DrawTextureRectRegion(_liturgy, new Rect2(-size, -size, 2 * size, 2 * size), block, ink);
                c.DrawSetTransform(Vector2.Zero);
            }
            Region(new Rect2(1125, 27, 364, 354), angle, radius * 1.23f, A(Sea, strength * (.18f + .19f * spark)));
            Region(new Rect2(670, 383, 583, 589), -angle, radius, A(new Color("45d39e"), strength * (.61f + .14f * spark)));
            Region(new Rect2(2, 302, 666, 670), angle, radius + 38, A(new Color("edcd87"), outside * .82f));
        }
        for (int i = 0; i < 32; i++)
        {
            var dir = Dir(i * Mathf.Tau / 32 - angle);
            var petal = center + dir * (radius - 14);
            var side = dir.Orthogonal() * 5.8f;
            float a = strength * (.42f + .33f * spark);
            var basePoint = petal - dir * 16;
            var end = petal + dir * 12;
            for (int d = -1; d <= 1; d += 2)
            {
                Line(c, basePoint, petal + side * d, A(Gold, a), 1.22f);
                Line(c, end, petal + side * d, A(Gold, a), 1.22f);
                if (_liturgy == null)
                {
                    var q = center + dir * (radius - 38) + side * (d * 3);
                    Line(c, end, q, A(Jade, a), 2);
                    Line(c, q, center + dir * (radius - 77), A(Jade, a), 2);
                }
            }
            Star(c, petal, i % 4 == 0 ? 6.1f : 3.2f, A(Ivory, strength * .76f));
            var outer = Dir(i * Mathf.Tau / 32 + angle);
            var at = center + outer * (radius + 43);
            Line(c, at, at + outer * (i % 4 == 0 ? 13 : 5), A(Gold, outside * .79f), 1.6f);
            if (i % 4 == 0) Star(c, at + outer * 10, 7, A(Ivory, outside));
        }
        void Rim(float r, Color color, float a, float width)
        {
            if (a > .001f) c.DrawArc(center, radius + r, 0, Mathf.Tau, 144, A(color, a), width, true);
        }
        Rim(-47, Jade, .46f * strength, 1.4f);
        Rim(-3, Gold, .54f * strength, 1.6f);
        Rim(1, Jade, .85f * strength, 1.8f);
        Rim(10, Gold, .61f * outside, 1.15f);
        Rim(40, Gold, .61f * outside, 1.6f);
        Rim(45, Ivory, .35f * outside, 1.1f);
        foreach (var wave in KnowledgeVespers.Choir)
        {
            float age = t - wave.At;
            if (age < 0 || age > .62f) continue;
            if (wave.From == KnowledgeVespers.Gate.Both)
            {
                Signal(c, center, KnowledgeVespers.Gate.Left, wave.Echo, age);
                Signal(c, center, KnowledgeVespers.Gate.Right, wave.Echo, age);
            }
            else Signal(c, center, wave.From, wave.Echo, age);
        }
        for (int i = 0; i < KnowledgeVespers.Irises.Length; i++)
        {
            float age = t - KnowledgeVespers.Irises[i].At;
            if (age < 0 || age > .47f) continue;
            int echo = i == 2 ? 3 : 2;
            var from = i == 1 ? Dir(3.43f) * 248 : Source(echo) - center;
            float begin = from.Angle();
            float grow = Ease(age / .32f);
            float fade = 1 - Ease((age - .21f) / .25f);
            var hue = _echoes[echo].Light.Lerp(Ivory, .31f);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int j = 0; j < _signal.Length; j++)
                {
                    float u = grow * j / (_signal.Length - 1);
                    _signal[j] = center + Dir(begin + side * Mathf.Pi * u) * Mathf.Lerp(from.Length(), 248, Ease(u * 4));
                }
                if (grow > .002f) c.DrawPolyline(_signal, A(hue, .86f * fade), 2.8f, true);
                Light(c, _signal[^1], 68, A(hue, fade));
                Star(c, _signal[^1], 12, A(Ivory, fade));
            }
        }
    }

    private Vector2 Source(int index) => _marked[index] ? _shatterAt[index] : Windows[index] * Screen;

    private void Signal(Node2D c, Vector2 center, KnowledgeVespers.Gate side, int echo, float age)
    {
        Vector2 dir = KnowledgeVespers.Orient(side, -1, 0);
        Vector2 gate = center + dir * KnowledgeVespers.Halo;
        var color = echo < 0 ? Gold : _echoes[echo].Light.Lerp(Ivory, .22f);
        Light(c, gate, 109, A(color, .75f * Mathf.Sin(Mathf.Pi * age / .62f)));
        if (age >= .47f) return;
        var origin = echo < 0 ? _brain : Source(echo);
        var delta = origin - center;
        float start = delta.Angle();
        float arc = Mathf.AngleDifference(start, dir.Angle());
        if (echo < 0 && arc < 0) arc += Mathf.Tau;
        float fade = 1 - Ease((age - .20f) / .25f);
        for (int j = 0; j < _signal.Length; j++)
        {
            float u = Sat(age / .22f - (_signal.Length - 1 - j) * .023f);
            float r = Mathf.Lerp(delta.Length(), KnowledgeVespers.Halo, Ease(u));
            _signal[j] = center + Dir(start + arc * Ease(u)) * r;
        }
        if (age > .002f)
        {
            c.DrawPolyline(_signal, A(color, .28f * fade), 8, true);
            c.DrawPolyline(_signal, A(color, .96f * fade), 2.5f, true);
        }
        Light(c, _signal[^1], 48, A(color, fade));
        Star(c, _signal[^1], 14, A(Ivory, fade));
    }

    private void Consecration(Node2D c, float t)
    {
        float warm = Ease((t + .36f) / .20f) * (1 - Ease((t + .04f) / .41f));
        var chest = _brain + new Vector2(-4, -242);
        Light(c, chest, 103, A(Gold, warm * .64f));
        Star(c, chest, 39 * warm, A(Ivory, warm));
        var growth = Ease((t + .21f) / .34f);
        if (growth > 0 && t < .32f)
        {
            var trail = chest.Lerp(_brain, Sat(growth * 1.5f - .5f));
            var current = chest.Lerp(_brain, growth);
            Line(c, trail, current, A(Gold, .43f), 6.8f);
            Line(c, trail, current, A(Ivory, .92f), 1.8f);
            Star(c, current, 12, Ivory);
        }
        float fire = 0;
        for (int i = 0; i < 3; i++)
            fire = Mathf.Max(fire, 1 - Ease(Mathf.Abs(t - KnowledgeVespers.Choir[i].At) / .29f));
        if (fire > 0)
        {
            Light(c, _brain, 135, A(Jade, fire * .87f));
            Light(c, _brain, 62, A(Ivory, fire * .83f));
            Star(c, _brain, 21, A(Ivory, fire));
        }
    }
}
