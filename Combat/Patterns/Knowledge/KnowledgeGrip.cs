using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private Texture2D? _pinch;
    private readonly Vector2[] _forearm = new Vector2[34], _groove = new Vector2[17];
    private readonly Color[] _tones = new Color[34], _veins = new Color[17];

    private void GhostHand(Node2D c, Vector2 wrist, float angle, float scale, float alpha,
        bool mirror, bool detail, bool pinch = false)
    {
        var palm = pinch ? _pinch ?? _shadowHand : _shadowHand;
        if (palm == null) return;
        var basis = new Transform2D(angle, new Vector2(mirror ? -scale : scale, scale), 0, wrist);
        c.DrawSetTransformMatrix(_plane * basis);
        // Trace the two sides of one flexing forearm. The first tangent enters
        // the wrist, the last fades away outside the window.
        var start = new Vector2(11, 0);
        var a = new Vector2(-73, 1);
        var b = new Vector2(-126, 48 + 23 * Mathf.Sin(_world * 2.4f + wrist.Y * .012f));
        var end = new Vector2(-212, -25 + 41 * Mathf.Cos(_world * 2.7f));
        for (int j = 0; j <= 16; j++)
        {
            float u = j / 16f;
            var center = start.BezierInterpolate(a, b, end, u);
            var n = start.BezierDerivative(a, b, end, u).Normalized().Orthogonal();
            float radius = 8.6f - 3.6f * u + 2.4f * Mathf.Cos(7 * u);
            float strength = alpha * (1 - Ease((u - .18f) / .81f));
            _forearm[j] = center - n * radius;
            _forearm[33 - j] = center + n * radius;
            _tones[j] = A(new Color("746e83"), strength);
            _tones[33 - j] = A(new Color("383545"), strength);
            _groove[j] = center - n * radius * .57f;
            _veins[j] = A(new Color("b0a7b3"), strength * .43f);
        }
        c.DrawPolygon(_forearm, _tones);
        if (detail) c.DrawPolylineColors(_groove, _veins, 1.4f, true);
        c.DrawTextureRect(palm, new Rect2(-36, -115.2f, 264, 230.4f), false, A(new Color("e4deef"), alpha));
        c.DrawSetTransformMatrix(_plane);
    }

    private readonly Vector2[] _cord = new Vector2[27], _ridge = new Vector2[27];

    private void Knot(Node2D c, Vector2 half, float age, float alpha, bool front)
    {
        float depth = front ? 1 : -1;
        float x = half.X + 8;
        var shade = front ? new Color("787483") : new Color("393446");
        for (int j = 0; j < 3; j++)
        {
            float y = (j - 1) * 37 + (front ? 0 : -18.5f);
            for (int k = 0; k < _cord.Length; k++)
            {
                var t = (k / 26f - .5f) * Mathf.Pi;
                var point = new Vector2(x * Mathf.Sin(t), y + depth * 18.5f * t / Mathf.Pi +
                    depth * Mathf.Cos(t) * (11 + 4 * Mathf.Sin(age * 5 + j)));
                _cord[k] = point;
                _ridge[k] = point - Down * 2;
            }
            c.DrawPolyline(_cord, A(Cut, alpha), 13, true);
            c.DrawPolyline(_cord, A(shade, alpha), 9, true);
            if (!front) continue;
            c.DrawPolyline(_ridge, A(new Color("aaa4b2"), alpha * .81f), 1.7f, true);
            c.DrawCircle(_cord[0], 4.5f, A(shade, alpha));
            c.DrawCircle(_cord[^1], 4.5f, A(shade, alpha));
        }
    }

    private void Snap(Node2D c, Vector2 p, float u, float dt, float alpha, bool detail)
    {
        float meet = Ease((u - .31f) / .29f);
        float lever = Ease((dt + .82f) / .64f);
        float shake = Mathf.Sin(dt * 72) * Ease((dt + .31f) / .14f) * (1 - Ease((dt + .084f) / .041f));
        float kick = 1 - Mathf.Pow(1 - Sat(dt / .16f), 3);
        float hinge = -.22f + .38f * lever + .017f * shake + .38f * kick;
        var center = p + Down * (lever * 7 - shake);
        var soul = _echoes[3];
        for (int side = -1; side <= 1; side += 2)
        {
            var grip = center + new Vector2(side * (10 + 92 * (1 - meet) + kick * 51), -kick * 18);
            var dir = new Vector2(-side * Mathf.Cos(hinge), Mathf.Sin(hinge));
            var wrist = grip - dir * 138 - new Vector2(side * Mathf.Sin(hinge), Mathf.Cos(hinge)) * 18;
            GhostHand(c, wrist, -side * hinge, .90f, alpha * Ease(u * 5), side > 0, detail, true);
        }
        if (dt < 0)
        {
            Heart(c, 3, center, alpha, 1);
            if (dt > -.154f)
                c.DrawPolyline([center + new Vector2(0, -13), center + new Vector2(-5, -6),
                    center + new Vector2(3, -2), center + new Vector2(0, 3)], A(Ink, alpha), 3);
            return;
        }
        if (dt > .28f) return;
        // Hold the fracture for the contact frame. Both halves tumble as
        // rigid pieces. The cut zigzags on the sprite's pixel grid.
        var tex = soul.Split;
        var size = tex.GetSize();
        ReadOnlySpan<int> teeth = [0, -4, 0, 4, 0, -4, 0, 4];
        float visible = alpha * (1 - Ease((dt - .127f) / .146f));
        for (int side = -1; side <= 1; side += 2)
        {
            var piece = center + new Vector2(side * (3 + kick * 50), -kick * 20 + 190 * dt * dt);
            c.DrawSetTransformMatrix(_plane * new Transform2D(-side * (.2f + kick * .86f), piece));
            for (int i = 0; i < teeth.Length; i++)
            {
                float y = size.Y * i / teeth.Length;
                float mid = size.X * .5f + teeth[i];
                var region = new Rect2(side < 0 ? 0 : mid, y, side < 0 ? mid : size.X - mid, size.Y / teeth.Length);
                var rect = new Rect2(region.Position - size / 2, region.Size);
                c.DrawTextureRectRegion(tex, rect, region, A(Colors.White, visible));
                float edge = mid - size.X * .5f;
                if (detail && i is > 0 and < 6)
                    Line(c, new Vector2(edge, rect.Position.Y), new Vector2(edge, rect.End.Y), A(Gold, visible), 2);
            }
            c.DrawSetTransformMatrix(_plane);
        }
    }
}
