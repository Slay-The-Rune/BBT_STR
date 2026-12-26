using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>The reaching hand and its lock share the same projection. Only the
/// edge is above the stop wave, leaving the sculpture in the frozen scene.</summary>
internal sealed class KnowledgeGrasp
{
    private const string Path = "res://BBT_STR/images/danmaku/knowledge/grasp.png";
    private const int Columns = 5, Rows = 4;
    private static readonly Vector2 Pivot = new(350, 354);
    private readonly Sprite2D _hand, _edge;
    private readonly ShaderMaterial _skin, _light;
    private bool _onStage;
    private float _pulse;

    internal static KnowledgeGrasp? Create(Node room) =>
        ResourceLoader.Exists(Path) && GD.Load<Texture2D>(Path) is { } texture
            ? new KnowledgeGrasp(room, texture) : null;

    private KnowledgeGrasp(Node room, Texture2D texture)
    {
        Sprite2D Layer(string name, int order, ShaderMaterial material) => new()
        {
            Name = name, ZAsRelative = false, ZIndex = order, Visible = false,
            Texture = texture, Centered = false, Offset = -Pivot,
            Hframes = Columns, Vframes = Rows, Material = material,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear
        };

        _skin = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Palm } };
        _light = new ShaderMaterial { Shader = new Shader { Code = KnowledgeFire.Contour } };
        _hand = Layer("ReachingHand", 56, _skin);
        _edge = Layer("CyanContour", 190, _light);
        _hand.AddChild(_edge);
        room.AddChild(_hand);
        // Upload the texture and compile the material during the unfolding.
        // Zero rise keeps the palm transparent until its first true pose.
        _hand.Scale = Vector2.One * .05f;
        _hand.Show();
    }

    internal void Reach(Vector2 at, Vector2 soul, float rise, float curl, bool behind)
    {
        _onStage = rise > 0;
        _hand.Visible = _onStage;
        if (!_onStage) return;
        _hand.Frame = Mathf.RoundToInt((Columns * Rows - 1) * curl);
        _hand.Position = at;
        _hand.Rotation = -.16f * (1 - rise) + .065f * (1 - curl);
        _hand.Scale = Vector2.One * (.82f + .20f * rise + .13f * curl);
        _hand.ZIndex = behind ? 56 : 64;
        _skin.SetShaderParameter("rise", rise);
        _skin.SetShaderParameter("heart", _hand.Transform.AffineInverse() * soul);
    }

    internal void Lock(float dt, bool active, bool aiming)
    {
        if (!GodotObject.IsInstanceValid(_edge)) return;
        _edge.Visible = active;
        if (!active) return;
        _edge.Frame = _hand.Frame;
        _pulse = Mathf.PosMod(_pulse + dt * 5, Mathf.Tau);
        _light.SetShaderParameter("power", aiming ? 1f : .45f + .19f * Mathf.Sin(_pulse));
    }

    internal void Burn(float progress) => _skin.SetShaderParameter("burn", progress);

    internal void Cover(bool covered)
    {
        if (GodotObject.IsInstanceValid(_hand)) _hand.Visible = _onStage && !covered;
    }

    internal void Remove()
    {
        if (!GodotObject.IsInstanceValid(_hand)) return;
        _hand.Hide();
        _hand.QueueFree();
    }
}
