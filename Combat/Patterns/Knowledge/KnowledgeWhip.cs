using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly List<DanmakuBullet> _letters = [];
    private Texture2D? _outline;
    private Vector2 _brain, _focusPoint;
    private float _nextGraze, _tight, _squeeze, _firstAngle;
    private float _fractureLeft;
    private float _bar, _height, _pulse, _ventAge = -1;
    private int _vent, _burst = -1;
    private readonly Vector2[] _neurons = new Vector2[5];
    private readonly float[] _impacts = new float[KnowledgeRules.Bursts];
    private Node2D? _damageLayer;

    private void WordGraze()
    {
        if (_clock < _nextGraze) return;
        _nextGraze = _clock + .143f;
        Fx("graze", .55f);
    }

    private float TopEdge()
    {
        var top = NRun.Instance?.GlobalUi?.TopBar;
        if (top?.GetNodeOrNull<Control>("BlitzMap") is not { } bar) return 80;
        var toRoom = _room.GetGlobalTransformWithCanvas().AffineInverse();
        var local = toRoom * bar.GetGlobalTransformWithCanvas();
        if (top.GetNodeOrNull<Control>("%FloorIcon/FloorNumLabel") is { } level && level.IsVisibleInTree())
        {
            var end = toRoom * level.GetGlobalTransformWithCanvas() * new Vector2(level.Size.X, 0);
            _fractureLeft = Mathf.Min(Center.X - 175, end.X + 16);
        }
        var y = (local * new Vector2(0, bar.Size.Y)).Y;
        return y is >= 48 and <= 140 ? y : 80;
    }

    private async Task Whip()
    {
        _ink.ZIndex = -3;
        _damageLayer = new Node2D { Name = "Stress", ZAsRelative = false, ZIndex = 84 };
        _room.AddChild(_damageLayer);
        _damageLayer.Draw += DrawFracture;
        Words();
        _firstAngle = (float)DanmakuPatternRandom.Create("knowledge.wrapping").NextDouble() * Mathf.Pi - Mathf.Pi * .5f;
        var held = Center;
        _bar = TopEdge();
        _height = held.Y - _arena.OuterSize.Y * .5f - _bar + 13;
        _outline = GD.Load<Texture2D>(DanmakuHeartOutlineBurst.TexturePath);
        Fx("snd_heavyswing", .44f, .76f);
        await Act(KnowledgeRules.Wind, () =>
        {
            _tight = Ease(_t);
            Tie();
        });
        for (int burst = 0; burst < KnowledgeRules.Bursts && Live; burst++)
        {
            _burst = burst;
            _vent = KnowledgeRules.Vent(burst);
            var shared = new HashSet<ulong>();
            int next = 0;
            _ventAge = -1;
            Fx("scratch", .24f, .84f + .045f * burst);
            await Act(KnowledgeRules.Cycle, () =>
            {
                var lift = KnowledgeRules.Lift(_elapsed, _height);
                SetCenter(held - Down * lift);
                _squeeze = Sat(lift / _height);
                Tie();
                _brain = _rig?.Brain ?? held + Down * 245;
                for (int i = 0; i < 5; i++) _neurons[i] = _rig?.Nerve(i) ?? _brain + Dir(i * 2.4f) * 31;
                _ventAge = _elapsed - KnowledgeRules.Contact;
                _pulse = Ease(_elapsed / KnowledgeRules.Contact) * (1 - Ease((_ventAge - .50f) / .38f));
                _rig?.Excite(_vent, _pulse);
                if (next == 0 && _ventAge >= 0)
                {
                    _impacts[burst] = _clock;
                    _focusPoint = _neurons[_vent];
                    Fx("impact", .45f + burst * .052f, 1.16f - burst * .063f);
                    Fx("paper_rise", .31f, .83f);
                    Fx("snd_glassbreak", .15f + burst * .026f, .76f + burst * .084f);
                }
                while (next < KnowledgeRules.Rows * KnowledgeRules.Rays)
                {
                    var row = next / KnowledgeRules.Rays;
                    var phase = next % KnowledgeRules.Rays;
                    if (_elapsed < KnowledgeRules.EmitTime(row, phase)) break;
                    var ray = phase % 2 == 0 ? phase / 2 : 5 - phase / 2;
                    Erupt(held, burst, row, ray, shared);
                    next++;
                }
                Ascend();
            });
        }
        if (!Live) return;
        SetCenter(held);
        Fx("snd_swing", .21f, .74f);
        await Act(1.02f, () =>
        {
            _tight = 1 - Ease((_t - .09f) / .87f);
            _damageLayer.Modulate = A(Colors.White, 1 - Ease((_t - .35f) / .65f));
            Ascend();
            Tie();
        });
        Array.Clear(_coils);
        _rig?.Unwrap();
        _rig?.Cradle(Center, 1, 1, 0);
        Field.RemoveByTypeId(KnowledgeWord.Kind);
    }

    private void Erupt(Vector2 held, int wave, int row, int ray, HashSet<ulong> shared)
    {
        var toFrame = new Vector2(held.X - _focusPoint.X, _focusPoint.Y - (held.Y - _height * .42f));
        var number = (wave * KnowledgeRules.Rows + row) * KnowledgeRules.Rays + ray;
        var size = new Vector2(KnowledgeRules.WordWidth, 25);
        var shot = new DanmakuBullet
        {
            TypeId = KnowledgeWord.Kind,
            Position = _focusPoint - Corner - size / 2,
            HitboxSize = size,
            VisualSize = size,
            TexturePath = "",
            Velocity = KnowledgeRules.Ray(toFrame, wave, row, ray),
            Damage = KnowledgeRules.Damage(_damage, wave),
            GrazePoints = .65f,
            SharedHitPlayers = shared,
            Indestructible = true,
            Knowledge = new KnowledgeWord(Word(number), _focusPoint, _clock, number, WordGraze)
        };
        if (Field.SpawnAt(shot, _enemy, "knowledge.vent", (uint)number) is { Consumed: false } b)
            _letters.Add(b);
    }

    private void Ascend()
    {
        foreach (var b in _letters)
        {
            if (b.Consumed || b.Knowledge is not { } word) continue;
            var age = _clock - word.Birth;
            var p = word.Origin + b.Velocity * age;
            if (p.Y < _bar - 20 || p.X < -64 || p.X > Screen.X + 64) { b.Consumed = true; continue; }
            b.Position = p - Corner - b.HitboxSize / 2;
            if (word.Node is not { } n || !GodotObject.IsInstanceValid(n)) continue;
            n.Position = b.Position;
            word.Grow(age);
            n.Modulate = A(Colors.White, Sat((p.Y - _bar + 12) / 72));
        }
    }

    private void Discharge()
    {
        if (_burst < 0 || _pulse < .002f) return;
        var focus = (_ventAge < 0 ? _neurons[_vent] : _focusPoint) - Corner;
        var lime = new Color("a5ff77");
        float u = Ease((_ventAge + .36f) / .36f);
        for (int i = 0; i < 5; i++)
        {
            if (i == _vent) continue;
            var a = _neurons[i] - Corner;
            var normal = (focus - a).Normalized().Orthogonal();
            var b = a + (focus - a) * .30f + normal * (Hash(i, 6) - .5f) * 49;
            var c = a + (focus - a) * .68f - normal * (Hash(i, 4) - .5f) * 32;
            var spark = Mathf.PosMod(_ventAge * 4.6f + i * .41f, 1);
            var prev = a;
            for (int j = 1; j <= 9; j++)
            {
                var v = j / 9f;
                var point = a.BezierInterpolate(b, c, focus, v);
                var level = _pulse * (.22f + .78f * Sat(1 - Math.Abs(v - spark) * 4));
                Line(_front, prev, point, A(Jade, .62f * level), 3.7f);
                Line(_front, prev, point, A(lime, level), 1.2f);
                if (j % 3 == 1) Line(_front, point, point + normal * 11 * Mathf.Sin(j * 13 + i), A(lime, .78f * level), 1);
                prev = point;
            }
            Light(_front, a, 26, A(Jade, _pulse * .46f));
        }
        Light(_front, focus, 91, A(new Color("3bff81"), _pulse));
        Light(_front, focus, 39, A(lime, _pulse));
        var surge = _pulse * (.72f + .28f * Mathf.Cos(_ventAge * 51));
        Star(_front, focus, 6 + u * surge * 19, A(Colors.White, surge));
        if (_ventAge < 0) return;
        for (int j = 0; j < 39; j++)
        {
            var d = Vector2.Up.Rotated((Hash(j, 14) - .5f) * 1.48f);
            var s = Mathf.PosMod(_ventAge * (2 + Hash(j, 15) * 3) + Hash(j, 3), 1);
            var at = focus + d * (s * 144);
            Line(_front, at, at + d * (1 - s) * 21, A(j % 3 == 0 ? Ivory : lime, (1 - s) * surge * .9f), 1.4f);
        }
    }
}

internal sealed class KnowledgeWord(string label, Vector2 origin, float birth, int ordinal, Action grazeCue)
{
    internal const string Kind = "knowledge_word";
    internal readonly Vector2 Origin = origin;
    internal readonly Action GrazeCue = grazeCue;
    internal readonly float Birth = birth;
    internal Control? Node;
    private float _age;
    internal void Grow(float age)
    {
        if (_age > .56f) return;
        _age = age;
        Node?.QueueRedraw();
    }
    internal Control Create(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = "Term" + ordinal,
            Size = data.VisualSize,
            Position = data.Position,
            PivotOffset = data.VisualSize / 2,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        Node = node;
        var c = (ordinal % 4) switch { 0 => new Color("b4ffbf"), 1 => new Color("fff5c1"), 2 => new Color("c2fffb"), _ => new Color("ffe2eb") };
        var wake = -data.Velocity.Normalized();
        node.Draw += () =>
        {
            var p = node.Size / 2;
            var grow = Mathf.SmoothStep(.067f, .425f, _age);
            var extent = node.Size * (.245f + .755f * grow);
            var tail = wake * Mathf.Min(data.Velocity.Length() * _age, Mathf.Lerp(57, 21, grow));
            var normal = wake.Orthogonal() * (3 - 2 * grow);
            if (tail.LengthSquared() > 4)
                node.DrawColoredPolygon([p + normal, p + tail, p - normal], new Color(c, .75f - .54f * grow));
            if (grow < 1)
            {
                node.DrawCircle(p, 6 * (1 - grow), new Color(c, .64f));
                node.DrawCircle(p, 3 * (1 - grow), Colors.White);
            }
            if (grow < .12f) return;
            node.DrawRect(new Rect2(p - extent / 2, extent), new Color(.02f, .045f, .055f, .63f * grow));
            KnowledgeStage.Text(node, p, label, (int)(8 + 15 * grow), new Color(c, Mathf.Min(1, 2 * grow)), extent.X - 1, true);
        };
        return node;
    }
}
