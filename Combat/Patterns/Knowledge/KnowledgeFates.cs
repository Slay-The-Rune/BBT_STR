using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private void Guillotine(Node2D c, float top, float dt, float alpha, bool detail)
    {
        float rise = Mathf.Sin(Mathf.Pi * Ease((dt + .55f) / .45f));
        float bounce = Mathf.Sin(Mathf.Pi * Ease(dt / .18f));
        var wrist = new Vector2(-125, top - 39 - rise * 33 - bounce * 13);
        GhostHand(c, wrist, .083f - rise * .18f, 1.53f, alpha, false, detail);
        if (dt < 0 || dt > .26f) return;
        float shock = 1 - Mathf.Pow(1 - dt / .26f, 2);
        for (int i = 0; i < (detail ? 14 : 4); i++)
        {
            var axis = new Vector2(i % 2 == 0 ? 1 : -1, -.21f * Hash(i, 3));
            var p = new Vector2(0, 100) + axis * (67 + (52 + 69 * Hash(i, 32)) * shock);
            Line(c, p, p + axis * (1 - shock) * 55, A(Ivory, (1 - shock) * alpha), 2);
        }
    }

    // Every word makes one fall and stays on its own pile. The flanks close
    // first so the last space around the yellow heart remains readable.
    private void Hail(Node2D c, int id, float u, float alpha, bool detail)
    {
        int layers = detail ? 10 : 6;
        float height = 166f / layers;
        for (int row = 0; row < layers; row++)
            for (int col = 0; col < 5; col++)
            {
                int k = col + row * 5;
                float seed = Hash(k, id);
                int side = Math.Abs(col - 2);
                float first = side == 0 ? .857f : side == 1 ? .37f : .23f;
                float settle = first + (.998f - first) * (row + seed * .67f) / layers;
                float t = (u - settle) / .153f;
                if (t <= -1) continue;
                float travel = Mathf.Pow(Sat(1 + t), 2.16f);
                float hop = t > 0 ? Mathf.Sin(Sat(t * 5) * Mathf.Pi) * 2.9f : 0;
                float floor = 99 - height * (row + .5f) + 2 * (seed - .5f);
                var p = new Vector2((col - 2) * 38 + (seed - .5f) * 3, Mathf.Lerp(-92, floor, travel) - hop);
                var shade = (k % 4) switch { 0 => Ivory, 1 => Gold, 2 => Sea, _ => Jade.Lightened(.45f) };
                var ink = shade.Lerp(new Color("73baba"), .44f * Ease(t * .7f));
                float opacity = alpha * Ease((t + 1) * 4);
                var box = new Rect2(p - new Vector2(18, height / 2), new Vector2(36, height));
                if (detail)
                {
                    bool bury = col == 2 && row < 2;
                    if (bury) opacity *= .56f + .44f * Ease((u - .91f) / .09f);
                    c.DrawRect(box, A(new Color("091722"), opacity * .86f));
                    if (t > 0) Line(c, box.Position, box.Position + Right * 36, A(ink, .41f * opacity), 1);
                    Text(c, p, Word(17 * id + k), 15, A(ink, opacity), 35);
                }
                else c.DrawRect(box.Grow(-2.8f), A(ink, opacity * .84f));
            }
    }

    // The guard gives a little on each parry. Two blocked tips rebound,
    // a third destroys the shield and the last spear reaches the green SOUL.
    private void BreakShield(Node2D c, Vector2 at, float u, float dt, float alpha, bool detail)
    {
        if (_shield == null || _spear == null) return;
        float recoil = 0;
        for (int i = 0; i < 4; i++)
        {
            float t = (u - (.40f + .20f * i)) / .185f;
            if (t < -1 || t > .83f) continue;
            bool final = i == 3;
            float x = Mathf.Lerp(117, final ? 7 : 43, Mathf.Pow(Sat(t + 1), 1.97f));
            if (t > 0 && !final)
            {
                x += 87 * t;
                recoil = Mathf.Sin(Sat(t * 3.8f) * Mathf.Pi);
            }
            float y = (i == 0 ? -12 : i == 1 ? 12 : 0) + (!final && t > 0 ? -25 * t : 0);
            float spin = final ? Mathf.Min(.52f, dt * 3) : t * 1.87f;
            var point = at + new Vector2(x, y);
            c.DrawSetTransformMatrix(_plane * new Transform2D(Mathf.Pi + Mathf.Max(0, spin), point));
            var size = _spear.GetSize() * 1.61f;
            c.DrawTextureRect(_spear, new Rect2(-size / 2, size), false, A(Colors.White, alpha));
            c.DrawSetTransformMatrix(_plane);
            if (!final && t >= 0) Star(c, at + new Vector2(35, y), 22 * (1 - Sat(t * 3)), A(Ivory, alpha));
        }
        var guard = at - Right * 6 * recoil;
        if (u < .80f)
        {
            var size = _shield.GetSize() * 1.12f;
            c.DrawTextureRect(_shield, new Rect2(guard - size / 2, size), false, A(Colors.White, alpha));
            var face = guard + Right * 35;
            var top = face - Down * 34;
            var bottom = face + Down * 34;
            c.DrawPolyline([top + new Vector2(-14, 12), top, bottom, bottom + new Vector2(-14, -12)],
                A(new Color("74dae9"), alpha), 3.6f, true);
            c.DrawLine(top, bottom, A(Ivory, alpha * (.22f + recoil * .75f)), 1.8f, true);
            if (u >= .60f && detail)
            {
                c.DrawPolyline([guard + new Vector2(35, -24), guard + new Vector2(29, -7),
                    guard + new Vector2(36, 4), guard + new Vector2(30, 12)], A(Ivory, alpha), 2.8f);
            }
        }
        else
        {
            float scatter = Ease((u - .80f) / .20f);
            for (int i = 0; i < (detail ? 13 : 4); i++)
            {
                var point = at + new Vector2(35, (i - 6) * 5) + Dir(i * 2.4f) * (scatter * (40 + 53 * Hash(i, 2)));
                Line(c, point, point + Dir(i * 2.4f + scatter * 4) * 9, A(Sea, alpha * (1 - scatter)), 3.6f);
            }
        }
    }

    private static void Invert(Node2D c, float u, float alpha, bool detail)
    {
        float spikes = Ease((u - .47f) / .24f);
        if (spikes > 0)
        {
            for (int i = 0; i < 10; i++)
            {
                var p = new Vector2(-90 + i * 20, -98);
                var tip = p + Down * (31 * spikes);
                c.DrawColoredPolygon([p - Right * 9, tip, p + Right * 9], A(new Color("93b6ef"), alpha));
                if (detail) Line(c, p - Right * 9, tip, A(Ivory, alpha), 1.8f);
            }
        }
        if (!detail) return;
        float direction = Mathf.Pi * Ease((u - .66f) / .13f);
        var force = Down.Rotated(direction);
        for (int i = 0; i < 6; i++)
        {
            var p = new Vector2(i < 3 ? -76 : 76, (i % 3 - 1) * 33);
            float gain = .38f + .5f * Sat(Mathf.Sin(i % 3 * 1.6f - u * 18));
            var tone = A(Sea, alpha * gain);
            Line(c, p - force.Orthogonal() * 8, p + force * 9, tone, 3.2f);
            Line(c, p + force.Orthogonal() * 8, p + force * 9, tone, 3.2f);
        }
    }
}
