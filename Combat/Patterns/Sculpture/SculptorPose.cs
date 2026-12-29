using Godot;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

// Keep the live monster, animator, voice and attack particles. Adjust world
// matrices after Spine solves its constraints. The next frame starts fresh.
internal sealed class SculptorPose : IDisposable
{
    private readonly Node2D _body;
    private readonly Control _inside;
    private readonly Transform2D _home;
    private readonly int _z;
    private readonly bool _relative, _visible;
    private readonly Callable _pose;
    private readonly Dictionary<string, Joint> _bones = [];
    private readonly Vector2 _homeFeet;
    private readonly Vector2 _homeScale;
    private Vector2 _target;
    private float _weight, _swing, _tilt;
    private bool _thinking, _holding, _connected;
    private Transform2D? _returnFrom;
    internal Vector2 Feet { get; private set; }

    private sealed class Joint(GodotObject bone)
    {
        internal Vector2 Point => new(bone.Call("get_world_x").AsSingle(), bone.Call("get_world_y").AsSingle());
        internal void Place(Vector2 at, float turn, float length = 1)
        {
            bone.Call("set_world_x", at.X);
            bone.Call("set_world_y", at.Y);
            var u = new Vector2(bone.Call("get_a").AsSingle(), bone.Call("get_c").AsSingle()).Rotated(turn) * length;
            var v = new Vector2(bone.Call("get_b").AsSingle(), bone.Call("get_d").AsSingle()).Rotated(turn);
            bone.Call("set_a", u.X);
            bone.Call("set_c", u.Y);
            bone.Call("set_b", v.X);
            bone.Call("set_d", v.Y);
        }
    }

    private Transform2D FieldTransform => _inside.GetGlobalTransformWithCanvas().AffineInverse() * _body.GetGlobalTransformWithCanvas();

    private SculptorPose(Node2D body, Control inside)
    {
        _body = body;
        _inside = inside;
        _home = body.Transform;
        _homeFeet = Feet = FieldTransform.Origin;
        _homeScale = FieldTransform.Scale;
        _z = body.ZIndex;
        _relative = body.ZAsRelative;
        _visible = body.Visible;
        _pose = Callable.From<GodotObject>(_ => Adjust());
    }

    internal static SculptorPose? Bind(DevotedSculptor enemy, Control inside)
    {
        if (NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody() is not { } body) return null;
        var pose = new SculptorPose(body, inside);
        if (!body.HasMethod("get_skeleton") || !body.HasSignal("world_transforms_changed") ||
            body.Call("get_skeleton").AsGodotObject() is not { } skeleton) return pose;
        foreach (var item in skeleton.Call("get_bones").AsGodotArray())
        {
            var bone = item.AsGodotObject();
            if (!bone.HasMethod("set_a") || !bone.HasMethod("set_world_x")) return pose;
            var name = bone.Call("get_data").AsGodotObject().Call("get_bone_name").AsString();
            pose._bones[name] = new Joint(bone);
        }
        pose._connected = body.Connect("world_transforms_changed", pose._pose) == Error.Ok;
        return pose;
    }

    internal void Move(Vector2 at, float mix, float scale, float angle, bool coverSoul = false)
    {
        if (!GodotObject.IsInstanceValid(_body)) return;
        Feet = at;
        _body.ZAsRelative = false;
        _body.ZIndex = coverSoul ? 5 : 2;
        _body.GlobalTransform = _inside.GetGlobalTransform() *
            new Transform2D(angle, _homeScale.Lerp(Vector2.One * (.25f * scale), mix), 0, at);
    }

    internal void Think(float weight, float tilt) =>
        (_thinking, _holding, _weight, _tilt) = (true, false, weight, tilt);

    internal void Aim(Vector2 target, float weight, float swing) =>
        (_thinking, _holding, _target, _weight, _swing) = (false, false, target, weight, swing);

    internal void Hold(Vector2 hand, float weight) =>
        (_thinking, _holding, _target, _weight, _tilt) = (false, true, hand, weight, 0);

    private void Adjust()
    {
        if ((_weight <= 0 && _tilt <= 0) || !GodotObject.IsInstanceValid(_inside) || !_bones.TryGetValue("head", out var head)) return;
        var inverse = FieldTransform.AffineInverse();
        if (_thinking)
        {
            if (_tilt > 0) head.Place(head.Point + new Vector2(-32, 52) * _tilt, -.23f * _tilt);
            Reach("b", head.Point + new Vector2(-185, 216), _weight, -.62f);
        }
        else if (_holding)
            Reach("b", inverse * (_target + new Vector2(17, 26)), _weight, -.36f);
        else
        {
            var rise = 55 * Mathf.Abs(Mathf.Sin(Mathf.Pi * _swing));
            Reach("b", inverse * (_target + new Vector2(44, -15)), _weight, -.12f);
            Reach("f", inverse * (_target + new Vector2(100, -66 - rise)), _weight, .32f - rise * .011f);
        }
    }

    // Preserve the wrist accessories as a rigid group and bend at the elbow.
    private void Reach(string side, Vector2 target, float weight, float turn)
    {
        if (weight <= 0 || !_bones.TryGetValue("arm_upper_" + side, out var upper) ||
            !_bones.TryGetValue("arm_lower_" + side, out var lower) || !_bones.TryGetValue("hand_" + side, out var hand)) return;
        var shoulder = upper.Point;
        var elbow = lower.Point;
        var wrist = hand.Point;
        var dest = wrist.Lerp(target, weight);
        float a = elbow.DistanceTo(shoulder), b = wrist.DistanceTo(elbow);
        var axis = (dest - shoulder).LimitLength((a + b) * 1.04f);
        dest = shoulder + axis;
        if (a < 1 || b < 1 || axis.LengthSquared() < 1) return;
        float reach = axis.Length();
        float along = Mathf.Clamp((a * a + reach * reach - b * b) / (2 * reach), .12f * reach, .88f * reach);
        float bend = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
        var hinge = shoulder + axis.Normalized() * along + axis.Normalized().Orthogonal() * (side == "b" ? bend : -bend);
        hinge = elbow.Lerp(hinge, weight);
        upper.Place(shoulder, (elbow - shoulder).AngleTo(hinge - shoulder), (hinge - shoulder).Length() / a);
        lower.Place(hinge, (wrist - elbow).AngleTo(dest - hinge), (dest - hinge).Length() / b);
        turn *= weight;
        hand.Place(dest, turn);
        void Follow(string name)
        {
            if (_bones.TryGetValue(name, out var prop)) prop.Place(dest + (prop.Point - wrist).Rotated(turn), turn);
        }
        if (side == "f") Follow("hammer");
        else { Follow("chisel"); Follow("chisel_head"); }
    }

    internal void Cover(bool paused)
    {
        if (GodotObject.IsInstanceValid(_body)) _body.Visible = _visible && !paused;
    }

    internal void Return(float t)
    {
        if (!GodotObject.IsInstanceValid(_body)) return;
        _returnFrom ??= _body.Transform;
        _body.Transform = _returnFrom.Value.InterpolateWith(_home, t);
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_body)) return;
        if (_connected) _body.Disconnect("world_transforms_changed", _pose);
        _body.Transform = _home;
        _body.ZIndex = _z;
        _body.ZAsRelative = _relative;
        _body.Visible = _visible;
    }
}
