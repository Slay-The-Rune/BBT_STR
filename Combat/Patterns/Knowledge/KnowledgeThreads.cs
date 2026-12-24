using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>Persistent scenery owned by the combat room. These are strokes,
/// never objects in the bullet field, even during the later vanilla moves.</summary>
internal sealed class KnowledgeThreads
{
    private readonly Node2D _layer = new() { Name = "MindRotSilk", ZAsRelative = false, ZIndex = 72 };
    private readonly NCombatRoom _room;
    private readonly Vector2 _source, _size;
    private readonly Vector2[] _curve = new Vector2[18];
    private readonly SceneTree _tree;
    private float _age;
    private KnowledgeThreads(NCombatRoom room, Vector2 source, Vector2 size)
    {
        _room = room;
        _source = source;
        _size = size;
        _tree = room.GetTree();
        _layer.Draw += Draw;
        _layer.TreeExiting += Detach;
        room.AddChild(_layer);
        _tree.ProcessFrame += Step;
    }
    internal static void Release(NCombatRoom room, Vector2 source, Vector2 size) =>
        _ = new KnowledgeThreads(room, source, size);

    private void Detach()
    {
        _tree.ProcessFrame -= Step;
        _layer.Draw -= Draw;
        _layer.TreeExiting -= Detach;
    }
    private void Step()
    {
        if (!GodotObject.IsInstanceValid(_room) || !ReferenceEquals(NCombatRoom.Instance, _room) || !CombatManager.Instance.IsInProgress)
        {
            if (GodotObject.IsInstanceValid(_layer)) _layer.QueueFree();
            return;
        }
        _layer.Visible = !KnowledgeStage.Paused;
        if (_tree.Paused || !_layer.Visible) return;
        _age += (float)Math.Min(.05, _room.GetProcessDeltaTime());
        if (_age > 1.23f) _layer.ZIndex = -9;
        _layer.QueueRedraw();
    }

    internal static readonly Color Red = new("fe3e4e"), Green = new("41f798");
    private void Draw()
    {
        var view = _room.Size;
        float t = _age;
        for (int i = 0; i < 140; i++)
        {
            var s = KnowledgeStage.Hash(i, 11);
            var h = KnowledgeStage.Hash(i, 12);
            var at = _source + new Vector2((s - .5f) * _size.X, (h - .5f) * _size.Y);
            var a = i * 2.399963f;
            var axis = Vector2.FromAngle(a);
            var drift = Vector2.FromAngle(t * .17f + i) * 39;
            var outside = view / 2 + axis * view * new Vector2(.63f, .66f) + drift;
            var b = at + axis * (240 + 260 * s) + new Vector2(50, -195);
            var c = outside - axis.Rotated(Mathf.Sin(i + t * .41f) * 1.7f) * (190 + s * 620);
            var age = t - (.17f + .26f * (h - .5f) + h * .24f);
            if (age < 0) continue;
            var fill = Mathf.Clamp(age * 1.26f, 0, 1);
            var tail = Mathf.Clamp((age - .19f) * 1.30f, 0, 1);
            var z = Mathf.Lerp(.37f, .95f, KnowledgeStage.Hash(i, 17));
            var fade = Mathf.Lerp(1, .23f, tail);
            var tone = i % 2 == 0 ? Green : Red;
            for (int j = 0; j < _curve.Length; j++)
            {
                var u = Mathf.Lerp(tail * z, fill, j / 17f);
                _curve[j] = at.BezierInterpolate(b, c, outside, u) +
                    axis.Orthogonal() * (Mathf.Sin(u * 10 + t * 2 + i) * u * 21);
            }
            _layer.DrawPolyline(_curve, new Color(tone, fade * (.47f + .5f * s)), .95f + 1.25f * h, true);
        }
    }
}
