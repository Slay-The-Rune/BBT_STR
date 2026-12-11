using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuBowlbugStage : IDisposable
{
    private static readonly Color Wood = new("956248");
    private static readonly Color Brass = new("e0a86b");
    private static readonly Color Blue = new("92d8ff");
    private static readonly Font Font = ThemeDB.FallbackFont;
    private readonly Rect2 _bounds;
    private readonly Node2D _rig = new();
    private readonly DanmakuBowlbugHeadbuttPlan _plan;
    private readonly List<Node2D> _weights = [];
    private readonly Sprite2D _pebble;
    private readonly Sprite2D _bang;
    private readonly Sprite2D _blur;
    private float _tilt, _reveal, _focus, _break;

    internal Node2D Layer { get; } = new() { Name = "BowlbugHeadbutt", ZIndex = 2 };
    internal Vector2 Pivot => _bounds.Size * new Vector2(0.5f, 0.59f);
    internal Vector2 LeftPan => Pivot + new Vector2(-96f, -8f).Rotated(_tilt);
    internal Vector2 RightPan => Pivot + new Vector2(96f, -8f).Rotated(_tilt);
    internal Vector2 PebblePosition => _pebble.Position;
    internal Texture2D? Dirt { get; }
    internal Texture2D? Drop { get; }
    internal IReadOnlyList<Node2D> Weights => _weights;

    internal DanmakuBowlbugStage(DanmakuArena arena, DanmakuBowlbugHeadbuttPlan plan)
    {
        _bounds = arena.BulletCoordinateBounds;
        _plan = plan;
        arena.Interior.AddChild(Layer);
        Layer.AddChild(_rig);
        _rig.Draw += DrawRig;
        var atlas = GD.Load<Texture2D>("res://animations/monsters/bowlbug/bowlbug.png");
        Dirt = Slice(atlas, new Rect2(876f, 186f, 25f, 17f));
        Drop = Slice(atlas, new Rect2(854f, 31f, 18f, 16f));
        _pebble = AddSprite(Dirt);
        _bang = AddSprite(Slice(atlas, new Rect2(287f, 49f, 84f, 88f)));
        _blur = AddSprite(Slice(atlas, new Rect2(836f, 205f, 62f, 65f)));
        foreach (var weight in plan.Cards)
            _weights.Add(CreateWeight(weight.Card, weight.Highlight));
        if (plan.Shield > 0)
            _weights.Add(CreateWeight(null, highlight: true));
    }

    private static Texture2D? Slice(Texture2D? atlas, Rect2 region) =>
        atlas == null ? null : new AtlasTexture { Atlas = atlas, Region = region, FilterClip = true };

    private Sprite2D AddSprite(Texture2D? texture)
    {
        var sprite = new Sprite2D { Texture = texture, Visible = false };
        Layer.AddChild(sprite);
        return sprite;
    }

    private Node2D CreateWeight(CardModel? model, bool highlight)
    {
        var weight = new Node2D { Visible = false, Modulate = highlight ? Colors.White : new Color(0.79f, 0.88f, 0.94f) };
        Layer.AddChild(weight);
        weight.Draw += () =>
        {
            if (model == null)
            {
                Vector2[] shield = [new(-10, -8), new(10, -8), new(9, 4), new(0, 12), new(-9, 4)];
                weight.DrawColoredPolygon(shield, new Color("245281"));
                weight.DrawPolyline([.. shield, shield[0]], Blue, 2f, true);
                DrawText(weight, _plan.Shield, new Vector2(0, 3), 9, Blue);
            }
            else if (highlight)
            {
                weight.DrawRect(new Rect2(-15, -20, 30, 40), Blue);
            }
        };
        if (model != null && NCard.Create(model) is { } card)
        {
            weight.AddChild(card);
            card.UpdateVisuals(PileType.Deck, CardPreviewMode.Normal);
            card.Scale = new Vector2(0.088f, 0.088f);
            card.Position = Vector2.Zero;
            card.MouseFilter = Control.MouseFilterEnum.Ignore;
        }
        return weight;
    }

    internal void SetWeighing(float progress, float tilt)
    {
        _tilt = tilt;
        _reveal = Mathf.Min(1f, progress * 5f);
        for (var i = 0; i < _weights.Count; i++)
        {
            var landing = Mathf.Clamp(progress * 2.5f - i * 1.15f / Math.Max(1, _weights.Count), 0f, 1f);
            var weight = _weights[i];
            weight.Visible = landing > 0f;
            weight.Position = LeftPan + new Vector2((i % 5 - (Math.Min(5, _weights.Count) - 1) * 0.5f) * 19f,
                -22f - Math.Min(i / 5, 5) * 3f - (1f - landing * landing) * 105f);
            weight.Rotation = (i % 3 - 1) * 0.08f;
        }
        _rig.QueueRedraw();
    }

    internal void FocusPebble(float t)
    {
        _focus = Mathf.Min(t * 8f, 1f);
        _pebble.Visible = true;
        _pebble.Position = RightPan + new Vector2(36f, Mathf.Lerp(-104f, -8f, t * t));
        _pebble.Scale = Vector2.One * Mathf.Lerp(0.42f, 0.84f, t);
        _pebble.Rotation = t * 0.9f;
        _rig.QueueRedraw();
    }

    internal void Break(float t)
    {
        _break = t;
        _focus = 0;
        _pebble.Hide();
        _rig.QueueRedraw();
    }

    internal void ShowLoosePebble(Vector2 center, float angle)
    {
        _pebble.Show();
        _pebble.Position = center;
        _pebble.Rotation = angle;
    }

    internal void StunBurst(Vector2 point, float t)
    {
        _bang.Visible = _blur.Visible = t < 0.98f;
        _bang.Position = point;
        _bang.Scale = Vector2.One * Mathf.Lerp(0.45f, 0.83f, t);
        _blur.Position = point + new Vector2(Mathf.Sin(t * 40f) * 12f, -10f);
        _blur.Scale = Vector2.One * 0.7f;
        _bang.Modulate = _blur.Modulate = new Color(1f, 1f, 1f, 1f - t);
    }

    private void DrawRig()
    {
        if (_break >= 1f || _reveal <= 0f)
            return;
        var pivot = Pivot + Vector2.Down * (1f - _reveal) * 34f;
        var left = LeftPan - Pivot + pivot;
        var right = RightPan - Pivot + pivot;
        var alpha = _reveal * (1f - _break);
        var wood = new Color(Wood, alpha);
        var brass = new Color(Brass, alpha);
        _rig.DrawColoredPolygon([pivot + new Vector2(-29, 42), pivot + new Vector2(29, 42), pivot], new Color("514b56", alpha));
        _rig.DrawLine(pivot + new Vector2(-36, 43), pivot + new Vector2(36, 43), brass, 4f, true);
        DrawBeam(left + Vector2.Left * 55f, right + Vector2.Right * 55f, wood, brass);
        _rig.DrawCircle(pivot, 8f, brass, antialiased: true);
        _rig.DrawCircle(pivot, 3f, new Color(Wood, alpha), antialiased: true);
        DrawText(_rig, _plan.Block, left + new Vector2(0, 31), 20, new Color(Blue, alpha));
        DrawText(_rig, _plan.Damage, right + new Vector2(0, 31), 20, new Color("ffc080", alpha));
        if (_focus > 0f)
        {
            // Narrow the light around the pebble without dimming the soul or the framed actors.
            var glow = RightPan + new Vector2(36f, -24f);
            for (var x = 0; x < _bounds.Size.X; x += 8)
            {
                var dx = (x + 4f - glow.X) / 81f;
                var edge = 72f * Mathf.Sqrt(Mathf.Max(0f, 1f - dx * dx));
                var dark = new Color(0.015f, 0.012f, 0.022f, 0.81f * _focus);
                _rig.DrawRect(new Rect2(x, 0, 8, Mathf.Max(0, glow.Y - edge)), dark);
                _rig.DrawRect(new Rect2(x, glow.Y + edge, 8, _bounds.Size.Y - glow.Y - edge), dark);
            }
            var shimmer = new Color(1f, 0.87f, 0.64f, _focus);
            var star = _pebble.Position + new Vector2(8, -8);
            _rig.DrawLine(star + Vector2.Left * 5, star + Vector2.Right * 5, shimmer, 1.5f, true);
            _rig.DrawLine(star + Vector2.Up * 8, star + Vector2.Down * 8, shimmer, 1.5f, true);
        }
    }

    private void DrawBeam(Vector2 left, Vector2 right, Color wood, Color trim)
    {
        if (_break > 0)
        {
            var gap = Vector2.Right * 70f * _break;
            var fall = Vector2.Down * 104f * _break * _break;
            var center = left.Lerp(right, 0.5f) + fall;
            _rig.DrawLine(left - gap, center - gap, wood, 12f, true);
            _rig.DrawLine(center + gap, right + gap, wood, 12f, true);
            return;
        }
        _rig.DrawLine(left, right, wood, 12f, true);
        _rig.DrawLine(left - Vector2.Down * 5f, right - Vector2.Down * 5f, trim, 2.5f, true);
    }

    private static void DrawText(Node2D node, int value, Vector2 center, int size, Color color)
    {
        var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var point = center - Vector2.Right * (Font.GetStringSize(text, fontSize: size).X * 0.5f);
        node.DrawStringOutline(Font, point, text, fontSize: size, size: 5, modulate: new Color(0.06f, 0.04f, 0.03f, color.A));
        node.DrawString(Font, point, text, fontSize: size, modulate: color);
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(Layer))
            return;
        Layer.Hide();
        Layer.QueueFree();
    }
}

internal sealed class DanmakuBowlbugPuppet : IDisposable
{
    private readonly Node2D _body;
    private readonly Transform2D _homeTransform;
    private readonly Vector2 _homeScale;
    private readonly Vector2 _feet;
    private readonly int _z;
    private readonly bool _relative;
    private readonly float _mini;

    internal NCreature Actor { get; }
    internal Vector2 Home { get; }
    internal bool Alive => Actor.Entity.IsAlive && GodotObject.IsInstanceValid(_body);

    private DanmakuBowlbugPuppet(NCreature actor, Node2D body, Node2D stage)
    {
        Actor = actor;
        _body = body;
        _homeTransform = body.Transform;
        _homeScale = body.Scale;
        _z = body.ZIndex;
        _relative = body.ZAsRelative;
        var bounds = actor.Visuals.Bounds;
        var transform = bounds.GetGlobalTransformWithCanvas();
        var feet = transform * (bounds.Size * new Vector2(0.5f, 1f));
        _feet = body.GetGlobalTransformWithCanvas().AffineInverse() * feet;
        Home = stage.GetGlobalTransformWithCanvas().AffineInverse() * feet;
        var normalWidth = transform.X.Length() * bounds.Size.X;
        _mini = Mathf.Clamp(83f / Mathf.Max(1f, normalWidth), 0.20f, 1f);
        body.ZAsRelative = false;
        body.ZIndex = 4;
    }

    internal static DanmakuBowlbugPuppet? Capture(MonsterModel monster, Node2D stage) =>
        NCombatRoom.Instance?.GetCreatureNode(monster.Creature) is { } actor && actor.Body is { } body
            ? new(actor, body, stage) : null;

    internal void Pose(Node2D stage, Vector2 feet, float miniature = 1f, float angle = 0f, float squash = 1f)
    {
        if (!Alive)
            return;
        _body.Rotation = _homeTransform.Rotation + angle;
        _body.Scale = _homeScale * Mathf.Lerp(1f, _mini, miniature) * new Vector2(1f / Mathf.Sqrt(squash), squash);
        var canvas = (stage.GetGlobalTransformWithCanvas() * feet) - (_body.GetGlobalTransformWithCanvas() * _feet);
        _body.GlobalPosition += _body.GetCanvasTransform().BasisXformInv(canvas);
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;
        _body.Transform = _homeTransform;
        _body.ZIndex = _z;
        _body.ZAsRelative = _relative;
    }
}
