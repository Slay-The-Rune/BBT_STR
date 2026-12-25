using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>The cut and the loose stitches share the same 18 moving anchors.
/// Once detached, the yarn lives in the room, outside the bullet field.</summary>
internal sealed class KnowledgeThreads
{
    internal const int Columns = 18;
    private const int Rows = 6;
    private readonly Node2D _layer = new() { Name = "MindRotSilk", ZAsRelative = false, ZIndex = 72 };
    private readonly NCombatRoom _room;
    private readonly Vector2 _source, _size;
    private readonly Vector2[] _curve = new Vector2[33], _loop = new Vector2[13];
    private readonly Vector2[] _released = new Vector2[Columns * Rows];
    private readonly float[] _front = new float[Columns];
    private readonly SceneTree _tree;
    private float _age, _phase;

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

    internal static KnowledgeThreads Release(NCombatRoom room, Vector2 source, Vector2 size) =>
        new(room, source, size);

    private void Detach()
    {
        _tree.ProcessFrame -= Step;
        _layer.Draw -= Draw;
        _layer.TreeExiting -= Detach;
    }

    private void Step()
    {
        if (!GodotObject.IsInstanceValid(_room) || !ReferenceEquals(NCombatRoom.Instance, _room) ||
            !CombatManager.Instance.IsInProgress)
        {
            if (GodotObject.IsInstanceValid(_layer)) _layer.QueueFree();
            return;
        }
        _layer.Visible = !KnowledgeStage.Paused;
        if (_tree.Paused || !_layer.Visible) return;
        _age += (float)Math.Min(.05, _room.GetProcessDeltaTime());
        if (_age > 1.46f) _layer.ZIndex = -9;
        _layer.QueueRedraw();
    }

    private static float Unit(float v) => Mathf.Clamp(v, 0, 1);
    private static float Smooth(float v) => Mathf.SmoothStep(0, 1, Unit(v));
    private static float Noise(int i, int seed) => KnowledgeStage.Hash(i, seed);

    internal float[] Advance(float t)
    {
        _phase = t;
        // A loop will catch for part of its course before slipping. Offset
        // neighbouring courses so the edge pulls apart in scalloped tongues.
        for (int i = 0; i < Columns; i++)
        {
            float weight = Mathf.Sin(Mathf.Pi * t);
            float ridge = .074f * Mathf.Cos(i * .83f + t * 9.2f) +
                .048f * Mathf.Sin(i * 2.71f - t * 12.4f) + .051f * (Noise(i, 2) - .5f);
            float course = (t * 1.2f - .1f + weight * ridge) * 21;
            float rung = Mathf.Floor(course);
            float snap = rung + Smooth((course - rung - .20f) * 1.4f);
            _front[i] = Mathf.Max(t == 0 ? -100 : _front[i], snap * _size.Y / 21);
        }
        return _front;
    }

    internal static readonly Color Red = new("fe3e4e"), Green = new("41f798");
    private void Draw()
    {
        var top = _source - _size / 2;
        float pitch = _size.X / Columns;
        var view = _room.Size;
        for (int col = 0; col < Columns; col++)
        {
            float edge = _front[col];
            float phase = _phase * 33 + col * 3.2f;
            var at = top + new Vector2((col + .5f) * pitch, edge - 5 - 4 * Mathf.Cos(phase));
            var color = col % 2 == 0 ? Red : Green;
            if (edge > 0 && edge < _size.Y && _phase < 1 && _age < 1.40f)
            {
                // A tiny interlocking loop still attached to the paper.
                float pulse = .5f + .5f * Mathf.Sin(phase);
                float reach = (6 + 17 * pulse) * (.67f + .62f * Noise(col, 53));
                var pull = new Vector2((col - 8.5f) * .85f + 6 * Mathf.Sin(phase * .73f), -reach);
                var join = top.Y + _front[Math.Min(col + 1, Columns - 1)] - at.Y;
                float slipY = Mathf.Clamp(join, -16, 16);
                for (int p = 0; p < _loop.Length; p++)
                {
                    float u = p / 12f;
                    _loop[p] = at + new Vector2(pitch * (u - .43f + .22f * Mathf.Sin(u * Mathf.Tau)),
                        7 + u * slipY) + pull * Mathf.Sin(u * Mathf.Pi);
                }
                _layer.DrawPolyline(_loop, new Color(color, .23f), 3.4f, true);
                _layer.DrawPolyline(_loop, color.Lightened(.07f), 1.4f, true);
                for (int j = 0; j < 3; j++)
                {
                    int n = col * 3 + j;
                    var point = at + new Vector2((j - 1) * 3.6f, 4 + 8 * Noise(n, 27));
                    _layer.DrawLine(point, point + pull * Noise(n, 17), new Color(color, .64f), 1, true);
                }
            }
            for (int row = 0; row < Rows; row++)
            {
                int i = col + row * Columns;
                float seed = Noise(i, 82);
                float launch = .067f + (row + .1f + .67f * Noise(i, 17)) * .145f;
                float dt = _age - launch;
                if (dt < 0) continue;
                float lockTime = .071f + seed * .08f;
                if (dt < lockTime || _released[i] == Vector2.Zero) _released[i] = at;
                float slip = Smooth((dt - lockTime) / .64f);
                float draw = Unit(dt / (.53f + seed * .24f));
                float tail = slip * (.46f + .46f * Noise(i, 3));
                var axis = Vector2.FromAngle((col + .5f - Columns * .5f) * .145f - Mathf.Pi / 2 +
                    row * 1.06f * (col % 2 == 0 ? 1 : -1) + seed * .31f);
                var target = view / 2 + axis * view * new Vector2(.64f, .68f) +
                    Vector2.FromAngle(_age * .18f + i) * 55;
                var origin = _released[i];
                var b = origin + new Vector2((col - 8.5f) * 14, -170 - seed * 120);
                var d = target - axis.Rotated(.84f * Mathf.Sin(i + _age * .35f)) * (220 + seed * 480);
                for (int j = 0; j < _curve.Length; j++)
                {
                    var u = Mathf.Lerp(tail, draw, j / 32f);
                    float tune = u * 36 + i - _age * 15;
                    float slack = (1 - slip) * Mathf.Sin(u * Mathf.Pi) * (18 + 24 * seed);
                    var kink = new Vector2(Mathf.Sin(tune), .7f * Mathf.Cos(tune)) * slack;
                    _curve[j] = origin.BezierInterpolate(b, d, target, u) + kink +
                        axis.Orthogonal() * (Mathf.Sin(u * 10 + _age * 2 + i) * u * 21);
                }
                float alpha = (.65f + .25f * seed) * (1 - .8f * slip);
                if (slip < .14f)
                    _layer.DrawPolyline(_curve, new Color(color, alpha * .24f), 4.2f, true);
                _layer.DrawPolyline(_curve, new Color(color, alpha), 1.1f + .65f * seed, true);
                if (dt < lockTime) _layer.DrawCircle(at, 1.82f, new Color(color.Lightened(.39f), alpha));
            }
        }
    }
}
