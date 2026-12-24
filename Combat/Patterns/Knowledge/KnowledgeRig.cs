using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Pose the live six-arm rig after animation and constraints, using
/// its native world coordinates. No second creature, atlas or exported pose.
/// A frame starts from Spine's fresh world transforms. Local bones are untouched.</summary>
internal sealed class KnowledgeRig : IDisposable
{
    private readonly Node2D _body;
    private readonly Control _inside;
    private readonly Transform2D _home;
    private readonly Color _tint;
    private readonly int _z;
    private readonly bool _relative;
    private readonly Callable _after;
    private readonly Dictionary<string, Joint> _joints = [];
    private readonly List<Arm> _arms = [];
    private readonly List<(CanvasItem Mesh, int Order, bool Relative)> _hands = [];
    private CanvasItem[] _meshes = [];
    private GodotObject? _skeleton;
    private int _layer = -1;
    private Joint[] _hood = [];
    private float _weight, _tilt, _rise, _sway;
    private bool _hooked;

    private sealed class Joint(string name, string parent, GodotObject bone)
    {
        internal readonly string Name = name, Parent = parent;
        internal readonly GodotObject Bone = bone;

        internal Vector2 Position => new(Bone.Call("get_world_x").AsSingle(), Bone.Call("get_world_y").AsSingle());

        internal void Place(Vector2 at, float rotation = 0, float scale = 1)
        {
            Bone.Call("set_world_x", at.X);
            Bone.Call("set_world_y", at.Y);
            if (rotation == 0 && scale == 1) return;
            var u = new Vector2(Bone.Call("get_a").AsSingle(), Bone.Call("get_c").AsSingle()).Rotated(rotation) * scale;
            var v = new Vector2(Bone.Call("get_b").AsSingle(), Bone.Call("get_d").AsSingle()).Rotated(rotation) * scale;
            Bone.Call("set_a", u.X); Bone.Call("set_b", v.X);
            Bone.Call("set_c", u.Y); Bone.Call("set_d", v.Y);
        }
    }

    private sealed class Arm(int id, Joint baseJoint, Joint wrist, Joint tip, Joint[] flesh, Joint[] digits)
    {
        internal readonly int Id = id;
        internal readonly int Side = id < 4 ? 1 : -1;
        internal Vector2 Aim;
        internal float Angle, Scale = 1, Mix;

        internal void Seek(Vector2 p, float angle, float weight, float scale = 1)
        {
            (Aim, Angle, Scale, Mix) = (p, angle, scale, Mathf.Clamp(weight, 0, 1));
        }

        internal void Apply(Transform2D fieldToBone)
        {
            if (Mix <= 0) return;
            var a = baseJoint.Position;
            var b = wrist.Position;
            var dest = b.Lerp(fieldToBone * Aim, Mix);
            var toward = fieldToBone.BasisXform(Vector2.FromAngle(Angle));
            var rotate = (tip.Position - b).AngleTo(toward) * Mix;
            var scale = Mathf.Lerp(1, Scale, Mix);
            var axis = b - a;
            var denom = Mathf.Max(axis.LengthSquared(), 1);
            // Preserve the long curves at the elbow but pin both ends to the
            // shoulder and the newly posed wrist. Keep fingers rigid as a group.
            foreach (var joint in flesh)
            {
                var old = joint.Position;
                var ratio = Mathf.Clamp((old - a).Dot(axis) / denom, 0, 1);
                joint.Place(old + (dest - b) * ratio);
            }
            foreach (var joint in digits)
                joint.Place(dest + (joint.Position - b).Rotated(rotate) * scale, rotate, scale);
        }
    }

    private KnowledgeRig(Node2D body, Control inside)
    {
        _body = body;
        _inside = inside;
        _home = body.Transform;
        _tint = body.Modulate;
        _z = body.ZIndex;
        _relative = body.ZAsRelative;
        _after = Callable.From<GodotObject>(_ => Pose());
    }

    internal static KnowledgeRig? Bind(Node2D? body, Control inside)
    {
        if (body == null || !GodotObject.IsInstanceValid(body) || !body.HasSignal("world_transforms_changed")
            || !body.HasMethod("get_skeleton")) return null;
        var rig = new KnowledgeRig(body, inside);
        try
        {
            if (rig.Load()) return rig;
        }
        catch (Exception ex) { MainFile.Logger.Warn("Knowledge Demon rig unavailable: " + ex.Message); }
        rig.Dispose();
        return null;
    }

    private static string NameOf(GodotObject? bone) =>
        bone?.Call("get_data").AsGodotObject()?.Call("get_bone_name").AsString() ?? "";

    private bool Load()
    {
        var skeleton = _skeleton = _body.Call("get_skeleton").AsGodotObject();
        if (skeleton == null) return false;
        foreach (var entry in skeleton.Call("get_bones").AsGodotArray())
        {
            var bone = entry.AsGodotObject();
            if (!bone.HasMethod("set_world_x") || !bone.HasMethod("set_a")) return false;
            var name = NameOf(bone);
            _joints[name] = new Joint(name, NameOf(bone.Call("get_parent").AsGodotObject()), bone);
        }
        bool ChildOf(Joint joint, string root)
        {
            for (Joint? j = joint; j != null; j = _joints.GetValueOrDefault(j.Parent))
                if (j.Name == root) return true;
            return false;
        }
        for (int id = 1; id <= 6; id++)
        {
            var start = id is 3 or 6 ? "shoulder_" + id :
                id == 4 ? "arm_4_upper" : "arm_upper_" + id;
            // In the shipped skeleton the third wrist is named hand_2_a.
            var wrist = id switch { 3 => "hand_2_a", 6 => "hand_6_a", _ => "hand_" + id };
            if (!_joints.TryGetValue(start, out var a) || !_joints.TryGetValue(wrist, out var b) ||
                !_joints.TryGetValue($"middle_{id}_b", out var c)) return false;
            var digits = _joints.Values.Where(j => ChildOf(j, wrist)).ToArray();
            var flesh = _joints.Values.Where(j => ChildOf(j, start) && !ChildOf(j, wrist)).ToArray();
            _arms.Add(new Arm(id, a, b, c, flesh, digits));
        }
        _hood = _joints.Values.Where(j => ChildOf(j, "head")).ToArray();
        // The installed rig exposes one SpineMesh2D per slot. Only the hands
        // can cross the outer rim. If an engine update batches them differently,
        // keep the entire monster behind the play area.
        _meshes = _body.GetChildren(true).OfType<CanvasItem>().Where(m => m.IsClass("SpineMesh2D")).ToArray();
        _hooked = _body.Connect("world_transforms_changed", _after) == Error.Ok;
        return _hooked;
    }

    private void Layers(int layer)
    {
        if (_layer == layer) return;
        _layer = layer;
        foreach (var (mesh, z, relative) in _hands)
        {
            if (!GodotObject.IsInstanceValid(mesh)) continue;
            mesh.ZAsRelative = relative;
            mesh.ZIndex = z;
        }
        _hands.Clear();
        if (layer == 0 || !GodotObject.IsInstanceValid(_skeleton) || !_skeleton!.HasMethod("get_draw_order")) return;
        // Spine renders mesh i using drawOrder[i]. Setup slots have a different
        // order (and the order changes when the body burns).
        var slots = _skeleton.Call("get_draw_order").AsGodotArray();
        if (_meshes.Length != slots.Count) return;
        for (int i = 0; i < slots.Count; i++)
        {
            var name = slots[i].AsGodotObject().Call("get_data").AsGodotObject().Call("get_name").AsString();
            if (!name.StartsWith("hand_", StringComparison.Ordinal) || name.Length < 7) continue;
            var set = name[5] switch { '1' or '4' => 3, '2' or '5' => 1, '3' => 2, _ => 4 };
            var front = layer switch
            {
                1 => set == 3, // offer, cup
                2 => set == 2, // the reader's index
                3 => true,     // all three pairs
                _ => false
            };
            var mesh = _meshes[i];
            if (!front || !GodotObject.IsInstanceValid(mesh)) continue;
            _hands.Add((mesh, mesh.ZIndex, mesh.ZAsRelative));
            mesh.ZAsRelative = false;
            mesh.ZIndex = layer == 2 ? 40 : layer == 1 ? 76 : 61 + set;
        }
    }

    private bool Valid => GodotObject.IsInstanceValid(_body) && GodotObject.IsInstanceValid(_inside) &&
        _body.IsInsideTree() && _inside.IsInsideTree();

    internal Vector2? Point(string name) =>
        Valid && _joints.TryGetValue(name, out var joint) && GodotObject.IsInstanceValid(joint.Bone) ?
            _inside.GetGlobalTransformWithCanvas().AffineInverse() * (_body.GetGlobalTransformWithCanvas() * joint.Position)
            : null;

    internal Vector2? Brain => Point("bug") is { } stem ?
        stem + _inside.GetGlobalTransformWithCanvas().BasisXformInv(
            _body.GetGlobalTransformWithCanvas().BasisXform(new Vector2(0, -195))) : null;

    private void Pose()
    {
        if (!Valid || _weight <= 0 || !GodotObject.IsInstanceValid(_joints["root"].Bone)) return;
        var transform = _body.GetGlobalTransformWithCanvas().AffineInverse() * _inside.GetGlobalTransformWithCanvas();
        foreach (var arm in _arms) arm.Apply(transform);
        var pivot = _joints["head"].Position;
        var scale = 1 + .09f * _rise;
        foreach (var h in _hood)
        {
            var p = pivot + (h.Position - pivot).Rotated(_tilt) * scale;
            h.Place(p + new Vector2(_sway, -_rise * 74), _tilt, scale);
        }
    }

    private Vector2 Center => _inside.Size / 2;

    private void Frame(float weight, float factor, Vector2 focus, float alpha = 1)
    {
        if (!Valid || _body.GetParent() is not CanvasItem parent) return;
        _weight = weight;
        _body.ZAsRelative = false;
        _body.ZIndex = 35;
        _body.Modulate = new Color(_tint, _tint.A * alpha);
        var dest = _inside.GetGlobalTransformWithCanvas() *
            new Transform2D(0, Vector2.One * factor, 0, focus + Vector2.Down * (1060 * factor));
        _body.Transform = _home.InterpolateWith(parent.GetGlobalTransformWithCanvas().AffineInverse() * dest, weight);
    }

    internal void Offer(float weight, Vector2 left, Vector2 right, int watch)
    {
        Frame(weight, .35f, Center + Vector2.Down * 20);
        Layers(weight > .93f ? 1 : 0);
        _tilt = watch * .123f * weight;
        foreach (var arm in _arms)
        {
            var s = arm.Side;
            if (arm.Id is 1 or 4)
                arm.Seek((s > 0 ? right : left) + new Vector2(s * 237, 194), s > 0 ? -2.96f : -.18f, weight, 1.37f);
            else if (arm.Id is 2 or 5)
                arm.Seek(Center + new Vector2(s * 476, -34), s > 0 ? -1.78f : -1.36f, weight, 1.12f);
        }
    }

    internal void Dive(float t)
    {
        // The brain rides on the bug at the bottom of the figure. Follow that
        // socket into the page instead of centering the creature's chest.
        var zoom = Mathf.Lerp(.25f, .76f, t);
        Frame(t, zoom, Center - Vector2.Down * (843 * zoom));
        _body.ZIndex = 12;
        _tilt = -.13f * t;
    }

    internal void PointToLine(Vector2 point)
    {
        if (!Valid) return;
        Layers(2);
        foreach (var arm in _arms)
            if (arm.Id == 3) arm.Seek(point + new Vector2(181, 60), -2.91f, 1, .78f);
    }

    private static float Ease(float t) { t = Mathf.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    internal void Inspect(float weight, Vector2 soul, float score, bool releasing = false)
    {
        var aim = (soul - Center).LimitLength(158);
        var still = 1 - Ease((score + 1.4f) * 1.5f);
        _tilt = weight * (aim.X * .0014f * still + .042f);
        _sway = aim.X * .49f * still * weight;
        Frame(weight, .476f, Center + new Vector2(0, 30 + aim.Y * .097f * still), releasing ? 1 : Ease(weight * 2.7f));
        Layers(weight > .85f ? score > -.2f ? 3 : 1 : 0);
        foreach (var arm in _arms)
        {
            var s = arm.Side;
            int k = arm.Id is 2 or 5 ? 0 : arm.Id is 3 or 6 ? 1 : 2;
            var beat = score - k * KnowledgePalms.Interval;
            var strike = Ease((beat + .18f) / .18f);
            var recoil = Mathf.Sin(Mathf.Pi * Ease(beat / .25f));
            var prep = Mathf.Sin(Mathf.Pi * Ease((beat + .43f) / .28f));
            var from = k switch
            {
                0 => new Vector2(s * (463 + prep * 31), -154),
                1 => new Vector2(s * (325 + prep * 28), 53),
                _ => new Vector2(s * (349 + prep * 14), 202 + prep * 13)
            };
            var to = new Vector2(s * (46 + recoil * 9), -132 + k * 171 + recoil * 18);
            var initial = k switch { 0 => -1.57f + s * .4f, 1 => -1.57f + s * .18f, _ => s > 0 ? -3.02f : -.12f };
            arm.Seek(Center + from.Lerp(to, strike), Mathf.Lerp(initial, -1.57f - s * .11f, strike), weight,
                Mathf.Lerp(k == 2 ? 1.5f : 1.16f, 1.12f, strike));
        }
    }

    internal void Release(float weight)
    {
        Inspect(weight, Center, 2, releasing: true);
        if (weight < .85f) Layers(0);
    }

    internal void PointAt(Vector2 point, float weight)
    {
        Frame(weight, .355f, Center + new Vector2(-4, 10));
        _tilt = (point.X - Center.X) * .0011f;
        foreach (var arm in _arms)
            if (arm.Id == 5) arm.Seek(point + new Vector2(130, -43), 2.85f, weight);
    }

    internal void LookUp(float t, float remain)
    {
        _rise = t * remain;
        _sway = 0;
        _tilt = .055f * (1 - t) * remain;
        Frame((.82f + .18f * t) * remain, .355f, Center + new Vector2(-4, 10) - Vector2.Down * 31 * t);
        foreach (var arm in _arms) arm.Mix = arm.Id == 5 ? .82f * (1 - t) * remain : 0;
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_body)) return;
        Layers(0);
        if (_hooked && _body.IsConnected("world_transforms_changed", _after))
            _body.Disconnect("world_transforms_changed", _after);
        _body.Transform = _home;
        _body.ZAsRelative = _relative;
        _body.ZIndex = _z;
        _body.Modulate = _tint;
    }
}
