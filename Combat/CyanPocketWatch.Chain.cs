using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanPocketWatch
{
    // Each oval passes over the next on one side and under it on the other.
    // The halves share one mipmapped texture, with opposite drawing orders.
    private const int ChainCount = 24, LinkWidth = 68, LinkHeight = 92;
    private static readonly Lazy<ImageTexture> LinkMetal = new(MakeLinkMetal);
    private readonly (Sprite2D Back, Sprite2D Front)[] _chainLinks =
        new (Sprite2D, Sprite2D)[ChainCount];

    private void BuildChain(Node2D parent)
    {
        Sprite2D Half(bool left)
        {
            var half = LinkWidth / 2;
            var side = new Sprite2D
            {
                Texture = LinkMetal.Value,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                Centered = false, RegionEnabled = true,
                RegionRect = new Rect2(left ? 0 : half, 0, half, LinkHeight),
                Offset = new Vector2(left ? -half : 0, -LinkHeight / 2),
            };
            parent.AddChild(side);
            return side;
        }

        for (var i = 0; i < ChainCount; i++) _chainLinks[i].Back = Half((i & 1) != 0);
        for (var i = ChainCount - 1; i >= 0; i--) _chainLinks[i].Front = Half((i & 1) == 0);
    }

    private void TickChain(Vector2 pivot, Vector2 anchor, float radius, float swing, float velocity, float seconds)
    {
        var axis = (pivot - anchor).Normalized();
        // On narrow practice canvases the mathematical pivot can be below the bow.
        if (axis.Y > -0.5f) axis = Vector2.Up.Rotated(swing);
        var across = new Vector2(-axis.Y, axis.X);
        var scale = radius / 250;
        var pitch = 24 * scale;
        var span = Mathf.Max(pitch, (anchor.Y + 0.12f * radius) / -axis.Y);
        var gravity = Mathf.Sin(swing);

        // Approximate the delayed velocity of a two-second pendulum along
        // the chain. The trailing bend survives a reversal, but vanishes at
        // both attachments. No per-frame spring integration or drift.
        Vector2 Point(float distance)
        {
            var u = Mathf.Clamp(distance / span, 0, 1);
            var delay = Mathf.Pi * (0.10f + u * 0.16f);
            var lag = velocity * Mathf.Cos(delay) + Mathf.Pi * gravity * Mathf.Sin(delay);
            var bow = Mathf.Clamp(0.067f * gravity + 0.085f * lag, -0.205f, 0.205f);
            return anchor + axis * distance + across * (4 * span * u * (1 - u) * bow);
        }

        var along = 0f;
        var from = anchor;
        for (var i = 0; i < ChainCount; i++)
        {
            var (back, front) = _chainLinks[i];
            var visible = along < span && from.Y > -pitch;
            if (back.Visible != visible) back.Visible = front.Visible = visible;
            if (!visible) continue;

            // A chord correction keeps the links seated even on the tightest bend.
            along += pitch * pitch / Mathf.Max(pitch, from.DistanceTo(Point(along + pitch)));
            var to = Point(along);
            var up = (to - from).Normalized();
            var center = from + up * (16 * scale);
            from = to;

            var phase = seconds * Mathf.Tau - i * 0.53f;
            var twist = 0.45f + 0.16f * Mathf.Sin(phase) + 0.12f * gravity;
            var face = (i & 1) == 0 ? Mathf.Cos(twist) : Mathf.Sin(twist);
            var width = 0.23f + 0.77f * face;
            var right = new Vector2(-up.Y, up.X);
            var transform = new Transform2D(right * (scale * width * 0.5f), -up * (scale * 0.5f), center);
            back.Transform = front.Transform = transform;

            // Also fade the far end if an unusually tall viewport exhausts the links.
            var fade = Mathf.SmoothStep(-0.04f, 0.59f, center.Y / radius)
                * Mathf.SmoothStep(0, 5, ChainCount - 1 - i);
            var glint = Mathf.Max(0, Mathf.Cos(phase + up.X));
            var light = (0.69f + 0.16f * face + 0.21f * glint * glint) * (0.32f + 0.68f * fade);
            front.Modulate = new Color(light, light, light, fade);
            back.Modulate = new Color(light * 0.77f, light * 0.79f, light * 0.82f, fade);
        }
    }

    private static ImageTexture MakeLinkMetal()
    {
        // Two texels per watch unit. Shade a round silver wire around a
        // capsule, leaving the oxidised edge and recessed inner bevel dark.
        using var image = Image.CreateEmpty(LinkWidth, LinkHeight, false, Image.Format.Rgba8);
        for (var y = 0; y < LinkHeight; y++)
        for (var x = 0; x < LinkWidth; x++)
        {
            var p = new Vector2(x + 0.5f - LinkWidth / 2, y + 0.5f - LinkHeight / 2) * 0.5f;
            p.Y -= Mathf.Clamp(p.Y, -6, 6);
            var d = p.Length() - 10;
            if (Mathf.Abs(d) > 5.4f) continue;
            var edge = Mathf.Abs(d);
            var side = d / 4.3f;
            var normal = p.Normalized() * side;
            var z = Mathf.Sqrt(Mathf.Max(0, 1 - side * side));
            var sheen = -0.52f * normal.X - 0.49f * normal.Y + 0.69f * z;
            var white = Mathf.Pow(Mathf.Max(0, sheen), 12);
            var reflected = Mathf.Exp(-Mathf.Abs(d - 2.9f) * 2.0f);
            var tone = (0.12f + 0.46f * z + 0.12f * sheen + 0.57f * white + 0.38f * reflected)
                * (1 - 0.48f * Mathf.SmoothStep(3.4f, 4.3f, edge));
            image.SetPixel(x, y, new Color(tone * 0.94f, tone, tone * 1.04f,
                1 - Mathf.SmoothStep(4.7f, 5.4f, edge)));
        }
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
