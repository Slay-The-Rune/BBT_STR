using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using static BBT_STR.Combat.Patterns.DanmakuBowlbugCharge;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuBowlbugStage : IDisposable
{
    private static readonly Color Frost = new("83eaff");
    private static readonly Color Gold = new("ffc66f");
    private readonly DanmakuArena _arena;
    private readonly Node2D _fx = new() { ZIndex = 5 };
    private readonly List<Satellite> _cards = [];
    private readonly Dictionary<DanmakuSoul, Vector2> _previous = [];
    private Vector2 _start, _end, _body, _impact, _dizzy;
    private float _charge = -1f, _burst = -1f, _fall = -1f, _fade = 1f, _stars = -1f;
    private bool _final, _dash, _block;
    private Vector2[]? _frame;
    private float _clock;

    internal Node2D Layer { get; } = new() { Name = "BowlbugHeadbutt", ZIndex = 6 };

    private sealed class Satellite(DanmakuSoul soul, Node2D node, int index, int count)
    {
        internal readonly DanmakuSoul Soul = soul;
        internal readonly Node2D Node = node;
        internal readonly int Index = index, Count = count;
        internal Vector2 Previous;
    }

    internal DanmakuBowlbugStage(DanmakuArena arena, DanmakuBowlbugHeadbuttPlan plan)
    {
        _arena = arena;
        arena.Interior.AddChild(Layer);
        Layer.AddChild(_fx);
        Layer.Draw += Draw;
        _fx.Draw += DrawImpact;
        foreach (var soul in arena.Souls)
        {
            soul.SetDrawAboveWorldVfx(true);
            _previous[soul] = soul.GetHitbox().GetCenter();
            var guards = plan.Cards.Where(c => c.Owner == soul.BoundPlayerNetId).ToArray();
            for (var i = 0; i < guards.Length; i++)
            {
                var node = new Node2D { Name = $"Guard_{soul.BoundPlayerNetId}_{i}", ZIndex = 2 };
                Layer.AddChild(node);
                node.Draw += () =>
                {
                    node.DrawRect(new Rect2(-18, -24, 36, 48), new Color(Frost, 0.18f));
                    node.DrawRect(new Rect2(-15, -21, 30, 42), new Color("142638"));
                    node.DrawRect(new Rect2(-15, -21, 30, 42), Frost, false, 2f);
                };
                if (NCard.Create(guards[i].Card) is { } card)
                {
                    node.AddChild(card);
                    card.UpdateVisuals(PileType.Deck, CardPreviewMode.Normal);
                    card.Scale = Vector2.One * 0.097f;
                    card.Position = Vector2.Zero;
                    card.MouseFilter = Control.MouseFilterEnum.Ignore;
                }
                _cards.Add(new(soul, node, i, guards.Length));
            }
        }
        Tick(0);
    }

    internal static Texture2D? SliceSpit() =>
        GD.Load<Texture2D>("res://animations/monsters/bowlbug/bowlbug.png") is { } atlas
            ? new AtlasTexture { Atlas = atlas, Region = new Rect2(446, 3, 21, 48), FilterClip = true } : null;

    internal void Tick(float dt)
    {
        _clock += dt;
        foreach (var card in _cards)
        {
            card.Previous = card.Node.Position;
            card.Node.Visible = card.Soul.ParticipatesInDanmaku && _fade > 0;
            if (!card.Node.Visible)
                continue;
            var center = card.Soul.GetHitbox().GetCenter();
            card.Node.Position = Orbit(center, card.Index, card.Count, _clock);
            card.Node.Rotation = 0.15f * Mathf.Sin(_clock * OrbitSpeed + card.Index);
            card.Node.Scale = Vector2.One * Mathf.SmoothStep(0, 0.23f, _clock);
            card.Node.Modulate = new Color(1, 1, 1, _fade);
        }
        Layer.QueueRedraw();
        _fx.QueueRedraw();
    }

    internal void SampleSouls()
    {
        foreach (var soul in _arena.Souls)
            if (soul.ParticipatesInDanmaku)
                _previous[soul] = soul.GetHitbox().GetCenter();
    }

    internal (float T, BowlbugContact Kind, ulong Player) Intercept(Vector2 start, Vector2 end)
    {
        var first = float.PositiveInfinity;
        var kind = BowlbugContact.Miss;
        ulong player = 0;
        void TryHit(DanmakuSoul soul, Vector2 old, Vector2 now, float radius, BowlbugContact type)
        {
            if (!soul.ParticipatesInDanmaku || soul.BoundPlayerNetId is not ulong id)
                return;
            var t = Contact(start, end, old, now, radius);
            if (t < 0 || t >= first)
                return;
            (first, kind, player) = (t, type, id);
        }
        foreach (var card in _cards)
            TryHit(card.Soul, card.Previous, card.Node.Position, CardRadius, BowlbugContact.Card);
        foreach (var soul in _arena.Souls)
        {
            var box = soul.GetHitbox();
            TryHit(soul, _previous.GetValueOrDefault(soul, box.GetCenter()), box.GetCenter(),
                box.Size.X * 0.5f, BowlbugContact.Soul);
        }
        SampleSouls();
        return (first, kind, player);
    }

    internal void Charge(Vector2 start, Vector2 end, float t, bool final)
    {
        (_start, _end, _charge, _final, _dash) = (start, end, t, final, false);
    }

    internal void Dash(Vector2 center)
    {
        _charge = -1;
        _dash = true;
        _body = center;
    }

    internal void Stop() => _dash = false;

    internal void Burst(Vector2 center, float t, bool block = false)
    {
        Stop();
        (_impact, _burst, _block) = (center, t, block);
        _fade = Mathf.Max(0, 1 - t * 2);
    }

    internal void Stunned(Vector2 head, float t) => (_dizzy, _stars) = (head, t);
    internal void ClearStars() => _stars = -1f;

    internal void DropFrame(Vector2[]? polygon, float t)
    {
        if (_frame == null)
        {
            var size = _arena.Interior.Size;
            _frame = polygon ?? [new(-6, -6), new(size.X + 6, -6), size + Vector2.One * 6, new(-6, size.Y + 6)];
            var fill = _arena.Interior.GetNodeOrNull<Polygon2D>("ChompFill");
            var edge = _arena.Interior.GetNodeOrNull<Line2D>("ChompBorder");
            _arena.FrameShattered = true;
            _arena.SetDefaultChromeVisible(false);
            fill?.Hide();
            edge?.Hide();
            _arena.FrameHidden += () =>
            {
                if (!GodotObject.IsInstanceValid(_arena.Node))
                    return;
                _arena.FrameShattered = false;
                _arena.SetDefaultChromeVisible(polygon == null);
                if (GodotObject.IsInstanceValid(fill)) fill!.Show();
                if (GodotObject.IsInstanceValid(edge)) edge!.Show();
            };
        }
        _fall = t;
    }

    private void Draw()
    {
        if (_frame != null)
            DrawFrame(_frame);
        foreach (var card in _cards)
        {
            if (!card.Node.Visible)
                continue;
            var origin = card.Soul.GetHitbox().GetCenter();
            var a = (card.Node.Position - origin).Angle();
            for (var j = 0; j < 7; j++)
                Layer.DrawArc(origin, OrbitRadius, a - 0.34f - j * 0.16f, a - 0.22f - j * 0.16f,
                    6, new Color(Frost, _fade * (7 - j) * 0.085f), 2.6f - j * 0.29f, true);
        }
        var forward = (_end - _start).Normalized();
        var normal = forward.Orthogonal();
        var color = _final ? new Color("ff6535") : Gold;
        if (_charge >= 0)
        {
            var t = _charge;
            var alpha = Mathf.Min(t * 7f, 1f);
            Layer.DrawLine(_start, _end, new Color(color, alpha * (0.055f + t * 0.1f)), Radius * 2);
            foreach (var sign in new[] { -1f, 1f })
            {
                var delta = normal * Radius * sign;
                Layer.DrawLine(_start + delta, _end + delta, new Color(color, alpha * 0.75f), 1.4f, true);
            }
            for (var i = 0; i < 10; i++)
            {
                var p = _start.Lerp(_end, Mathf.PosMod(i * 0.1f + t * t * 0.6f, 1f));
                Layer.DrawPolyline([p - forward * 9 + normal * 9, p, p - forward * 9 - normal * 9],
                    new Color(color, alpha * 0.67f), 2, true);
            }
            var focus = _start - forward * (t * t * (_final ? 52 : 22));
            for (var i = 0; i < (_final ? 26 : 11); i++)
            {
                var v = Vector2.FromAngle(i * 2.4f + t);
                var r = 33f + 68f * Mathf.PosMod(i * 0.37f - t * 2.6f, 1f);
                Layer.DrawLine(focus + v * r, focus + v * (r + 6 + t * 17), new Color(color, alpha * t), 2.2f, true);
            }
            Layer.DrawArc(focus, 37 + 42 * (1 - t), 0, Mathf.Tau, 54,
                new Color(Gold, alpha * t), _final ? 4 : 2, true);
        }
        if (_dash)
        {
            for (var i = -5; i <= 5; i++)
            {
                var p = _body + normal * (i * 5);
                var length = (_final ? 205f : 120f) - Mathf.Abs(i * 12);
                Layer.DrawLine(p - forward * length, p, new Color(color, (i & 1) == 0 ? 0.42f : 0.23f), 4.4f, true);
            }
        }
    }

    private void DrawFrame(Vector2[] points)
    {
        var pivot = _arena.Interior.Size / 2;
        var shift = new Vector2(-172 * _fall, 1330 * _fall * _fall);
        var angle = -1.12f * _fall;
        Layer.DrawSetTransform(pivot + shift - pivot.Rotated(angle), angle);
        Layer.DrawColoredPolygon(points, Colors.Black);
        var color = DanmakuArena.FrameGreen;
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            var count = Mathf.Max(1, Mathf.CeilToInt(a.DistanceTo(b) / 7));
            for (var j = 0; j < count; j++)
            {
                var p = a.Lerp(b, (float)j / count);
                var q = a.Lerp(b, (j + 1f) / count);
                if (p.DistanceTo(_impact) > 47)
                    Layer.DrawLine(p - (q - p).Normalized(), q, color, 12f);
            }
        }
        Layer.DrawSetTransform(Vector2.Zero);
        for (var i = 0; i < 18; i++)
        {
            var v = Vector2.Left.Rotated((i - 8.5f) * 0.18f) * (135 + i * 91 % 460);
            var p = _impact + v * _fall + Vector2.Down * (1040 * _fall * _fall);
            Layer.DrawLine(p, p + Vector2.FromAngle(i + _fall * 12f) * (7 + i % 4 * 4), color, 4 + i % 7);
        }
    }

    private void DrawImpact()
    {
        if (_burst is >= 0 and < 1)
        {
            var t = _burst;
            var color = _block ? Frost : Gold;
            var end = Mathf.Sqrt(t);
            _fx.DrawCircle(_impact, 56 * (1 - t), new Color(color, 0.34f * (1 - t)));
            _fx.DrawArc(_impact, 19 + 96 * end, 0, Mathf.Tau, 60, new Color(color, 1 - t), 5 * (1 - t), true);
            for (var i = 0; i < 26; i++)
            {
                var dir = Vector2.FromAngle(i * 2.4f);
                var r = end * (60 + i * 63 % 97);
                _fx.DrawLine(_impact + dir * r, _impact + dir * (r + 48 * (1 - t)),
                    new Color(i % 2 == 0 ? color : Colors.White, 1 - t), 2 + i % 4, true);
            }
        }
        if (_stars < 0) return;
        for (var i = 0; i < 3; i++)
        {
            var p = _dizzy + Vector2.FromAngle(_stars * 6 + i * Mathf.Tau / 3) * new Vector2(33, 9);
            var star = new Vector2[10];
            for (var j = 0; j < 10; j++)
                star[j] = p + Vector2.FromAngle(j * Mathf.Pi / 5 + _stars * 2) * (j % 2 == 0 ? 9 : 4);
            _fx.DrawColoredPolygon(star, new Color("ffe789"));
        }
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
    private readonly Vector2 _actorPosition, _actorScale;
    private readonly int _actorZ;
    private readonly bool _actorRelative;
    private readonly bool _followHud;
    private readonly Control? _health;
    private readonly Vector2 _healthHome;

    internal NCreature Actor { get; }
    internal Vector2 Home { get; }
    internal bool Alive => Actor.Entity.IsAlive && GodotObject.IsInstanceValid(_body);

    private DanmakuBowlbugPuppet(NCreature actor, Node2D body, Node2D stage)
    {
        Actor = actor;
        _followHud = actor.Entity.Monster is MegaCrit.Sts2.Core.Models.Monsters.BowlbugRock;
        _actorPosition = actor.Position;
        _actorScale = actor.Scale;
        _actorZ = actor.ZIndex;
        _actorRelative = actor.ZAsRelative;
        if (_followHud)
        {
            _health = actor.GetNodeOrNull<Control>("%HealthBar");
            _healthHome = _health?.Position ?? Vector2.Zero;
            actor.ZAsRelative = false;
            actor.ZIndex = stage.ZIndex + 3;
        }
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
        var scale = Mathf.Lerp(1f, _mini, miniature);
        if (_followHud)
            Actor.Scale = _actorScale * scale;
        _body.Scale = _homeScale * (_followHud ? 1f : scale) * new Vector2(sx / Mathf.Sqrt(squash), squash);
        var canvas = (stage.GetGlobalTransformWithCanvas() * feet) - (_body.GetGlobalTransformWithCanvas() * _feet);
        if (_followHud)
            Actor.GlobalPosition += Actor.GetCanvasTransform().BasisXformInv(canvas);
        else
            _body.GlobalPosition += _body.GetCanvasTransform().BasisXformInv(canvas);
    }

    internal void ShiftHealth(float offset)
    {
        if (_health != null && GodotObject.IsInstanceValid(_health))
            _health.Position = _healthHome + Vector2.Down * (offset / Mathf.Max(0.01f, Actor.Scale.Y));
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;
        if (_followHud && GodotObject.IsInstanceValid(Actor))
        {
            ShiftHealth(0);
            Actor.Scale = _actorScale;
            Actor.Position = _actorPosition;
            Actor.ZIndex = _actorZ;
            Actor.ZAsRelative = _actorRelative;
        }
        _body.Transform = _homeTransform;
        _body.ZIndex = _z;
        _body.ZAsRelative = _relative;
    }
}
