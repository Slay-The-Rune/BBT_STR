using Godot;

namespace BBT_STR.Combat.Patterns;

/// <summary>Pose the live six-arm rig after animation and constraints, using
/// its native world coordinates. No second creature, atlas or exported pose.
/// A frame starts from Spine's fresh world transforms. Local bones are untouched.</summary>
internal sealed partial class KnowledgeRig : IDisposable
{
    private readonly Node2D _body;
    private readonly Control _inside;
    private readonly Callable _after;
    private readonly Dictionary<string, Joint> _joints = [];
    private readonly List<Arm> _arms = [];
    private readonly List<(CanvasItem Mesh, int Order, bool Relative, Color Ink, bool Visible, string Slot)> _hands = [];
    private CanvasItem[] _meshes = [];
    private GodotObject? _skeleton;
    private int _layer = -1;
    private readonly List<(CanvasItem Mesh, int Z)> _covered = [];
    private bool _wrapped;
    internal bool Offering { get; set; }
    private bool _hooked;

    private sealed class Joint(string name, string parent, GodotObject bone)
    {
        // A single shake samples the torso and all six chains twice per frame.
        // Keep the native method names alive instead of interning a fresh Godot
        // wrapper on every matrix read and write.
        private static readonly StringName ReadX = "get_world_x", ReadY = "get_world_y",
            WriteX = "set_world_x", WriteY = "set_world_y",
            ReadA = "get_a", ReadB = "get_b", ReadC = "get_c", ReadD = "get_d",
            WriteA = "set_a", WriteB = "set_b", WriteC = "set_c", WriteD = "set_d";
        internal readonly string Name = name, Parent = parent;
        internal readonly GodotObject Bone = bone;

        internal Vector2 Position => new(Bone.Call(ReadX).AsSingle(), Bone.Call(ReadY).AsSingle());

        internal float Turn(Vector2 direction) =>
            new Vector2(Bone.Call(ReadA).AsSingle(), Bone.Call(ReadC).AsSingle()).AngleTo(direction);

        private void Write(StringName method, float value)
        {
            ReadOnlySpan<Variant> argument = [value];
            Bone.Call(method, argument);
        }

        internal void Place(Vector2 at, float rotation = 0, float scale = 1, float depth = 1)
        {
            Write(WriteX, at.X);
            Write(WriteY, at.Y);
            if (rotation == 0 && scale == 1) return;
            var u = new Vector2(Bone.Call(ReadA).AsSingle(), Bone.Call(ReadC).AsSingle()).Rotated(rotation) * scale;
            var v = new Vector2(Bone.Call(ReadB).AsSingle(), Bone.Call(ReadD).AsSingle()).Rotated(rotation) * scale;
            u.Y *= depth; v.Y *= depth;
            Write(WriteA, u.X); Write(WriteB, v.X);
            Write(WriteC, u.Y); Write(WriteD, v.Y);
        }
    }

    private sealed class Arm(int id, Joint baseJoint, Joint wrist, Joint tip, Joint[] flesh, Joint[] digits)
    {
        internal readonly int Id = id;
        internal Vector2 StartPoint => baseJoint.Position;
        internal readonly int Side = id < 4 ? 1 : -1;
        internal Vector2 Aim;
        internal float Angle, Scale = 1, Mix;
        internal float Spread, Curl, FrameGrip;
        private readonly Joint[] _knuckles = digits.Where(j => j.Name.EndsWith("_a", StringComparison.Ordinal) && j != wrist).ToArray();
        private readonly Vector2[] _base = new Vector2[digits.Length];

        private int FingerOf(Joint joint)
        {
            for (int i = 0; i < _knuckles.Length; i++)
                if (joint == _knuckles[i] || joint.Parent == _knuckles[i].Name) return i;
            return -1;
        }

        internal void Seek(Vector2 p, float angle, float weight, float scale = 1)
        {
            (Aim, Angle, Scale, Mix) = (p, angle, scale, Mathf.Clamp(weight, 0, 1));
        }

        // These two arms fold back toward the chest in the idle pose. Pulling
        // them straight across the old elbow reverses the forearm mesh. Lay
        // their bend joints out along a new curve, with the same end tangents.
        private void Offer(Vector2 a, Vector2 b)
        {
            var outside = Vector2.Right * Side;
            var h = Mathf.Max(245, Mathf.Abs(b.Y - a.Y));
            var first = a + outside * (h * .55f + 190) - Vector2.Down * h * .10f;
            var second = b + outside * 560 + Vector2.Down * h * .08f;
            foreach (var joint in flesh)
            {
                var u = joint.Name switch
                {
                    "arm_3_upper" or "arm_3_bend_2" or "arm_6_upper" or "arm_6_bend_2" => .21f,
                    "arm_3_bend_2b" or "arm_6_bend_3" => .39f,
                    "arm_3_lower" or "arm_3_bend_3" or "arm_6_lower" or "arm_6_bend_4" => .60f,
                    "arm_3_bend_4" or "arm_6_bend_5" => .80f,
                    "arm_3_bend_5" or "arm_6_bend_6" => 1f,
                    _ => 0f
                };
                var p = a.BezierInterpolate(first, second, b, u);
                var along = a.BezierDerivative(first, second, b, u);
                joint.Place(joint.Position.Lerp(p, Mix), joint.Turn(along) * Mix);
            }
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
            if (Id is 3 or 6) Offer(a, fieldToBone * Aim);
            else foreach (var joint in flesh)
            {
                var old = joint.Position;
                var ratio = Mathf.Clamp((old - a).Dot(axis) / denom, 0, 1);
                joint.Place(old + (dest - b) * ratio);
            }
            if (FrameGrip > 0 && Id is 3 or 6)
            {
                // Both middle palms are normally clasped in front of the ribs.
                // Open them around the side rail, keeping each finger chain intact.
                for (int i = 0; i < _knuckles.Length; i++) _base[i] = _knuckles[i].Position;
                foreach (var joint in digits)
                {
                    int finger = FingerOf(joint);
                    if (finger < 0)
                    {
                        joint.Place(dest + (joint.Position - b).Rotated(rotate) * scale, rotate, scale);
                        continue;
                    }
                    var knuckle = _base[finger];
                    var n = joint.Name;
                    float open = n.StartsWith("thumb", StringComparison.Ordinal) ? .78f :
                        n.StartsWith("pinky", StringComparison.Ordinal) ? -.25f :
                        n.StartsWith("index", StringComparison.Ordinal) ? .16f : 0;
                    float fan = open * FrameGrip * Side;
                    var jointBase = (knuckle - b).Rotated(rotate + fan * .44f);
                    var distal = (joint.Position - knuckle).Rotated(rotate + fan);
                    joint.Place(dest + (jointBase + distal) * scale, rotate + fan, scale);
                }
                return;
            }
            if (Spread <= 0 || Id != 1)
            {
                foreach (var joint in digits)
                    joint.Place(dest + (joint.Position - b).Rotated(rotate) * scale, rotate, scale);
                return;
            }

            // Spread proximal phalanges around their own knuckles. The distal
            // joint foreshortens separately as it curls towards the viewer.
            for (int i = 0; i < _knuckles.Length; i++) _base[i] = _knuckles[i].Position;
            foreach (var joint in digits)
            {
                var idx = FingerOf(joint);
                if (idx < 0) { joint.Place(dest + (joint.Position - b).Rotated(rotate) * scale, rotate, scale); continue; }
                var digit = _knuckles[idx].Name.Split('_')[0];
                var fan = digit switch { "thumb" => -.76f, "index" => -1.23f, "middle" => -.58f, "ring" => .046f, _ => .61f };
                var reach = digit switch { "thumb" => .88f, "index" => .94f, "middle" => 1f, "ring" => .97f, _ => .86f };
                var distal = joint != _knuckles[idx];
                bool thumb = digit == "thumb";
                var fold = Mathf.Clamp(Curl * (distal ? (thumb ? 1.45f : 1.22f) : 1.04f), 0, 1);
                var bend = Spread * fan + fold * (digit switch
                {
                    "thumb" => 2.26f,
                    "pinky" => -.64f,
                    "ring" => -.22f,
                    "middle" => .12f,
                    _ => .51f
                });
                var knuckle = dest + (_base[idx] - b).Rotated(rotate) * scale;
                var extension = (joint.Position - _base[idx]).Rotated(rotate + bend) * scale;
                float hook = distal ? fold * fold * (thumb ? .48f : -.13f) : 0;
                extension.Y *= 1 - fold * (thumb ? .32f : .39f);
                joint.Place(knuckle + extension, rotate + bend + hook, scale * Mathf.Lerp(1, reach, Spread),
                    1 - fold * (thumb ? .18f : distal ? .43f : .23f));
            }
        }
    }

    private KnowledgeRig(Node2D body, Control inside)
    {
        _body = body;
        _inside = inside;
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
        // The installed rig exposes one SpineMesh2D per slot. Only the hands
        // can cross the outer rim. If an engine update batches them differently,
        // keep the entire monster behind the play area.
        _meshes = _body.GetChildren(true).OfType<CanvasItem>().Where(m => m.IsClass("SpineMesh2D")).ToArray();
        foreach (var v in skeleton.Call("get_slots").AsGodotArray())
        {
            var slot = v.AsGodotObject();
            var name = slot.Call("get_data").AsGodotObject().Call("get_name").AsString();
            if (name.StartsWith("thought ", StringComparison.Ordinal) && int.TryParse(name.AsSpan(8), out var n) && n is >= 1 and <= 5)
                _thoughts[n - 1] = slot;
        }
        _hooked = _body.Connect("world_transforms_changed", _after) == Error.Ok;
        return _hooked;
    }

    // A rig's setup slot list and current draw order differ. Only promote hand
    // meshes. No body, root, head, torso or Creature transform is ever written.
    private void Layers(int layer)
    {
        if (_layer == layer) return;
        foreach (var (mesh, order, relative, ink, visible, _) in _hands)
        {
            if (!GodotObject.IsInstanceValid(mesh)) continue;
            mesh.ZAsRelative = relative;
            mesh.ZIndex = order;
            mesh.SelfModulate = ink;
            mesh.Visible = visible;
        }
        _hands.Clear();
        _layer = layer;
        if (layer == 0 || !GodotObject.IsInstanceValid(_skeleton) || !_skeleton!.HasMethod("get_draw_order")) return;
        var slots = _skeleton.Call("get_draw_order").AsGodotArray();
        if (_meshes.Length != slots.Count) return;
        for (int i = 0; i < slots.Count; i++)
        {
            var name = slots[i].AsGodotObject().Call("get_data").AsGodotObject().Call("get_name").AsString();
            bool strand = layer == 2 && (name.StartsWith("arm_3_", StringComparison.Ordinal) ||
                name.StartsWith("arm_6_", StringComparison.Ordinal));
            bool support = Offering && layer == 1 && name is "arm_3_c" or "arm_6_c";
            if (layer != 4 && !strand && !support && (!name.StartsWith("hand_", StringComparison.Ordinal) || name.Length < 7)) continue;
            var mesh = _meshes[i];
            if (!GodotObject.IsInstanceValid(mesh)) continue;
            _hands.Add((mesh, mesh.ZIndex, mesh.ZAsRelative, mesh.SelfModulate, mesh.Visible, name));
            if (strand) { mesh.Hide(); continue; }
            mesh.ZAsRelative = false;
            mesh.ZIndex = support ? 2 : layer == 1 && Offering && name[5] is '3' or '6' ? 8 : layer == 4 ? 23 : layer == 3 ? 64 : layer == 2 && name[5] is '3' or '6' ? 76 : 4;
        }
    }

    private bool Valid => GodotObject.IsInstanceValid(_body) && GodotObject.IsInstanceValid(_inside)
        && _body.IsInsideTree() && _inside.IsInsideTree();
    private Transform2D RoomTransform => _inside.GetGlobalTransformWithCanvas().AffineInverse() * _body.GetGlobalTransformWithCanvas();
    internal Vector2 Chest => RoomTransform * new Vector2(0, -906);
    internal Vector2 Brain => RoomTransform * ((_joints.GetValueOrDefault("bug")?.Position ?? Vector2.Zero) + new Vector2(0, -195));
    internal Vector2 Shoulder(int arm) => RoomTransform * (_joints.GetValueOrDefault(arm == 0 ? "shoulder_3" : "shoulder_6")?.Position ?? new Vector2(arm == 0 ? 320 : -194, -1340));

    private void Pose()
    {
        if (!Valid || !GodotObject.IsInstanceValid(_joints["root"].Bone)) return;
        var fieldToBone = RoomTransform.AffineInverse();
        if (_mending) LeanIntoFrame(fieldToBone);
        foreach (var arm in _arms) arm.Apply(fieldToBone);
        if (_excited >= 0 && _thoughts[_excited] is { } slot)
            slot.Call("set_color", new Color(1, 1, 1, _pulse));
    }

    internal void Cover(bool blocked)
    {
        if (blocked)
        {
            foreach (var item in _hands)
            {
                if (!GodotObject.IsInstanceValid(item.Mesh)) continue;
                _covered.Add((item.Mesh, item.Mesh.ZIndex));
                item.Mesh.ZIndex = -12;
            }
        }
        else
        {
            foreach (var (mesh, z) in _covered) if (GodotObject.IsInstanceValid(mesh)) mesh.ZIndex = z;
            _covered.Clear();
        }
    }

    internal void Cradle(Vector2 center, float weight, float spread, float open)
    {
        if (!Valid) return;
        Layers(_wrapped ? 2 : 1);
        foreach (var arm in _arms)
        {
            if (arm.Id is 3 or 6 && _wrapped) continue;
            int side = arm.Side;
            int row = arm.Id is 2 or 5 ? -1 : arm.Id is 3 or 6 ? 0 : 1;
            var closed = new Vector2(side * 24, row * 53 + 36);
            var extended = row == 0
                ? new Vector2(side * (236 + open * 133), 108 + open * 76)
                : new Vector2(side * (252 - open * 92), row * (189 + open * 4));
            if (Offering)
                extended = row == 0 ? new Vector2(side * 305, KnowledgeRules.RevealLine(open) + 10)
                    : new Vector2(side * 412, row * 232);
            var angle = row == 0 ? (side > 0 ? -Mathf.Pi : 0) + side * (.20f - .13f * open)
                : (side > 0 ? -Mathf.Pi + row * .18f : -row * .18f);
            if (Offering && row == 0) angle = side > 0 ? -Mathf.Pi - .04f : .092f;
            var a = Mathf.LerpAngle(-Mathf.Pi * .5f, angle, spread);
            arm.Seek(center + closed.Lerp(extended, spread), a, weight,
                Mathf.Lerp(.81f, row == 0 ? (Offering ? 1.91f : 1.34f) : 1.04f, spread));
        }
    }

    internal void Wrap(int index, Vector2 palm, Vector2 tangent, float reach, bool inFront)
    {
        _wrapped = true;
        Layers(2);
        var digit = index == 0 ? '3' : '6';
        foreach (var item in _hands)
        {
            if (item.Slot[0] == 'h' && item.Slot[5] == digit)
                item.Mesh.ZIndex = inFront ? 76 : -2;
        }
        _arms[index == 0 ? 2 : 5].Seek(palm, tangent.Angle(), 1, Mathf.Lerp(1.34f, 1.04f, reach));
    }
    internal void Unwrap() { _wrapped = false; Layers(1); Excite(-1, 0); }

    public void Dispose()
    {
        Cover(false);
        Excite(-1, 0);
        RestoreMotion();
        Layers(0);
        if (GodotObject.IsInstanceValid(_body) && _hooked && _body.IsConnected("world_transforms_changed", _after))
            _body.Disconnect("world_transforms_changed", _after);
    }
}
