using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private Texture2D? _shadowHand;
    private Transform2D _plane;
    private static readonly Vector2[] Windows = [
        new(.23f,.27f), new(.766f,.286f), new(.26f,.718f), new(.76f,.69f),
        new(.099f,.517f), new(.901f,.542f), new(.50f,.151f), new(.495f,.86f)];
    private static readonly float[] Deaths =
    [
        KnowledgeSutra.First + 1.55f, KnowledgeSutra.First + 5.55f, KnowledgeSutra.First + 9.55f,
        KnowledgeSutra.First + 11.55f, KnowledgeSutra.First + 3.55f, KnowledgeSutra.First + 7.55f,
        KnowledgeSutra.First + 6.87f, KnowledgeSutra.First + 12.02f
    ];

    private void LostFrames(Node2D c)
    {
        if (_world < Inhale || _world > KnowledgeSutra.Burst + .98f) return;
        for (int i = 79; i >= 0; i--)
        {
            bool near = i < Windows.Length, feature = i < 6;
            float z = Hash(i, 39), tilt = Hash(i, 67), side = Hash(i, 18);
            int lane = i % _echoes.Count;
            float until = near ? Deaths[i] : KnowledgeSutra.First + 1.39f + z * (KnowledgeSutra.Hold - KnowledgeSutra.First - 2.52f);
            float length = near ? 2.54f + tilt * .61f : 1.04f + tilt * 1.65f;
            float born = Math.Max(.035f, until - length);
            float age = _world - born;
            if (age < 0) continue;
            float crack = _world - until;
            float u = Sat(age / (until - born));
            float span = (near ? i < 4 ? 254 : feature ? 205 : 130 : 38 + 96 * Hash(i, 68)) * Screen.Y / 1080;
            var view = near ? Windows[i] : new Vector2(((i % 10) + side) / 10f, ((i - 8) / 10 + tilt) / 7.67f);
            var anchor = view * Screen;
            if (!near && Math.Abs(view.X - .5f) < .14f && Math.Abs(view.Y - .5f) < .24f) continue;
            float formation = Ease(age / .46f);
            float inward = (1 - formation) * (near ? .31f : .13f);
            float depth = near ? .38f : .64f;
            var focal = anchor.Lerp(Center, inward) + (Mid - _memoryHeart) * depth * (.13f + z * .31f);
            focal += Dir(i + _world * .83f) * (near ? 13 : 36);
            float alpha = formation * (feature ? .95f : near ? .62f : .16f + .22f * z);
            if (view.X > .62f) alpha *= .31f + .69f * Ease((_world - Inhale + .38f) / .48f);
            float behindCloud = Ease((_world - Inhale + .14f) / .36f) *
                (1 - Ease((_world - Inhale - CloudSeconds + .44f) / .79f));
            alpha *= 1 - behindCloud * (feature ? .11f : .50f);
            if (i == 0)
            {
                float space = 1 - Ease((_world - 3.19f) / .83f);
                focal += new Vector2(-169, -55) * space;
                alpha *= 1 - .61f * space;
            }
            float angle = (side - .5f) * (near ? .24f : 1.24f) + Mathf.Sin(_world * 1.21f + i) * .047f;
            var soul = _echoes[lane];
            var point = LastStand(lane, i, age, crack, u);
            float unit = span / 200;
            float loss = Ease((crack - (lane == 3 ? .23f : .068f)) / .36f);
            float draw = alpha * (1 - loss);
            if (draw > .012f)
            {
                float jolt = crack >= 0 ? 6 * (1 - Ease(crack / .19f)) : 0;
                var drift = Dir(i + age * 67) * (jolt + loss * 3);
                _plane = new Transform2D(angle, Vector2.One * unit * (.70f + .30f * formation), 0, focal + drift);
                c.DrawSetTransformMatrix(_plane);
                float squeeze = lane == 2 ? Ease((u - .44f) / .56f) : 0;
                float chop = lane == 0 ? Mathf.Pow(Sat(1 + crack / .113f), 2.21f) : 0;
                var rect = new Rect2(-100 + squeeze * 92, -100 + 195 * chop - 19 * squeeze,
                    200 - squeeze * 184, 200 - 195 * chop + 38 * squeeze);
                var edge = near ? new Color("74d99c") : new Color("47b68e");
                var shift = new Vector2(6 * Mathf.Sin(age * 2.6f + i), 4 * Mathf.Cos(age * 3.1f + i)) * (1 - chop);
                c.DrawRect(new Rect2(rect.Position + shift, rect.Size), A(Berry, draw * .40f), false, 2.4f);
                c.DrawRect(new Rect2(rect.Position - shift, rect.Size), A(Sea, draw * .26f), false, 2.8f);
                c.DrawRect(rect, A(Ink, draw * (near ? .92f : .48f)));
                c.DrawRect(rect, A(edge.Lerp(Ivory, chop), draw * .87f), false, near ? 4.7f : 5.7f);
                if (lane == 2) Knot(c, rect.Size / 2, age, draw, false);
                if (crack < 0 && lane != 3)
                {
                    float crush = lane switch
                    {
                        1 => .48f * Ease((u - .74f) / .26f),
                        2 => .55f * Ease((squeeze - .78f) / .22f),
                        _ => 0
                    };
                    Heart(c, lane, point, draw, 1, crush);
                }
                switch (lane)
                {
                    case 0: Guillotine(c, rect.Position.Y, crack, draw, near); break;
                    case 1: Hail(c, i, u, draw, near); break;
                    case 2: Knot(c, rect.Size / 2, age, draw, true); break;
                    case 3: Snap(c, point, u, crack, draw, near); break;
                    case 4: BreakShield(c, point, u, crack, draw, near); break;
                    case 5: Invert(c, u, draw, near); break;
                }
                if (crack >= 0)
                {
                    float spark = 1 - Ease(crack / .22f);
                    Light(c, point, 91, A(soul.Light, draw * spark));
                    Star(c, point, (lane == 3 ? 17 : 38) * spark, A(Ivory, draw * spark));
                }
                c.DrawSetTransform(Vector2.Zero);
            }
            if (crack >= 0) Absorb(c, i, soul, focal + point.Rotated(angle) * unit, span, crack, alpha);
        }
    }

    private static Vector2 LastStand(int lane, int i, float age, float crack, float u)
    {
        var running = new Vector2(Mathf.Sin(i + age * 7) * 55, Mathf.Cos(i + age * 4) * 39);
        return lane switch
        {
            0 => running.Lerp(new Vector2(43 * Mathf.Sin(age * 13) * Sat(-crack * 2.3f), 82), Ease(u * 1.42f)),
            1 => running.Lerp(new Vector2(0, 60 + Ease((u - .46f) * 2) * 29), Ease((u - .09f) / .42f)),
            2 => running * (1 - Ease((u - .22f) / .72f)),
            3 => running * (1 - Ease((u - .19f) / .41f)),
            4 => running.Lerp(new Vector2(-17, 0), Ease(u * 2.5f)),
            _ => new Vector2(61 * Mathf.Sin(age * 5) * (1 - Ease((u - .36f) / .49f)),
                79 - 82 * Mathf.Abs(Mathf.Sin(3.2f * Mathf.Pi * u)) * (1 - Ease((u - .54f) / .28f))
                - 139 * Mathf.Pow(Sat((u - .82f) / .18f), 2))
        };
    }

    private void Heart(Node2D c, int lane, Vector2 at, float alpha, float scale, float crush = 0)
    {
        var soul = _echoes[lane];
        var size = soul.Whole.GetSize();
        size *= 38 * scale / size.Y;
        var squeeze = lane == 2 ? new Vector2(1 - crush, 1 + .26f * crush) : new Vector2(1, 1 - crush);
        float angle = lane is 1 or 3 ? Mathf.Pi / 2 : 0;
        c.DrawSetTransformMatrix(_plane * new Transform2D(0, squeeze, 0, at) * new Transform2D(angle, Vector2.Zero));
        c.DrawTextureRect(soul.Whole, new Rect2(-size / 2, size), false, A(soul.Tint, alpha));
        c.DrawSetTransformMatrix(_plane);
    }

    private void Absorb(Node2D c, int index, Echo soul, Vector2 point, float span, float age, float alpha)
    {
        bool slap = index % 6 == 0;
        var count = index < 8 ? slap ? 19 : 14 : 5;
        for (int i = 0; i < count; i++)
        {
            int k = index * 37 + i;
            var power = Hash(k, 47);
            var hand = k % 6;
            var t = Sat((Mathf.Min(age - .20f, _world - (KnowledgeSutra.Hold - .92f)) - power * .47f) / 1.07f);
            if (t >= 1) continue;
            var launch = Dir(i * 2.4f + index);
            var radius = span * (.21f + .46f * Hash(k, 19));
            float jump = 1 - Mathf.Pow(1 - Sat(age / (slap ? .36f : .52f)), 3);
            if (slap) launch = new Vector2(launch.X * 1.22f, -Mathf.Abs(launch.Y) * .83f);
            var hold = point + (launch * radius + Dir(_world * 1.7f + k) * 17) * jump;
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
            var piece = (index < 8 ? 15 : 7) * (.68f + power * .54f);
            var tex = soul.Shards[k % 4];
            c.DrawSetTransform(p, age * (3 + power * 7) + k);
            c.DrawTextureRect(tex, new Rect2(-Vector2.One * piece / 2, Vector2.One * piece), false, A(Colors.White, alpha));
            c.DrawSetTransform(Vector2.Zero);
        }
    }
}
