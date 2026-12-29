using Godot;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

// Keep the live monster, animator, voice and attack particles. Adjust world
// matrices after Spine solves its constraints. The next frame starts fresh.
internal sealed class SculptorPose : IDisposable
{
    private readonly NCreature _actor;
    private readonly Node2D _body;
    private readonly List<(GodotObject Slot, Color Tint)> _pick = [];
    private bool _hiddenPick, _swinging;
    private Action<Vector2>? _carry;
    private readonly Control _inside;
    private readonly Transform2D _home;
    private readonly int _z;
    private readonly bool _relative, _visible;
    private readonly Callable _pose;
    private readonly Dictionary<string, Joint> _bones = [];
    private readonly Vector2 _homeFeet;
    private readonly Vector2 _homeScale;
    private Vector2 _target;
    private float _weight, _tilt;
    private bool _thinking, _holding, _connected;
    private Transform2D? _returnFrom;
    internal Vector2 Feet { get; private set; }

    private sealed class Joint(GodotObject bone)
    {
        internal Vector2 Point => new(bone.Call("get_world_x").AsSingle(), bone.Call("get_world_y").AsSingle());
        internal Vector2 Axis => new(bone.Call("get_a").AsSingle(), bone.Call("get_c").AsSingle());
        internal void Place(Vector2 at, float turn, float length = 1)
        {
            bone.Call("set_world_x", at.X);
            bone.Call("set_world_y", at.Y);
            var u = Axis.Rotated(turn) * length;
            var v = new Vector2(bone.Call("get_b").AsSingle(), bone.Call("get_d").AsSingle()).Rotated(turn);
            bone.Call("set_a", u.X);
            bone.Call("set_c", u.Y);
            bone.Call("set_b", v.X);
            bone.Call("set_d", v.Y);
        }
    }

    private Transform2D FieldTransform => _inside.GetGlobalTransformWithCanvas().AffineInverse() * _body.GetGlobalTransformWithCanvas();

    private SculptorPose(NCreature actor, Node2D body, Control inside)
    {
        _actor = actor;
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
        if (NCombatRoom.Instance?.GetCreatureNode(enemy.Creature) is not { } actor ||
            actor.Visuals.GetCurrentBody() is not { } body) return null;
        var pose = new SculptorPose(actor, body, inside);
        if (!body.HasMethod("get_skeleton") || !body.HasSignal("world_transforms_changed") ||
            body.Call("get_skeleton").AsGodotObject() is not { } skeleton) return pose;
        foreach (var item in skeleton.Call("get_bones").AsGodotArray())
        {
            var bone = item.AsGodotObject();
            if (!bone.HasMethod("set_a") || !bone.HasMethod("set_world_x")) return pose;
            var name = bone.Call("get_data").AsGodotObject().Call("get_bone_name").AsString();
            pose._bones[name] = new Joint(bone);
        }
        foreach (var item in skeleton.Call("get_slots").AsGodotArray())
        {
            var slot = item.AsGodotObject();
            var name = slot.Call("get_data").AsGodotObject().Call("get_name").AsString();
            if (name is "pick" or "chisel head")
                pose._pick.Add((slot, slot.Call("get_color").AsColor()));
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

    // The shipped attack spans 22 frames. The native spark and attack event
    // are both keyed at frame 9. Sampling the track keeps pauses, strike sounds
    // and damage aligned even when waiting for a multiplayer acknowledgement.
    internal const float Contact = 9f / 30f, Length = 22f / 30f;
    internal static readonly Vector2 Tip = new(-265, -110);
    internal static readonly Vector2 Hammer = new(-249, -164);

    internal void BeginBlow(Action<Vector2>? carry = null)
    {
        if (!GodotObject.IsInstanceValid(_body) || !GodotObject.IsInstanceValid(_actor)) return;
        _weight = _tilt = 0;
        _holding = _thinking = false;
        _actor.SetAnimationTrigger("Attack");
        var spine = _actor.SpineAnimation;
        if (spine.GetCurrentAnimationName() != "attack") spine.SetAnimation("attack", loop: false);
        using var entry = spine.GetCurrentTrack();
        if (entry?.GetAnimationName() != "attack") return;
        _carry = carry;
        _swinging = true;
        entry.SetMixDuration(.05f);
        entry.SetTimeScale(0);
        entry.SetTrackTime(0);
    }

    internal void Swing(float time)
    {
        if (!_swinging || !GodotObject.IsInstanceValid(_body)) return;
        using var track = _actor.SpineAnimation.GetCurrentTrack();
        if (track?.GetAnimationName() == "attack")
            track.SetTrackTime(Mathf.Min(time, Length - .001f));
    }

    internal void EndBlow()
    {
        _carry = null;
        if (!_swinging) return;
        _swinging = false;
        if (!GodotObject.IsInstanceValid(_body) || !GodotObject.IsInstanceValid(_actor)) return;
        using var track = _actor.SpineAnimation.GetCurrentTrack();
        if (track?.GetAnimationName() != "attack") return;
        track.SetTimeScale(1);
        if (_actor.Entity.IsAlive) _actor.SetAnimationTrigger("Idle");
    }

    internal void LeavePin(bool pinned)
    {
        if (pinned) _carry = null;
        if (_hiddenPick == pinned) return;
        _hiddenPick = pinned;
        foreach (var (slot, tint) in _pick)
            if (GodotObject.IsInstanceValid(slot))
                slot.Call("set_color", pinned ? Colors.Transparent : tint).Dispose();
    }

    internal void Hold(Vector2 hand, float weight) =>
        (_thinking, _holding, _target, _weight, _tilt) = (false, true, hand, weight, 0);

    private void Adjust()
    {
        // Follow the moving grip after Spine's constraints, including the
        // short downward arc between frames eight and nine of the first blow.
        if (_carry != null && GodotObject.IsInstanceValid(_inside) && _bones.TryGetValue("chisel", out var pick))
            _carry(FieldTransform * (pick.Point + pick.Axis.Normalized() * 52));
        if (_hiddenPick)
            foreach (var (slot, _) in _pick)
                if (GodotObject.IsInstanceValid(slot)) slot.Call("set_color", Colors.Transparent).Dispose();
        if ((_weight <= 0 && _tilt <= 0) || !GodotObject.IsInstanceValid(_inside) || !_bones.TryGetValue("head", out var head)) return;
        var inverse = FieldTransform.AffineInverse();
        if (_thinking)
        {
            if (_tilt > 0) head.Place(head.Point + new Vector2(-32, 52) * _tilt, -.23f * _tilt);
            Reach(head.Point + new Vector2(-185, 216), _weight, -.62f);
        }
        else if (_holding)
            Reach(inverse * (_target + new Vector2(17, 26)), _weight, -.36f);
    }

    // Preserve the wrist accessories as a rigid group and bend at the elbow.
    private void Reach(Vector2 target, float weight, float turn)
    {
        if (weight <= 0 || !_bones.TryGetValue("arm_upper_b", out var upper) ||
            !_bones.TryGetValue("arm_lower_b", out var lower) || !_bones.TryGetValue("hand_b", out var hand)) return;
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
        var hinge = shoulder + axis.Normalized() * along + axis.Normalized().Orthogonal() * bend;
        hinge = elbow.Lerp(hinge, weight);
        upper.Place(shoulder, (elbow - shoulder).AngleTo(hinge - shoulder), (hinge - shoulder).Length() / a);
        lower.Place(hinge, (wrist - elbow).AngleTo(dest - hinge), (dest - hinge).Length() / b);
        turn *= weight;
        hand.Place(dest, turn);
        void Follow(string name)
        {
            if (_bones.TryGetValue(name, out var prop)) prop.Place(dest + (prop.Point - wrist).Rotated(turn), turn);
        }
        Follow("chisel");
        Follow("chisel_head");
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
        EndBlow();
        LeavePin(false);
        if (_connected) _body.Disconnect("world_transforms_changed", _pose);
        _body.Transform = _home;
        _body.ZIndex = _z;
        _body.ZAsRelative = _relative;
        _body.Visible = _visible;
    }
}
