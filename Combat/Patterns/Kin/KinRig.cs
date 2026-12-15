using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// A manually timed instance of the installed Spine rig. Render the posed skeleton once,
/// then sample that same pose for the reflections, cast shadows and motion smears. Never
/// duplicate an NCreature or let a preview rig fire the vanilla trails, beam or hit events.
/// </summary>
internal sealed class KinRig : IDisposable
{
    private const int Size = 448;
    private const float PixelsPerUnit = 0.32f;
    private readonly KinSource _source;
    private readonly Node2D? _original;
    private readonly bool _visible;
    private readonly MegaAnimationState? _originalState;
    private readonly Sprite2D? _torch;
    private readonly Transform2D _torchSocket;
    internal bool HasTorch => _torch != null;
    private readonly SubViewport _view;
    private readonly Node2D _body;
    private readonly MegaSprite _sprite;
    private readonly Vector2 _pivot;
    private readonly Callable _pose;
    private readonly string[] _hiddenNames;
    private readonly List<MegaSlot> _hidden = [];
    private MegaAnimationState? _state;
    private MegaTrackEntry? _entry;
    private MegaSkeleton? _skeleton;
    private MegaBone? _upper;
    private MegaBone? _lower;
    private MegaBone? _neck, _wrist, _frontArm, _forearm, _frontWrist;
    private float _wristRest, _frontArmRest, _forearmRest, _frontWristRest;
    private Vector2 _palmScale;
    private StepTarget? _frontFoot, _backFoot;
    private float _upperRest, _lowerRest, _neckRest;
    private bool _posed, _hooked, _thrown, _show;
    private string _clip = "";
    private Node2D _layer;
    private bool _retiring;
    private readonly bool _priest;
    private readonly KinRole _role;

    internal readonly record struct Pose(Vector2 Center, float Scale, float Tilt = 0, float Squash = 1,
        bool Right = false, string Clip = "idle_loop", float Track = 0, float Raise = 0,
        float Look = 0, float Light = 0, float Alpha = 1, float Stride = 0, float Lift = 0,
        float Palm = 0, float Reach = 0, float Support = 0);

    internal Pose Current { get; private set; }
    internal bool Live => (_retiring || _source.Monster.Creature.IsAlive) && GodotObject.IsInstanceValid(_body);
    internal bool Showing => Live && _show;
    internal Texture2D Texture { get; }
    internal Vector2 Velocity { get; private set; }

    internal static KinRig? Create(Node2D layer, KinRole role, KinSource actor)
    {
        var original = actor.StandIn ? null : NCombatRoom.Instance?.GetCreatureNode(actor.Monster.Creature)?.Body;
        var name = role == KinRole.Priest ? "kin_priest" : "kin_follower";
        using var data = original?.IsClass(MegaSprite.spineClassName) == true
            ? original.Call("get_skeleton_data_res")
            : Variant.From(GD.Load<Resource>($"res://animations/monsters/{name}/{name}_skel_data.tres"));
        if (data.AsGodotObject() == null ||
            ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D body) return null;
        var view = new SubViewport
        {
            Name = $"KinPose{role}", Size = new Vector2I(Size, Size),
            TransparentBg = true, GuiDisableInput = true, Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
        };
        layer.AddChild(view);
        view.AddChild(body);
        body.Call("set_skeleton_data_res", data).Dispose();
        body.Call("set_update_mode", 2).Dispose();
        return new KinRig(layer, actor, original, role, view, body);
    }

    private KinRig(Node2D layer, KinSource source, Node2D? original, KinRole role, SubViewport view, Node2D body)
    {
        _layer = layer;
        _view = view;
        _source = source;
        _original = original;
        _visible = original?.Visible ?? true;
        _body = body;
        _role = role;
        _priest = role == KinRole.Priest;
        _pivot = _priest ? new Vector2(-65, -395) : new Vector2(0, -230);
        _sprite = new MegaSprite(body);
        if (original != null && original.IsClass(MegaSprite.spineClassName))
        {
            // The original node is owned by NCreature. Disposing its MegaSprite would dispose that node.
            var native = new MegaSprite(original);
            _originalState = native.TryGetAnimationState();
            // Keep the stepped flame shader from the creature scene. Its parent in
            // that scene is a SpineBoneNode, so transplant the local transform too.
            if (_priest && original.GetNodeOrNull<Sprite2D>("TorchFireBone/SteppedFireMix") is { } fire)
            {
                _torchSocket = fire.Transform;
                _torch = new Sprite2D { Texture = fire.Texture, Material = fire.Material, ZIndex = -1 };
                _view.AddChild(_torch);
            }
        }
        _body.Position = Vector2.One * (Size / 2) - _pivot * PixelsPerUnit;
        _body.Scale = Vector2.One * PixelsPerUnit;
        _hiddenNames = _priest ? ["shadow", "GRENADE_ATTACH"] : ["shadow", "boomerang_1", "boomerang_2"];
        _pose = Callable.From<GodotObject>(_ => BeforeBones());
        Texture = _view.GetTexture();
    }

    internal Pose Home
    {
        get
        {
            if (_original == null || !GodotObject.IsInstanceValid(_original))
                return new Pose(_role switch
                {
                    KinRole.Priest => new Vector2(550, 15),
                    KinRole.B => new Vector2(400, 130),
                    KinRole.C => new Vector2(500, 160),
                    _ => new Vector2(262, 156)
                }, _priest ? 0.24f : 0.2f);
            var transform = _layer.GetGlobalTransformWithCanvas().AffineInverse()
                * _original.GetGlobalTransformWithCanvas();
            using var idle = _originalState?.GetCurrent(0);
            var clip = idle?.GetAnimationName();
            return new Pose(transform * _pivot, transform.X.Length(), Right: transform.Determinant() < 0,
                Clip: clip is "buff" or "rally" or "hurt" ? clip : "idle_loop",
                Track: (idle?.GetTrackTime() ?? 0) * 30);
        }
    }

    internal Pose StartRetreat(Node2D target)
    {
        var initial = Showing ? Current : Home;
        _retiring = true;
        if (_layer == target) return initial;
        var local = target.GetGlobalTransformWithCanvas().AffineInverse() * _layer.GetGlobalTransformWithCanvas();
        _view.Reparent(target, false);
        _layer = target;
        Current = initial with
        {
            Center = local * initial.Center, Scale = initial.Scale * local.X.Length(), Tilt = initial.Tilt + local.Rotation
        };
        return Current;
    }

    private bool Ready()
    {
        if (_state != null) return true;
        _state = _sprite.TryGetAnimationState();
        if (_state == null) return false;
        _skeleton = _sprite.GetSkeleton()!;
        if (!_priest)
        {
            if (_original != null && GodotObject.IsInstanceValid(_original))
            {
                using var originalRig = _original.Call("get_skeleton");
                using var skin = originalRig.AsGodotObject()!.Call("get_skin");
                if (skin.AsGodotObject() != null) _skeleton.BoundObject.Call("set_skin", skin).Dispose();
            }
            else _skeleton.SetSkinByName(_role == KinRole.A ? "hair_1" : _role == KinRole.B ? "hair_3" : "hair_2");
            _skeleton.SetSlotsToSetupPose();
            _upper = _skeleton.FindBone("arm_back_upper");
            _lower = _skeleton.FindBone("arm_back_lower");
            _wrist = _skeleton.FindBone("hand_back");
            _frontArm = _skeleton.FindBone("arm_front_upper");
            _forearm = _skeleton.FindBone("arm_front_lower");
            _frontWrist = _skeleton.FindBone("hand_front");
        }
        _neck = _skeleton.FindBone(_priest ? "head" : "body_upper");
        if (_skeleton.FindBone(_priest ? "leg_f_ik" : "leg_front_ik") is { } front)
            _frontFoot = new StepTarget(front);
        if (_skeleton.FindBone(_priest ? "leg_b_ik" : "leg_back_ik") is { } back)
            _backFoot = new StepTarget(back);
        foreach (var name in _hiddenNames)
            if (_skeleton.FindSlot(name) is { } slot) _hidden.Add(slot);
        _hooked = _sprite.ConnectBeforeWorldTransformsChange(_pose) == Error.Ok;
        return true;
    }

    // Advance the targets of the existing two-bone IK chains. The knees keep
    // their native bend and each foot has a distinct planted phase.
    private sealed class StepTarget(MegaBone bone) : IDisposable
    {
        private float _x, _y;
        private bool _moved;

        internal void Shift(float forward, float lift)
        {
            if (forward == 0 && lift == 0) return;
            using var x = bone.BoundObject.Call("get_x");
            using var y = bone.BoundObject.Call("get_y");
            _x = x.AsSingle();
            _y = y.AsSingle();
            Move(_x + forward, _y + Mathf.Max(0, lift));
            _moved = true;
        }

        private void Move(float x, float y)
        {
            bone.BoundObject.Call("set_x", x).Dispose();
            bone.BoundObject.Call("set_y", y).Dispose();
        }

        internal void Restore()
        {
            if (_moved) Move(_x, _y);
            _moved = false;
        }

        public void Dispose() => bone.Dispose();
    }

    private static float Bend(MegaBone? bone, float delta)
    {
        if (bone == null) return 0;
        using var rotation = bone.BoundObject.Call("get_rotation");
        var angle = rotation.AsSingle();
        bone.SetRotation(angle + delta);
        return angle;
    }

    private void BeforeBones()
    {
        // Keep native fingers and shoulder motion, including the transition from
        // gripping the boomerang to empty palms. Hide only the vanilla projectile.
        for (var i = 0; i < _hidden.Count; ++i)
            if (i == 0 || !_priest || _thrown)
                _hidden[i].BoundObject.Call("set_attachment", default(Variant)).Dispose();
        // On the empty-hand frame of the throw, cock the elbow first. The
        // shoulder leads the swing, the palm stays upright at full extension
        // and the free arm sweeps behind the body to take up the momentum.
        var (open, reach) = (Current.Palm, Current.Reach);
        _upperRest = Bend(_upper, -Current.Raise * 56 + 2 * open - 37 * reach);
        _lowerRest = Bend(_lower, Current.Raise * 17 - 82 * open + 87 * reach);
        var support = Current.Support;
        if ((open > 0 || support > 0) && _wrist != null)
        {
            _wristRest = Bend(_wrist, -15 * open - 56 * reach + 77 * support);
            _frontArmRest = Bend(_frontArm, 61 * open + 49 * reach - 104 * support);
            _forearmRest = Bend(_forearm, 12 * open - 6 * support);
            _frontWristRest = Bend(_frontWrist, 97 * support);
            using var x = _wrist.BoundObject.Call("get_scale_x");
            using var y = _wrist.BoundObject.Call("get_scale_y");
            _palmScale = new Vector2(x.AsSingle(), y.AsSingle());
            _wrist.SetScaleX(_palmScale.X * (1 + 0.25f * open));
            _wrist.SetScaleY(_palmScale.Y * (1 + 0.18f * open - 0.29f * reach));
        }
        _neckRest = Bend(_neck, Current.Look);
        _frontFoot?.Shift(Current.Stride, Current.Lift);
        _backFoot?.Shift(-Current.Stride, -Current.Lift);
        _posed = true;
    }

    internal void Set(Pose pose, bool thrown = false, float elapsed = 0f)
    {
        if (!Live)
        {
            Reveal();
            return;
        }
        if (!Ready()) return;
        Velocity = _show ? pose.Center - Current.Center : Vector2.Zero;
        Current = pose;
        _thrown = thrown;
        if (_clip != pose.Clip)
        {
            _entry?.Dispose();
            _clip = pose.Clip;
            _state!.SetAnimation(_clip, _clip is "idle_loop" or "buff");
            _entry = _state.GetCurrent(0);
            _entry?.SetMixDuration(!_show ? 0 : _clip.StartsWith("attack_", StringComparison.Ordinal) ? 0.066f : 0.105f);
            _entry?.SetTimeScale(0);
        }
        _entry?.SetTrackTime(Mathf.Max(0, pose.Track) / 30f);
        // TrackTime is keyed by the score. Only advance the crossfade on the
        // animation state, never a second clock on the actual track.
        _body.Call("update_skeleton", elapsed).Dispose();
        if (_torch != null && _sprite.GetGlobalBoneTransform("staff_fire_attach") is { } torchBone)
            _torch.Transform = torchBone * _torchSocket;
        if (_posed)
        {
            // Never accumulate the last frame's additive pose on an unkeyed bone.
            _upper?.SetRotation(_upperRest);
            _lower?.SetRotation(_lowerRest);
            if ((pose.Palm > 0 || pose.Support > 0) && _wrist != null)
            {
                _wrist.SetRotation(_wristRest);
                _wrist.SetScaleX(_palmScale.X);
                _wrist.SetScaleY(_palmScale.Y);
                _frontArm?.SetRotation(_frontArmRest);
                _forearm?.SetRotation(_forearmRest);
                _frontWrist?.SetRotation(_frontWristRest);
            }
            _neck?.SetRotation(_neckRest);
            _frontFoot?.Restore();
            _backFoot?.Restore();
            _posed = false;
        }
        // The viewport has no rendered pixels on its very first frame.
        // Hand off on the following update so the actor never blinks out.
        if (_show && _original != null && GodotObject.IsInstanceValid(_original) && _original.Visible)
            _original.Hide();
        _show = true;
    }

    internal void PlaceBone(string name, Vector2 anchor, float strength)
    {
        if (!Showing || strength <= 0) return;
        var delta = (anchor - Bone(name)) * strength;
        Current = Current with { Center = Current.Center + delta };
        Velocity += delta;
    }

    internal Vector2 Bone(string name)
    {
        if (!Showing || _sprite.GetGlobalBoneTransform(name) is not { } bone) return Current.Center;
        var point = (bone.Origin - Vector2.One * (Size / 2f)) / PixelsPerUnit;
        return Current.Center + (point * Stretch(Current)).Rotated(Current.Tilt);
    }

    private static Vector2 Stretch(Pose pose) =>
        new Vector2((pose.Right ? -1 : 1) / Mathf.Sqrt(pose.Squash), pose.Squash) * pose.Scale;

    internal void Draw(Node2D layer, Pose pose, Color tint)
    {
        if (!Showing || pose.Alpha <= 0) return;
        layer.DrawSetTransform(pose.Center, pose.Tilt, Stretch(pose) / PixelsPerUnit);
        layer.DrawTexture(Texture, -Vector2.One * (Size / 2), new Color(tint, tint.A * pose.Alpha));
        layer.DrawSetTransform(Vector2.Zero);
    }

    internal void Shard(Node2D layer, Pose pose, Vector2[] source, Vector2[] points, Color tint)
    {
        // Each triangular piece keeps its original UVs while tumbling independently.
        var span = Stretch(pose) * (Size / PixelsPerUnit);
        var uv = new Vector2[3];
        for (var i = 0; i < uv.Length; ++i)
            uv[i] = Vector2.One * 0.5f + source[i].Rotated(-pose.Tilt) / span;
        layer.DrawPolygon(points, new[] { tint }, uv, Texture);
    }

    private void LandAfterThorns(Node2D body)
    {
        // Preserve the game's own death track, state display and removal. Move
        // just its dying visual from the contact pose back to the native floor.
        var rest = body.Transform;
        var toParent = rest * body.GetGlobalTransformWithCanvas().AffineInverse()
            * _layer.GetGlobalTransformWithCanvas();
        var start = toParent * Current.Center;
        var end = rest * _pivot;
        var ratio = Current.Scale * toParent.X.Length() / rest.X.Length();
        var lean = Mathf.AngleDifference(0, Current.Tilt);
        var pivot = _pivot;
        var lift = Mathf.Min(128, start.DistanceTo(end) * 0.36f);
        void Fly(float t)
        {
            if (!GodotObject.IsInstanceValid(body)) return;
            var at = KinMotion.Arc(start, end, t, lift);
            var pose = rest.RotatedLocal(lean * (1 - t)).ScaledLocal(Vector2.One * Mathf.Lerp(ratio, 1, t));
            pose.Origin = at - pose.BasisXform(pivot);
            body.Transform = t >= 1 ? rest : pose;
        }
        Fly(0);
        body.CreateTween().TweenMethod(Callable.From<float>(Fly), 0f, 1f, 0.34f);
    }

    private void Reveal()
    {
        if (_show && _original != null && GodotObject.IsInstanceValid(_original)
            && (!_retiring || _source.Monster.Creature.IsAlive))
        {
            if (!_priest && !_retiring && _source.Monster.Creature.IsDead && _original.IsInsideTree()
                && GodotObject.IsInstanceValid(_layer) && _layer.IsInsideTree()
                && !Powers.FreezePower.IsExecuting(_source.Monster.Creature))
                LandAfterThorns(_original);
            _original.Visible = _visible;
        }
        _show = false;
    }

    public void Dispose()
    {
        Reveal();
        if (_hooked && GodotObject.IsInstanceValid(_body)) _sprite.DisconnectBeforeWorldTransformsChange(_pose);
        _entry?.Dispose();
        foreach (var slot in _hidden) slot.Dispose();
        _upper?.Dispose();
        _lower?.Dispose();
        _wrist?.Dispose();
        _frontArm?.Dispose();
        _forearm?.Dispose();
        _frontWrist?.Dispose();
        _neck?.Dispose();
        _frontFoot?.Dispose();
        _backFoot?.Dispose();
        _skeleton?.Dispose();
        _state?.Dispose();
        _originalState?.Dispose();
        // Freeing the viewport also releases its child SpineSprite.
        if (GodotObject.IsInstanceValid(_view)) _view.QueueFree();
    }
}
