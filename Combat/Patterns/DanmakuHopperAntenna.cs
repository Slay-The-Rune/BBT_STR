using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperAntenna : IDisposable
{
    private const string AtlasPath = "res://animations/monsters/thieving_hopper/thievinghopper.png";
    internal static readonly Color Gold = new("fff19b");
    internal static readonly Color Ink = new("181914");
    internal static readonly Color Leaf = new("86c957");
    private static Shader? _tint;
    internal static ShaderMaterial? Skin(MegaSprite? spine) =>
        _tint != null && spine?.GetNormalMaterial() is ShaderMaterial skin && skin.Shader == _tint ? skin : null;
    private static Texture2D? _openPincer;
    private static Texture2D? _closedPincer;
    private readonly Line2D _edge;
    private readonly Line2D _line;
    private readonly Sprite2D _pincer;

    internal DanmakuHopperAntenna(Node2D layer)
    {
        LoadPincers();
        _edge = new Line2D
        {
            Width = 4.8f,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            DefaultColor = Ink,
            Antialiased = true,
        };
        _line = new Line2D { Width = 3f, DefaultColor = Gold, Antialiased = true };
        _pincer = new Sprite2D { Scale = Vector2.One * 1.25f };
        layer.AddChild(_edge);
        _edge.AddChild(_line);
        _edge.AddChild(_pincer);
        _line.Draw += DrawJoints;
    }

    // The native antennae are black. Multiplying the slot colour cannot lighten them.
    // Limit the tint to the two feelers, extension and pincers on the native atlas.
    internal static void Tint(MegaSprite spine)
    {
        if (spine.GetNormalMaterial() != null || GD.Load<Texture2D>(AtlasPath)?.GetSize() != new Vector2(1269, 269))
            return;
        _tint ??= new Shader { Code = """
            shader_type canvas_item;
            uniform bool extend_left = false;
            uniform bool extend_right = false;
            varying vec4 tint;
            void vertex() { tint = COLOR; }
            bool inside(vec2 p, vec4 r) {
                return all(greaterThanEqual(p, r.xy)) && all(lessThan(p, r.zw));
            }
            void fragment() {
                vec2 p = UV * vec2(1269., 269.);
                // Native slots "antennae 1" and "antennae 2" belong to antenna_r and antenna_l.
                bool right = inside(p, vec4(1109.,177.,1209.,222.));
                bool left = inside(p, vec4(1163.,86.,1214.,175.));
                if ((right && extend_right) || (left && extend_left)) {
                    COLOR.a = 0.;
                } else if (right || left
                    || inside(p, vec4(2.,259.,681.,267.)) || inside(p, vec4(1075.,177.,1091.,183.))
                    || inside(p, vec4(931.,2.,947.,13.))) {
                    float band = fract((p.x + p.y * 0.63) / 15.);
                    vec3 gold = vec3(1.,.945,.61);
                    vec3 mark = band < .08 ? vec3(.09,.10,.08) : vec3(.52,.79,.34);
                    COLOR.rgb = tint.rgb * mix(mark, gold, smoothstep(.19,.24,band));
                }
            }
            """ };
        spine.SetNormalMaterial(new ShaderMaterial { Shader = _tint });
    }

    private void DrawJoints()
    {
        for (var i = 3; i < _line.GetPointCount(); i += 4)
            _line.DrawCircle(_line.GetPointPosition(i), 1.8f, Leaf);
    }

    private static Vector2 Trace(Vector2 root, Vector2 tip, float time, float t)
    {
        var chord = tip - root;
        var along = chord.Normalized();
        var side = along.Orthogonal();
        var bend = Mathf.Min(chord.Length() * 0.33f, 108f);
        var first = root + chord * 0.24f + side * (Mathf.Sin(time * 7f) * bend);
        var second = root + chord * 0.76f - side * (Mathf.Cos(time * 9f) * bend);
        return root.BezierInterpolate(first, second, tip, t);
    }

    internal void SetPose(Vector2 root, Vector2 tip, float time, bool grabbing = false)
    {
        var points = new Vector2[25];
        for (var i = 0; i < points.Length; i++)
            points[i] = Trace(root, tip, time, i / (float)(points.Length - 1));

        _edge.Points = points;
        _line.Points = points;
        _pincer.Texture = grabbing ? _closedPincer : _openPincer;
        _pincer.Position = tip;
        _pincer.Rotation = (tip - points[^2]).Angle();
        _pincer.Visible = root.DistanceSquaredTo(tip) > 9f;
    }

    private static void LoadPincers()
    {
        if (_openPincer != null || GD.Load<Texture2D>(AtlasPath) is not { } texture)
            return;

        using var source = texture.GetImage();
        if (source == null || source.GetWidth() < 1091 || source.GetHeight() < 183)
            return;

        using var open = source.GetRegion(new Rect2I(1075, 177, 16, 6));
        using var closed = source.GetRegion(new Rect2I(931, 2, 16, 11));
        open.Rotate90(ClockDirection.Clockwise);
        closed.Rotate90(ClockDirection.Clockwise);
        _openPincer = TintPincer(open);
        _closedPincer = TintPincer(closed);
    }

    private static Texture2D TintPincer(Image image)
    {
        for (var y = 0; y < image.GetHeight(); ++y)
        for (var x = 0; x < image.GetWidth(); ++x)
            image.SetPixel(x, y, new Color(y < 2 ? Leaf : Gold, image.GetPixel(x, y).A));
        return ImageTexture.CreateFromImage(image);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_edge))
        {
            _edge.Hide();
            _edge.QueueFree();
        }
    }
}
