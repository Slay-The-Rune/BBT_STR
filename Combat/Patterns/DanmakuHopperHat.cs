using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperHat
{
    private const string Resource = "BBT_STR/images/danmaku/vfx/hopper_top_hat.png";
    private static readonly Color Edge = new("c6cdea");
    private static readonly Vector2[] Rim = Enumerable.Range(0, 8)
        .Select(i => Vector2.FromAngle(Mathf.Tau * i / 8) * 1.55f).ToArray();
    private static readonly (Texture2D Hat, Texture2D Mask) Textures = Load();
    private readonly Node2D _hat = new() { TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
    private readonly float _width;
    private readonly Vector2 _size;
    private float _lift;
    private Color? _ribbon;

    internal Vector2 Position
    {
        get => _hat.Position;
        set
        {
            _hat.Position = value;
            _hat.QueueRedraw();
        }
    }

    internal DanmakuHopperHat(Control portal, Vector2 position)
    {
        _width = portal.Size.X;
        _size = Textures.Hat.GetSize() * (96f / Textures.Hat.GetWidth());
        Position = position;
        _hat.Draw += Paint;
        portal.AddChild(_hat);
    }

    private static (Texture2D, Texture2D) Load()
    {
        using var stream = typeof(DanmakuHopperHat).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"Missing embedded resource {Resource}");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var source = new Image();
        if (source.LoadPngFromBuffer(bytes) != Error.Ok)
            throw new InvalidOperationException($"Cannot load {Resource}");

        using var crop = source.GetRegion(source.GetUsedRect());
        crop.Convert(Image.Format.Rgba8);
        crop.Resize(192, Mathf.RoundToInt(192f * crop.GetHeight() / crop.GetWidth()), Image.Interpolation.Lanczos);
        var maskBytes = crop.GetData();
        for (var i = 0; i < maskBytes.Length; i += 4)
            maskBytes[i] = maskBytes[i + 1] = maskBytes[i + 2] = 255;
        using var mask = Image.CreateFromData(crop.GetWidth(), crop.GetHeight(), false, Image.Format.Rgba8, maskBytes);
        crop.GenerateMipmaps();
        mask.GenerateMipmaps();
        return (ImageTexture.CreateFromImage(crop), ImageTexture.CreateFromImage(mask));
    }

    internal void SetPose(float lift, Color? ribbon = null)
    {
        _lift = lift;
        _ribbon = ribbon;
        _hat.QueueRedraw();
    }

    private void Paint()
    {
        PaintAt(0f);
        // The portal clips both images at the exact same edge, including the rim.
        if (Position.X < _size.X * 0.5f + 3f)
            PaintAt(_width);
        if (Position.X > _width - _size.X * 0.5f - 3f)
            PaintAt(-_width);
    }

    private void PaintAt(float offset)
    {
        _hat.DrawSetTransform(new Vector2(offset, -_lift), -_lift * 0.002f);
        var topLeft = -_size * 0.5f;
        foreach (var delta in Rim)
            _hat.DrawTextureRect(Textures.Mask, new Rect2(topLeft + delta, _size), false, _ribbon ?? Edge);
        _hat.DrawTextureRect(Textures.Hat, new Rect2(topLeft, _size), false, new Color(1.55f, 1.55f, 1.55f));
        if (_ribbon is { } selected)
        {
            _hat.DrawArc(Vector2.Zero, 55, 0.65f, Mathf.Pi - 0.65f, 28, selected, 3f, true);
            _hat.DrawColoredPolygon([new(-9, -64), new(9, -64), new(0, -53)], selected);
        }
    }
}
