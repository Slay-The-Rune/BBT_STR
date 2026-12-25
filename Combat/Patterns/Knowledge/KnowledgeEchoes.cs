using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private Texture2D? _shadowHand;
    private Transform2D _plane;
    private static readonly Vector2[] Windows = [
        new(.23f,.27f),new(.763f,.29f),new(.26f,.718f),new(.76f,.69f),
        new(.102f,.51f),new(.892f,.475f),new(.50f,.151f),new(.495f,.86f)];
    private static readonly float[] Deaths = [2.09f, 3.55f, 5.25f, 6.51f, 6.96f, 5.85f, 4.23f, 7.44f];

    private void LostFrames(Node2D c)
    {
        if (_world > 9.02f) return;
        for (int i = 79; i >= 0; i--)
        {
            var near = i < Windows.Length;
            var z = Hash(i, 39);
            var tilt = Hash(i, 67);
            var side = Hash(i, 18);
            var lane = i % 4;
            var until = near ? Deaths[i] : 1.39f + z * 6.01f;
            var length = near ? 2.54f + tilt * .61f : 1.04f + tilt * 1.65f;
            var born = Math.Max(.035f, until - length);
            var age = _world - born;
            if (age < 0) continue;
            var crack = _world - until;
            var u = Sat(age / (until - born));
            var span = (near ? i < 4 ? 257 : 142 : 38 + 99 * Hash(i, 68)) * Screen.Y / 1080;
            var view = near ? Windows[i] : new Vector2(((i % 10) + side) / 10f, ((i - 8) / 10 + tilt) / 7.67f);
            var anchor = view * Screen;
            // Keep the silhouettes clear around the fixed demon during the pull.
            if (!near && Math.Abs(view.X - .5f) < .14f && Math.Abs(view.Y - .5f) < .24f) continue;
            var formation = Ease(age / .46f);
            var inward = (1 - formation) * (near ? .31f : .13f);
            var depth = near ? .38f : .64f;
            var focal = anchor.Lerp(Center, inward) + (Mid - _memoryHeart) * depth * (.13f + z * .31f);
            focal += Dir(i + _world * .83f) * (near ? 13 : 36);
            var alpha = formation * (near ? i < 4 ? .91f : .63f : .20f + .26f * z);
            if (_world < Inhale && view.X > .62f) alpha *= .31f;
            if (_vision == Vision.Cloud) alpha *= near ? .82f : .56f;
            var angle = (side - .5f) * (near ? .30f : 1.24f) + Mathf.Sin(_world * 1.21f + i) * .047f;
            var soul = _echoes[(i + (i / 4)) % 4];
            var unit = span / 200;
            var combat = Ease((u - .24f) / .72f);
            var impact = Ease((u - .68f) / .32f);
            var push = lane == 2 ? Ease((u - .44f) / .59f) : 0;
            var half = new Vector2(100 - push * 85, 100 + push * 22);
            var hero = new Vector2(Mathf.Sin(i + age * 7) * 54, Mathf.Cos(i + age * 4) * 39) * (1 - combat * .87f);
            if (lane <= 1) hero.Y += combat * 74;
            else hero *= 1 - impact;
            var split = crack >= 0;
            var now = split ? new Vector2(0, lane <= 1 ? 76 : 0) : hero;
            var loss = Ease((crack - (lane == 3 ? .25f : .095f)) / .39f);
            var draw = alpha * (1 - loss);
            if (draw > .015f)
            {
                var drift = Dir(i + age * 67) * (impact * 2.35f + loss * 7);
                _plane = new Transform2D(angle, Vector2.One * unit * (.70f + .30f * formation), 0, focal + drift);
                c.DrawSetTransformMatrix(_plane);
                var rect = new Rect2(-half, half * 2);
                var edge = near ? new Color("74d99c") : new Color("47b68e");
                var shift = new Vector2(8 * Mathf.Sin(age * 2.6f + i), 5 * Mathf.Cos(age * 3.1f + i));
                c.DrawRect(new Rect2(rect.Position + shift, rect.Size), A(Berry, draw * .46f), false, 2.4f);
                c.DrawRect(new Rect2(rect.Position - shift, rect.Size), A(Sea, draw * .31f), false, 2.8f);
                c.DrawRect(rect, A(Ink, draw * (near ? .79f : .44f)));
                c.DrawRect(rect, A(edge, draw * .82f), false, near ? 4.7f : 5.7f);
                if (lane == 1) Hail(c, i, age, draw, near);
                if (lane == 2) Knot(c, half, age, draw, false);
                var tear = lane == 3 ? Ease((crack + .14f) / .42f) * 64 : 0;
                var size = new Vector2(37 * (1 - push * .55f), 34 * (1 + push * .44f));
                if (lane != 3) DrawEcho(c, soul, now, size, draw, split, tear);
                if (lane == 0)
                {
                    var y = Mathf.Lerp(-108, 76, impact);
                    GhostHand(c, new Vector2(-4, y - 15), .085f, 1.04f, draw, near);
                }
                else if (lane == 2) Knot(c, half, age, draw, true);
                else if (lane == 3)
                {
                    var gap = 131 - 69 * combat + tear;
                    var grip = now.Y * (1 - impact);
                    GhostHand(c, new Vector2(-gap, 4 + grip), -.19f, .71f, draw, near);
                    GhostHand(c, new Vector2(gap, -4 + grip), Mathf.Pi - .19f, .71f, draw, near);
                    DrawEcho(c, soul, now, size, draw, split, tear);
                }
                if (split)
                {
                    var spark = 1 - Ease(crack / .31f);
                    Light(c, now, 107, A(soul.Light, draw * spark));
                    Star(c, now, 43 * spark, A(Ivory, draw * spark));
                }
                c.DrawSetTransform(Vector2.Zero);
            }
            var fly = crack - (lane == 3 ? .185f : 0);
            if (fly > .055f) Absorb(c, i, soul, focal + now.Rotated(angle) * unit, span, fly, alpha);
        }
    }

    private void DrawEcho(Node2D c, Echo soul, Vector2 p, Vector2 size, float alpha, bool broken, float tear)
    {
        var tex = broken ? soul.Split : soul.Whole;
        var tint = A(broken ? Colors.White : soul.Tint, alpha);
        if (!broken && tear <= 0 && (soul == _echoes[1] || soul == _echoes[3]))
        {
            c.DrawSetTransformMatrix(_plane * new Transform2D(Mathf.Pi / 2, p));
            var extent = new Vector2(size.Y, size.X);
            c.DrawTextureRect(tex, new Rect2(-extent / 2, extent), false, tint);
            c.DrawSetTransformMatrix(_plane);
            return;
        }
        var bounds = new Rect2(p - size / 2, size);
        if (tear > 0)
        {
            var region = tex.GetSize();
            for (int i = 0; i < 2; i++)
            {
                var x = i * .5f;
                var r = new Rect2(bounds.Position + Right * (size.X * x + (i == 0 ? -tear : tear)), size * new Vector2(.5f, 1));
                var source = new Rect2(Right * region.X * x, region * new Vector2(.5f, 1));
                c.DrawTextureRectRegion(tex, r, source, tint);
            }
            return;
        }
        c.DrawTextureRect(tex, new Rect2(bounds.Position + Right * 5, bounds.Size), false, A(tint, .21f));
        c.DrawTextureRect(tex, bounds, false, tint);
    }

    private void Hail(Node2D c, int id, float age, float alpha, bool near)
    {
        for (int j = 0; j < (near ? 16 : 7); j++)
        {
            var f = Mathf.PosMod(age * (1.9f + Hash(j, id) * .79f) + Hash(id, j), 1);
            var p = new Vector2((j % 5 - 2) * 37, -94 + 181 * f);
            Line(c, p, p - Down * Mathf.Min(28, f * 174), A(Sea, alpha * .67f), 1.6f);
            if (near) Text(c, p, Word(17 * id + j + (int)(age * 2)), 15, A(Ivory, alpha), 39);
            else c.DrawRect(new Rect2(p - new Vector2(11, 5), new Vector2(22, 10)), A(Ivory, alpha));
        }
    }

    private static void Knot(Node2D c, Vector2 half, float age, float alpha, bool front)
    {
        for (int j = 0; j < 3; j++)
        {
            var a = new Vector2(-half.X - 7, (j - 1) * 35);
            var b = new Vector2(half.X + 7, (j - 1) * 35 - 24);
            var prev = a;
            for (int k = 1; k <= 12; k++)
            {
                var v = k / 12f;
                var pt = a.Lerp(b, v) + Down * Mathf.Sin(Mathf.Pi * v) * (front ? 1 : -1) * (14 + 4 * Mathf.Sin(age * 6 + j));
                if (front || k < 2 || k > 10)
                {
                    Line(c, prev, pt, A(Cut, alpha), 12);
                    Line(c, prev, pt, A(new Color("98969e"), alpha * .90f), 7);
                }
                prev = pt;
            }
        }
    }

    // Articulated silhouettes in the distant windows. The hand in the real
    // field comes from the live skeleton, including both joints of each digit.
    private void GhostHand(Node2D c, Vector2 edge, float angle, float scale, float alpha, bool detail)
    {
        var axis = Dir(angle) * scale;
        var normal = axis.Rotated(Mathf.Pi / 2);
        Vector2 At(float x, float y) => edge + axis * x + normal * y;
        var skin = A(new Color("837a8d"), alpha * .96f);
        var ridge = A(new Color("b0a7b3"), alpha * .92f);
        var arm = At(-77, 0);
        var prev = arm;
        for (int j = 1; j <= 12; j++)
        {
            var next = arm - axis * j * 16 + normal * Mathf.Sin(j * .23f + _world * 3) * j * 1.67f;
            Line(c, prev, next, A(new Color("878093"), alpha * (1 - j / 13f)), scale * (19 - j * .78f));
            prev = next;
        }
        if (_shadowHand != null)
        {
            c.DrawSetTransformMatrix(_plane * new Transform2D(angle, Vector2.One * scale, 0, edge));
            c.DrawTextureRect(_shadowHand, new Rect2(-107, -62, 219, 126), false, A(new Color("d7d2ef"), alpha));
            c.DrawSetTransformMatrix(_plane);
            return;
        }
        c.DrawColoredPolygon([At(-99, -9), At(-58, -24), At(-15, -21), At(-11, 14), At(-58, 24), At(-91, 10)], skin);
        for (int j = 0; j < 4; j++)
        {
            var y = (j - 1.5f) * 10;
            var a = At(-22, y);
            var b = At(24, y * 1.12f);
            var tip = At(69 - (j == 0 ? 13 : j == 3 ? 8 : 0), y * 1.06f + 4);
            Line(c, a, b, skin, 11 * scale);
            Line(c, b, tip, skin, 10 * scale);
            c.DrawCircle(tip, 5 * scale, skin);
            if (detail) Line(c, a - normal * 3, tip - normal * 3, ridge, 1.7f * scale);
        }
        Line(c, At(-61, -14), At(-37, -34), skin, 14 * scale);
        Line(c, At(-37, -34), At(-5, -33), skin, 12 * scale);
        if (detail) Line(c, At(-72, 10), At(-27, 4), ridge, 2 * scale);
    }

    private void Absorb(Node2D c, int index, Echo soul, Vector2 point, float span, float age, float alpha)
    {
        var count = index < 8 ? 13 : 5;
        for (int i = 0; i < count; i++)
        {
            int k = index * 37 + i;
            var power = Hash(k, 47);
            var hand = k % 6;
            var t = Sat((Mathf.Min(age - .20f, _world - 7.03f) - power * .47f) / 1.07f);
            if (t >= 1) continue;
            var launch = Dir(i * 2.4f + index);
            var radius = span * (.21f + .46f * Hash(k, 19));
            var hold = point + launch * radius * Ease(age / .69f) + Dir(_world * 1.7f + k) * 18;
            var p = hold;
            var warm = soul.Light.Lerp(Ivory, t * .66f);
            if (t > 0)
            {
                var b = _palms[hand];
                var axis = b - hold;
                var ctrl = hold + axis * .38f + axis.Orthogonal() * (power - .5f) * .60f;
                var e = t * t * (1.75f - .75f * t);
                p = hold.BezierInterpolate(ctrl, b - Down * 106, b, e);
                var tail = hold.BezierInterpolate(ctrl, b - Down * 106, b, Sat(e - .047f));
                Line(c, tail, p, A(warm, alpha * .84f), index < 8 ? 2.5f : 1.25f);
                if (t > .78f) Light(c, p, 34, A(warm, alpha));
            }
            else if (age < .3f) p = point.Lerp(hold, Ease(age / .30f));
            var piece = (index < 8 ? 14 : 7) * (.68f + power * .54f);
            var tex = soul.Shards[k % 4];
            c.DrawSetTransform(p, age * (3 + power * 7) + k);
            c.DrawTextureRect(tex, new Rect2(-Vector2.One * piece / 2, Vector2.One * piece), false, A(Colors.White, alpha));
            c.DrawSetTransform(Vector2.Zero);
        }
    }
}
