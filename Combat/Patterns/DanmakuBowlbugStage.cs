using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuBowlbugStage : IDisposable
{
    private static readonly Color Ink = new("241727");
    private static readonly Color Gold = new("edab51");
    private static readonly Color Light = new("ffe6a6");
    private static readonly Color Blue = new("87eaff");
    private static readonly Color Fire = new("ff9c61");
    private static readonly Font Font = ThemeDB.FallbackFont;
    private readonly Node2D _rig = new();
    private readonly Node2D _effects = new() { ZIndex = 4 };
    private readonly DanmakuBowlbugHeadbuttPlan _plan;
    private readonly List<Node2D> _weights = [];
    private readonly Sprite2D _pebble;
    private readonly Sprite2D _bang;
    private readonly Sprite2D _blur;
    private readonly DanmakuArena _arena;
    private float _tilt, _reveal, _focus, _break, _stun;
    private Vector2 _stunCenter;
    private readonly List<(Vector2 Start, Vector2 End, float Height, float Progress)> _warnings = [];

    internal Node2D Layer { get; } = new() { Name = "BowlbugHeadbutt", ZIndex = 1 };
    internal Vector2 Pivot => _arena.BulletCoordinateBounds.Size * new Vector2(0.5f, 0.66f);
    internal Vector2 LeftPan => Pivot + new Vector2(-93f, -12f).Rotated(_tilt);
    internal Vector2 RightPan => Pivot + new Vector2(93f, -12f).Rotated(_tilt);
    internal Vector2 PebblePosition => _pebble.Position;
    internal Texture2D? Stone { get; }
    internal Texture2D? Drop { get; }
    internal IReadOnlyList<Node2D> Weights => _weights;

    internal DanmakuBowlbugStage(DanmakuArena arena, DanmakuBowlbugHeadbuttPlan plan)
    {
        _arena = arena;
        if (DanmakuBowlbugBiteBox.TryGetActivePolygon(MegaCrit.Sts2.Core.Combat.CombatManager.Instance?.DebugOnlyGetState()) != null)
            Layer.ZIndex = 6;
        _plan = plan;
        arena.Interior.AddChild(Layer);
        Layer.AddChild(_rig);
        Layer.AddChild(_effects);
        _rig.Draw += DrawRig;
        _effects.Draw += DrawEffects;
        var atlas = GD.Load<Texture2D>("res://animations/monsters/bowlbug/bowlbug.png");
        // dirt is a cloud of dust. Use the faceted rock from the bowl for the solid core.
        Stone = Slice(atlas, new Rect2(730, 147, 104, 120));
        Drop = Slice(atlas, new Rect2(854, 31, 18, 16));
        _pebble = AddSprite(Stone);
        _pebble.ZIndex = 5;
        _bang = AddSprite(Slice(atlas, new Rect2(287, 49, 84, 88)));
        _blur = AddSprite(Slice(atlas, new Rect2(836, 205, 65, 62)));
        _blur.Rotation = Mathf.Pi / 2;
        foreach (var weight in plan.Cards)
            _weights.Add(CreateWeight(weight.Card, weight.Highlight));
        if (plan.Shield > 0)
            _weights.Add(CreateWeight(null, true));
        foreach (var soul in arena.Souls)
            soul.SetDrawAboveWorldVfx(true);
    }

    internal static Texture2D? SliceSpit() =>
        Slice(GD.Load<Texture2D>("res://animations/monsters/bowlbug/bowlbug.png"), new Rect2(446, 3, 21, 48));

    private static Texture2D? Slice(Texture2D? atlas, Rect2 region) =>
        atlas == null ? null : new AtlasTexture { Atlas = atlas, Region = region, FilterClip = true };

    private Sprite2D AddSprite(Texture2D? texture)
    {
        var sprite = new Sprite2D { Texture = texture, Visible = false, ZIndex = 4 };
        Layer.AddChild(sprite);
        return sprite;
    }

    private Node2D CreateWeight(CardModel? model, bool highlight)
    {
        var weight = new Node2D { Visible = false, Modulate = highlight ? Colors.White : new Color(0.78f, 0.87f, 0.96f) };
        Layer.AddChild(weight);
        weight.Draw += () =>
        {
            if (model == null)
            {
                Shield(weight, Vector2.Zero, 1.8f);
                DrawText(weight, _plan.Shield, new(0, 4), 12, Colors.White);
            }
            else
            {
                weight.DrawRect(new Rect2(-15, -20, 30, 40), new Color("21475e"));
                weight.DrawRect(new Rect2(-15, -20, 30, 40), highlight ? Blue : new Color("658399"), false, 2);
            }
        };
        if (model != null && NCard.Create(model) is { } card)
        {
            weight.AddChild(card);
            card.UpdateVisuals(PileType.Deck, CardPreviewMode.Normal);
            card.Scale = Vector2.One * 0.096f;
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
            var t = Mathf.Clamp((progress - i * 0.25f / _weights.Count) * 3.5f, 0, 1);
            var weight = _weights[i];
            weight.Visible = t > 0;
            var col = i % 5 - (Math.Min(5, _weights.Count) - 1) * 0.5f;
            var y = -22f - Math.Min(i / 5, 5) * 3f - Mathf.Max(0, 1 - t * t * 1.7f) * 102f;
            weight.Position = LeftPan + new Vector2(col * 20, y);
            weight.Rotation = col * 0.055f + (1 - t) * 0.38f;
        }
        _rig.QueueRedraw();
    }

    internal void FocusPebble(float t)
    {
        _focus = t;
        _pebble.Visible = true;
        _pebble.Position = RightPan + new Vector2(43, Mathf.Lerp(-165, -8, t * t));
        _pebble.Scale = Vector2.One * (0.14f + 0.058f * Mathf.Sin(t * Mathf.Pi));
        _pebble.Rotation = t * 1.6f;
        _rig.QueueRedraw();
        _effects.QueueRedraw();
    }

    internal void Break(float t)
    {
        _break = t;
        _focus = 0;
        _pebble.Hide();
        _rig.QueueRedraw();
        _effects.QueueRedraw();
    }

    internal void ShowLoosePebble(Vector2 center, float angle)
    {
        _pebble.Show();
        _pebble.Position = center;
        _pebble.Rotation = angle;
    }

    internal void Warn(int index, Vector2 start, Vector2 end, float height, float t)
    {
        while (_warnings.Count <= index)
            _warnings.Add(default);
        _warnings[index] = (start, end, height, t);
        _effects.QueueRedraw();
    }

    internal void StunBurst(Vector2 point, float t)
    {
        _stunCenter = point;
        _stun = t;
        _bang.Visible = _blur.Visible = t < 0.98f;
        _bang.Position = point;
        _bang.Scale = Vector2.One * Mathf.Lerp(0.45f, 1.13f, Mathf.Sqrt(t));
        _blur.Position = point + new Vector2(Mathf.Sin(t * 40f) * 12f, -10f);
        _blur.Scale = Vector2.One * 0.7f;
        _bang.Modulate = _blur.Modulate = new Color(1, 1, 1, (1 - t) * (1 - t));
        _effects.QueueRedraw();
    }

    private void DrawRig()
    {
        if (_break >= 1 || _reveal <= 0)
            return;
        _rig.Modulate = new Color(1, 1, 1, _reveal * (1 - _break * _break));
        var pivot = Pivot + Vector2.Down * ((1 - _reveal) * 42 + 55 * _break * _break);
        _rig.DrawSetTransform(pivot);
        if (_focus > 0)
        {
            // Darken just the set. Keep the totals and the SOUL readable.
            var shade = Mathf.Min(1, _focus * 8);
            _rig.SelfModulate = new Color(1 - shade * 0.25f, 1 - shade * 0.26f, 1 - shade * 0.21f);
        }
        else
            _rig.SelfModulate = Colors.White;
        // Cast-iron foot, brass dial and weighted needle.
        Plate(_rig, [new(-30, 48), new(-10, 0), new(10, 0), new(30, 48)], new Color("493452"), Gold);
        _rig.DrawColoredPolygon([new(-20, 43), new(0, 8), new(0, 43)], new Color("8d5257"));
        _rig.DrawRect(new Rect2(-35, 44, 70, 8), new Color("915248"));
        _rig.DrawLine(new(-35, 44), new(35, 44), Light, 3);
        _rig.DrawArc(Vector2.Zero, 38, 0.9f, 2.24f, 24, Gold, 2, true);
        for (var i = -2; i <= 2; i++)
        {
            var v = Vector2.Down.Rotated(i * 0.29f);
            _rig.DrawLine(v * 33, v * 38, Light, 2, true);
        }
        _rig.DrawLine(Vector2.Zero, Vector2.Down.Rotated(3 * _tilt) * 31, Colors.White, 3, true);
        Beam(-1, pivot, LeftPan);
        Beam(1, pivot, RightPan);
        _rig.DrawSetTransform(pivot, _tilt);
        _rig.DrawCircle(Vector2.Zero, 12, Ink, antialiased: true);
        _rig.DrawCircle(Vector2.Zero, 10, Gold, antialiased: true);
        _rig.DrawCircle(new(-1, -1), 7, Light, antialiased: true);
        _rig.DrawLine(new(-4, 3), new(3, -4), new Color("855048"), 3, true);
        _rig.DrawSetTransform(Vector2.Zero);
    }

    private void Beam(int sign, Vector2 pivot, Vector2 seat)
    {
        var offset = new Vector2(sign * 64 * _break, -64 * _break * (1 - _break));
        _rig.DrawSetTransform(pivot + offset, _tilt + sign * _break * 0.68f + (sign < 0 ? Mathf.Pi : 0));
        _rig.DrawRect(new Rect2(0, -6, 115, 12), new Color("663843"));
        _rig.DrawRect(new Rect2(0, sign < 0 ? -4 : -5, 114, 9), new Color("b9673c"));
        _rig.DrawLine(new(0, -6 * sign), new(114, -6 * sign), Gold, 3);
        for (var i = 0; i < 4; i++)
            _rig.DrawLine(new(25 + i * 14, 1), new(34 + i * 14, -1), new Color("884034"), 2);
        var pan = seat + pivot - Pivot + offset;
        _rig.DrawSetTransform(pan, sign * _break * 1.16f);
        var accent = sign < 0 ? Blue : Fire;
        Plate(_rig, [new(-57, 0), new(57, 0), new(47, 14), new(-47, 14)], new Color("794041"), Gold);
        _rig.DrawLine(new(-56, 0), new(56, 0), Light, 3);
        for (var side = -1; side <= 1; side += 2)
        {
            _rig.DrawCircle(new(side * 44, 7), 3, Gold, antialiased: true);
            _rig.DrawLine(new(side * 25, 12), new(side * 21, 26), Gold, 3, true);
        }
        Plate(_rig, [new(-35, 27), new(-29, 21), new(29, 21), new(35, 27), new(35, 48), new(28, 54), new(-28, 54), new(-35, 48)],
            new Color(sign < 0 ? "152c49" : "47212b"), accent);
        if (sign < 0)
            Shield(_rig, new(-19, 37), 1);
        else
            Plate(_rig, [new(-29, 36), new(-22, 28), new(-14, 30), new(-10, 41), new(-18, 46), new(-27, 43)], new Color("a45442"), Fire);
        DrawText(_rig, sign < 0 ? _plan.Block : _plan.Damage, new(9, 45), 22, accent);
        _rig.DrawSetTransform(Vector2.Zero);
    }

    private static void Shield(Node2D node, Vector2 p, float s)
    {
        Plate(node, [p+new Vector2(-9,-7)*s,p+new Vector2(0,-10)*s,p+new Vector2(9,-7)*s,p+new Vector2(8,3)*s,
            p+new Vector2(0,11)*s,p+new Vector2(-8,3)*s], new Color("266395"), Blue);
        node.DrawColoredPolygon([p + new Vector2(0, -8) * s, p + new Vector2(7, -6) * s, p + new Vector2(6, 3) * s, p + new Vector2(0, 9) * s], Blue);
    }

    private static void Plate(Node2D n, Vector2[] path, Color fill, Color rim)
    {
        n.DrawColoredPolygon(path, fill);
        n.DrawPolyline(path, rim, 2, true);
        n.DrawLine(path[^1], path[0], rim, 2, true);
    }

    private void DrawEffects()
    {
        if (_focus > 0)
        {
            var p = PebblePosition;
            var intensity = Mathf.Min(1, _focus * 8);
            var gold = new Color(Gold, intensity);
            var top = new Vector2(p.X - 20, 0);
            _effects.DrawColoredPolygon([top+new Vector2(-13,0),top+new Vector2(13,0),
                p+new Vector2(29,6),p+new Vector2(-29,6)], new Color(Gold, 0.15f * intensity));
            for (var k = 0; k < 9; k++)
                _effects.DrawCircle(p, 34 - k * 3, new Color(Light, 0.085f * intensity), antialiased: true);
            _effects.DrawArc(p, 18, _focus * 6, _focus * 6 + 4, 24, gold, 1.5f, true);
            for (var i = 0; i < 3; i++)
            {
                var dir = Vector2.FromAngle(i * 2.1f + _focus * 3);
                Spark(p + dir * 24, 6 + 2 * Mathf.Sin(_focus * 13 + i * 3), Light);
            }
        }
        if (_break is > 0 and < 1)
        {
            var origin = _plan.FullBlock ? LeftPan : RightPan;
            var fade = 1 - _break;
            for (var i = 0; i < 12; i++)
            {
                var v = Vector2.FromAngle(i * Mathf.Tau / 12);
                var d = _break * (54 + (i % 3) * 10);
                _effects.DrawLine(origin + v * d, origin + v * (d + 25 * fade), new Color(Light, fade), 3, true);
            }
        }
        foreach (var (start, end, height, t) in _warnings)
        {
            if (t <= 0 || t >= 1)
                continue;
            var color = new Color(Light, 0.85f * Mathf.Min(1, t * 5));
            for (var i = 1; i <= 18; i++)
            {
                var u = i / 18f;
                var dot = start.Lerp(end, u) - Vector2.Down * (4 * height * u * (1 - u));
                _effects.DrawCircle(dot, i % 3 == 0 ? 2.5f : 1.4f, color, antialiased: true);
            }
            _effects.DrawArc(end, 9 + 13 * (1 - t), 0, Mathf.Tau, 24, color, 2, true);
        }
        if (_stun is > 0 and < 1)
            for (var i = 0; i < 5; i++)
                Spark(_stunCenter + Vector2.FromAngle(i * Mathf.Tau / 5 + _stun) * new Vector2(56, 32) * Mathf.Sqrt(_stun),
                    12 * (1 - _stun * _stun), Light);
    }

    private void Spark(Vector2 p, float r, Color color)
    {
        var x = Vector2.Right * r * 0.72f;
        var y = Vector2.Down * r;
        _effects.DrawColoredPolygon([p-y,p+x*0.25f-y*0.18f,p+x,p+x*0.25f+y*0.18f,
            p+y,p-x*0.25f+y*0.18f,p-x,p-x*0.25f-y*0.18f], color);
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
        foreach (var soul in _arena.Souls)
            soul.SetDrawAboveWorldVfx(false);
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
        _mini = Mathf.Clamp(82f * stage.GetGlobalTransformWithCanvas().X.Length() / Mathf.Max(1f, normalWidth), 0.12f, 1f);
        body.ZAsRelative = false;
        body.ZIndex = stage.ZIndex + 2;
    }

    internal static DanmakuBowlbugPuppet? Capture(MonsterModel monster, Node2D stage) =>
        NCombatRoom.Instance?.GetCreatureNode(monster.Creature) is { } actor && actor.Body is { } body
            ? new(actor, body, stage) : null;

    internal void Pose(Node2D stage, Vector2 feet, float miniature = 1f, float angle = 0f, float squash = 1f, bool flipX = false)
    {
        if (!Alive)
            return;
        var sx = flipX ? -1f : 1f;
        _body.Rotation = _homeTransform.Rotation + angle;
        _body.Scale = _homeScale * Mathf.Lerp(1f, _mini, miniature) * new Vector2(sx / Mathf.Sqrt(squash), squash);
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
