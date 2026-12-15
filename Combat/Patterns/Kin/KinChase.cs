using Godot;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// Follow the carriers around one lap of the Overgrowth. Pan the combatants
/// and the room's own randomly selected layers, leaving the arena and HUD on
/// their original canvas. No duplicate creatures, scripts or particle systems.
/// </summary>
internal sealed class KinChase : IDisposable
{
    private readonly List<(Control Node, Vector2 Home)> _room = [];
    private readonly List<Plane> _forest = [];
    private readonly Control _scene;
    private readonly float _distance;
    internal Node2D Behind { get; } = new() { Name = "KinChase", ZIndex = -1 };
    internal float Scroll { get; private set; }

    // A spare painting travels beside each live plane. Wrap the real layer
    // while it is outside the camera. The adjoining picture stays in place
    // across the wrap, including on a frame that steps over the midpoint.
    private sealed class Plane(Control layer, Node2D extension, float width, float stretch)
    {
        private readonly Vector2 _rest = layer.Position;
        private readonly Color _light = layer.Modulate;

        internal void Pan(float progress)
        {
            var sun = KinMotion.Ease(progress, 0.03f, 0.31f) * (1 - KinMotion.Ease(progress, 0.68f, 0.98f));
            layer.Modulate = _light * Colors.White.Lerp(new Color(1.78f, 1.94f, 1.73f), sun);
            var gap = width * (stretch == 0 ? 1 : (1 + stretch) * 0.5f);
            var cycle = stretch == 0 ? width : 2 * gap;
            var lap = progress <= 0.5f ? progress : progress - 1;
            layer.Position = _rest - Vector2.Right * (cycle * lap);
            extension.Position = Vector2.Right * (lap < 0 ? -gap : gap);
            extension.Visible = progress is > 0 and < 1;
        }

        internal void Reset()
        {
            if (GodotObject.IsInstanceValid(layer))
            {
                layer.Position = _rest;
                layer.Modulate = _light;
            }
            if (!GodotObject.IsInstanceValid(extension)) return;
            extension.Hide();
            extension.QueueFree();
        }
    }

    internal KinChase(NCombatRoom room, Control arena)
    {
        _scene = room.SceneContainer;
        try
        {
            foreach (var name in new[] { "AllyContainer", "EnemyContainer", "BackCombatVfxContainer" })
                if (_scene.GetNodeOrNull<Control>(name) is { } group)
                    _room.Add((group, group.Position));

            var background = room.Background;
            var width = background?.GetNodeOrNull<Control>("Layer_00")?.GetChildOrNull<Control>(0)?.Size.X ?? 0;
            if (width < 1) width = 2764.8f;
            _distance = width * 3;
            if (background != null)
            {
                // The distant silhouettes repeat once. Middle and foreground
                // paintings extend into a progressively longer mirrored span.
                AddPlane(background, "Layer_00", width, 1);
                AddPlane(background, "Layer_01", width, 0);
                AddPlane(background, "Layer_02", width, 0);
                AddPlane(background, "Layer_03", width, 1);
                AddPlane(background, "Layer_04", width, 1.27f);
                AddPlane(background, "Foreground", width, 1.65f);
            }
            arena.AddChild(Behind);
            arena.MoveChild(Behind, 0);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void AddPlane(Control background, string name, float width, float stretch)
    {
        var layer = background.GetNodeOrNull<Control>(name);
        if (layer?.GetChildOrNull<TextureRect>(0) is not { } image) return;
        var twin = new Node2D
        {
            Name = "KinChaseTrees", Visible = false,
            Scale = new Vector2(stretch == 0 ? 1 : -stretch, 1)
        };
        layer.AddChild(twin);
        _forest.Add(new Plane(layer, twin, width - 0.8f, stretch));
        CopyPainting(image, twin);
    }

    private static void CopyPainting(TextureRect image, Node parent)
    {
        var copy = new TextureRect
        {
            Texture = image.Texture, Material = image.Material, Modulate = image.Modulate,
            FlipH = image.FlipH, FlipV = image.FlipV,
            SelfModulate = image.SelfModulate, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Size = image.Size, Position = image.Position, PivotOffset = image.PivotOffset,
            Scale = image.Scale, Rotation = image.Rotation, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        parent.AddChild(copy);
        // Keep the native wind shaders and individually placed ferns, even
        // for Foreground B whose root has no texture of its own.
        foreach (var leaf in image.GetChildren().OfType<TextureRect>()) CopyPainting(leaf, copy);
    }

    internal void Pan(float progress, Vector2 center)
    {
        // All combatants pass out of the old view before the next entrance.
        var shift = (progress <= 0.5f ? progress : progress - 1) * _distance;
        Scroll = shift * _scene.Scale.X;
        foreach (var (group, rest) in _room)
            group.Position = rest - Vector2.Right * shift;
        foreach (var plane in _forest) plane.Pan(progress);
        Behind.Position = center;
        Behind.QueueRedraw();
    }

    public void Dispose()
    {
        foreach (var (group, rest) in _room)
            if (GodotObject.IsInstanceValid(group)) group.Position = rest;
        foreach (var plane in _forest) plane.Reset();
        if (!GodotObject.IsInstanceValid(Behind)) return;
        Behind.Hide();
        Behind.QueueFree();
    }
}
