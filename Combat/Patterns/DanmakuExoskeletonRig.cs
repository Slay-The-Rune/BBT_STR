using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    private readonly record struct Pose(Vector2 Center, int Facing, float Tilt = 0, float Wings = 0,
        float Scramble = 0, float Carry = 0, float Curl = 0, Vector2? Grip = null, int Feet = 0,
        bool Pluck = false, float Brace = 0, float Reach = 0, float Look = 0,
        float Twist = 0, float Hook = 0, float Weight = 1);

    internal const float BodyScale = .5f;
    private const float PreviewScale = .12f;

    // Keep the original node in NCreature's scene tree. Only the Spine body travels.
    // The game continues to own its animation tracks, buffs, hit reactions and events.
    private sealed class Rig : IDisposable
    {
        private static readonly Vector2 Pivot = new(-55, -540);
        private readonly Node2D _layer;
        private readonly Node2D _body;
        private readonly MegaSprite _spine;
        private readonly bool _preview, _visible, _relative;
        private readonly Transform2D _home;
        private readonly int _z;
        private readonly Callable _before, _after;
        private readonly Dictionary<string, Joint> _joints = [];
        private MegaSkeleton? _skeleton;
        private MegaAnimationState? _animation;
        private float _nativeRate;
        private Pose _pose;
        private Transform2D _intoRig;
        private float _time;
        private bool _bound, _hooked, _onStage = true;

        internal static Rig? Bind(Node2D layer, MonsterModel? actor)
        {
            if (actor != null && NCombatRoom.Instance?.GetCreatureNode(actor.Creature) is { } creature
                && creature.Visuals.SpineBody is { } spine && spine.BoundObject is Node2D body)
                return new Rig(layer, body, spine, false);

            // Console demonstrations have three roles even in an unrelated fight.
            // Never duplicate a creature or clone the sprite's internal mesh nodes.
            if (GD.Load<Resource>("res://animations/monsters/exoskeleton/exoskeleton_skel_data.tres") is not { } data
                || ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D copy)
                return null;
            layer.AddChild(copy);
            copy.Call("set_skeleton_data_res", data).Dispose();
            return new Rig(layer, copy, new MegaSprite(copy), true);
        }

        private Rig(Node2D layer, Node2D body, MegaSprite spine, bool preview)
        {
            _layer = layer;
            _body = body;
            _spine = spine;
            _preview = preview;
            _home = body.Transform;
            _visible = body.Visible;
            _relative = body.ZAsRelative;
            _z = body.ZIndex;
            _before = Callable.From<GodotObject>(_ => Articulate());
            _after = Callable.From<GodotObject>(_ => RestoreJoints());
            _layer.VisibilityChanged += Visibility;
            Visibility();
        }

        private void Visibility()
        {
            if (GodotObject.IsInstanceValid(_body))
                _body.Visible = _visible && _onStage && _layer.IsVisibleInTree();
        }

        private void BindJoints()
        {
            if (_bound || (_skeleton = _spine.GetSkeleton()) == null) return;
            _bound = true;
            // Procedural joints use the score clock. Match the remaining native
            // tracks to that clock without changing any other creature or the SOUL.
            _animation = _spine.TryGetAnimationState();
            if (_animation != null)
            {
                using var original = _animation.BoundObject.Call("get_time_scale");
                _nativeRate = original.AsSingle();
                _animation.SetTimeScale(_nativeRate * DanmakuExoskeletonScore.PlaybackRate);
            }
            string[] names = ["shadow", "root_adjust", "cog_adjust", "cog", "body_lower", "body_upper", "hips",
                "head", "hoodie", "leg_upper_l", "leg_upper_r", "leg_l_ik", "leg_r_ik", "arm_l_ik", "arm_ik_r",
                "claw_l", "claw_r", "limp_arm_r", "limp_claw_r", "antenna_l_1", "antenna_l_2", "antenna_r_1",
                "antenna_r_2", "wing_1", "wing_2", "wing_3", "wing_4", "wing_3_cover", "wing_4_cover",
                "antenna_l_5", "antenna_r_5", "shoulder_base", "shoulder_aim",
                "eye_l", "eye_r", "back_armor", "breathe_lower", "breathe_upper"];
            foreach (var name in names)
                if (_skeleton.FindBone(name) is { } bone) _joints.Add(name, new(bone));
            if (_spine.ConnectBeforeWorldTransformsChange(_before) != Error.Ok) return;
            _hooked = _spine.ConnectWorldTransformsChanged(_after) == Error.Ok;
            if (!_hooked) _spine.DisconnectBeforeWorldTransformsChange(_before);
        }

        internal void Place(Pose? action, float frame, float blend, int actor, float offscreenY)
        {
            if (!GodotObject.IsInstanceValid(_body) || !_body.IsInsideTree()) return;
            var show = action.HasValue || blend < 1;
            if (show != _onStage)
            {
                _onStage = show;
                Visibility();
            }
            if (!show)
            {
                _pose = default;
                return;
            }
            BindJoints();
            _time = frame + actor * 5;
            var toArena = _layer.GetGlobalTransformWithCanvas();
            var parent = _body.GetGlobalTransformWithCanvas() * _body.Transform.AffineInverse();
            var home = toArena.AffineInverse() * parent * _home;
            var start = _preview ? new Vector2(-300, offscreenY) : home * Pivot;
            // Only the entrance/return transitions use the original formation.
            // Unscheduled bodies leave the screen instead of waiting at the rails.
            var pose = action ?? new Pose(new(start.X, offscreenY), -1, -.65f, Wings: 1);
            var center = start.Lerp(pose.Center, blend);
            center.Y -= Mathf.Sin(blend * Mathf.Pi) * (80 + actor * 26);
            var size = _preview ? Vector2.One * PreviewScale : new Vector2(home.X.Length(), home.Y.Length());
            size *= Mathf.Lerp(1, BodyScale, Smooth(blend, 0, .82f));
            var facing = blend < .45f && !_preview ? (home.Determinant() < 0 ? 1 : -1) : pose.Facing;
            var tilt = pose.Tilt * blend * facing;
            var basis = new Transform2D(tilt, Vector2.Zero).ScaledLocal(new(-facing * size.X, size.Y));
            basis.Origin = center - basis.BasisXform(Pivot);
            _intoRig = basis.AffineInverse();
            _pose = pose with { Weight = blend };
            _body.Transform = parent.AffineInverse() * toArena * basis;
            _body.ZAsRelative = false;
            _body.ZIndex = 1;
        }

        private void Articulate()
        {
            var p = _pose;
            if (p.Weight <= 0) return;
            var beat = _time * 1.02f;
            var stride = Mathf.Lerp(Mathf.Sin(beat), Mathf.Sin(_time * 1.68f), p.Scramble);
            stride *= (1 - .8f * p.Brace) * (1 - .8f * p.Curl) * (1 - .65f * p.Reach);
            var flap = Mathf.Sin(_time * 2.26f);
            var lift = p.Wings;
            var carry = p.Carry;
            var tuck = p.Curl;
            var pull = p.Feet == 1 ? 1f : 0f;
            var bow = p.Scramble * Mathf.Sin(_time * 2.7f);
            var brace = p.Brace;
            var reach = p.Reach;
            var look = p.Look;
            var twist = p.Twist;

            void Aim(string name, float angle, Vector2? at = null)
            {
                if (_joints.TryGetValue(name, out var joint)) joint.Pose(angle, at, p.Weight);
            }
            if (_joints.TryGetValue("shadow", out var shadow)) shadow.Hide();
            Aim("root_adjust", 0, Vector2.Zero);
            Aim("cog_adjust", 0, new(0, -200));
            // Counter-rotate hips and thorax. Shift the weight onto the rear legs
            // before a dash and drive the head forward as the claws extend.
            Aim("cog", 3 * stride + 5 * bow + 8 * brace - 10 * reach,
                new(10 + 98 * brace - 78 * reach, 720 + 24 * Mathf.Abs(stride) - 38 * tuck - 92 * brace + 42 * reach));
            Aim("body_lower", 139 + 5 * stride - 27 * carry - 12 * lift + 9 * tuck + 12 * brace - 24 * twist);
            Aim("body_upper", 15 - 4 * stride + 9 * bow + 12 * tuck + 14 * look - 11 * reach);
            Aim("hips", -59 - 8 * stride + 11 * pull + 30 * brace - 18 * reach - 19 * twist);
            Aim("head", 151 + 9 * bow + 21 * carry - 15 * lift + 25 * look - 34 * twist);
            Aim("hoodie", 150 + 8 * bow + 14 * look - 22 * twist);
            Aim("shoulder_base", -90 + 19 * reach - 26 * twist);
            Aim("shoulder_aim", 15 * look - 16 * brace);
            Aim("back_armor", 13 * brace - 16 * lift);
            Aim("breathe_lower", -9 * brace + 7 * reach);
            Aim("breathe_upper", 7 * brace - 10 * reach);
            Aim("limp_arm_r", -150 + 42 * stride - 50 * carry);
            Aim("limp_claw_r", -17 - 26 * stride);

            // Fan the four membranes in counterphase and lift the two hinged covers.
            Aim("wing_1", -194 + lift * (95 + 35 * flap));
            Aim("wing_2", -191 + lift * (86 - 36 * flap));
            Aim("wing_3", -215 + lift * (98 + 47 * flap));
            Aim("wing_4", -201 + lift * (68 - 41 * flap));
            Aim("wing_3_cover", -202 + 95 * lift + 17 * p.Hook);
            Aim("wing_4_cover", -184 + 76 * lift - 21 * p.Hook);

            for (var side = -1; side <= 1; side += 2)
            {
                var near = side == 1;
                var step = stride * side;
                var flick = Mathf.Lerp(Mathf.Sin(_time * .5f + side), Mathf.Sin(_time * 1.28f + side), p.Scramble);
                var sweep = 35 * look - 47 * twist + 22 * reach - 30 * tuck;
                Aim(near ? "eye_r" : "eye_l", (near ? -32 : 12) + 15 * look - 12 * twist);
                Aim(near ? "antenna_r_1" : "antenna_l_1", 7 + (14 + 25 * p.Scramble) * flick - 23 * lift + sweep);
                Aim(near ? "antenna_r_2" : "antenna_l_2", -36 - 20 * flick + 18 * side + .55f * sweep);
                Aim(near ? "antenna_r_5" : "antenna_l_5", -31 + 35 * Mathf.Sin(beat - .6f + side) + sweep);
                var toe = new Vector2(365 + 104 * side + 155 * step, 97 + 160 * Mathf.Max(0, Mathf.Cos(beat) * side));
                toe = toe.Lerp(new Vector2(454 + 90 * side, 340 + 110 * step), Mathf.Max(lift, tuck));
                toe = toe.Lerp(new Vector2(230 + side * 112, 185 + side * 45), brace);
                toe = toe.Lerp(new Vector2(622 + side * 96, 205 + side * 93), reach);
                if (near) toe = toe.Lerp(new Vector2(286, 26), p.Hook);
                var angle = -2 + 28 * step;
                if (p.Grip is { } pin && (p.Feet == 2 || p.Feet == 1 && near))
                {
                    // Convert the silk contact back into root space for Spine's two-bone IK.
                    toe = _intoRig * (pin + Vector2.Right * (p.Feet == 2 ? side * 6 : 0));
                    toe.Y = -toe.Y;
                    angle = p.Feet == 2 ? -86 : 5;
                }
                Aim(near ? "leg_upper_r" : "leg_upper_l", -3 + 26 * step + 32 * lift + (p.Feet == 2 ? 53 : 0)
                    - 22 * brace + 20 * reach - (near ? 38 : 0) * p.Hook);
                Aim(near ? "leg_r_ik" : "leg_l_ik", angle, toe);

                var hand = new Vector2(-391 + side * 150 - 140 * step, 405 + 125 * Mathf.Max(0, -step));
                hand = hand.Lerp(new Vector2(-350 + side * 130, 577 + step * 155), Mathf.Max(lift, tuck));
                hand = hand.Lerp(new Vector2(-212 + 125 * side, 480 + 90 * side), brace);
                hand = hand.Lerp(new Vector2(-645 + 84 * side, 686 - 205 * look + 75 * side), reach);
                hand.X += twist * (near ? 320 : -180);
                var wrist = 24 * step - 13 + 51 * tuck + 34 * brace - 81 * reach + 65 * twist * side;
                if (carry > 0 && p.Grip is { } handle)
                {
                    // The two wrists meet the underside of the box. For the test pluck
                    // only the near claw reaches across to the centre of the strand.
                    var pluck = p.Pluck;
                    var socket = _intoRig * (handle + Vector2.Right * (pluck ? 0 : side * 23));
                    socket.Y = -socket.Y;
                    var gripWeight = pluck && !near ? 0 : carry;
                    var direction = pluck ? new Vector2(-.94f, .34f) : Vector2.Down;
                    hand = hand.Lerp(socket - direction * 345, gripWeight);
                    wrist = Mathf.Lerp(wrist, pluck ? -104 : -172, gripWeight);
                }
                Aim(near ? "arm_ik_r" : "arm_l_ik", wrist, hand);
                Aim(near ? "claw_r" : "claw_l", 26 + 21 * step * (1 - carry) - 13 * carry
                    + 42 * brace - 20 * reach + 26 * twist * side);
            }
        }

        private void RestoreJoints()
        {
            foreach (var joint in _joints.Values) joint.Restore();
        }

        // Sample the game's keyed local pose before applying our IK targets. Undo
        // only those locals after skinning so the next frame never compounds them.
        private sealed class Joint(MegaBone bone) : IDisposable
        {
            private Vector2 _xy;
            private float _angle;
            private bool _moved, _rotated, _hidden;

            private float Read(string key)
            {
                using var value = bone.BoundObject.Call(key);
                return value.AsSingle();
            }

            private void Move(Vector2 at)
            {
                bone.BoundObject.Call("set_x", at.X).Dispose();
                bone.BoundObject.Call("set_y", at.Y).Dispose();
            }

            internal void Pose(float angle, Vector2? at, float weight)
            {
                _angle = Read("get_rotation");
                _rotated = true;
                bone.SetRotation(Mathf.Lerp(_angle, angle, weight));
                if (at is not { } point) return;
                _xy = new(Read("get_x"), Read("get_y"));
                _moved = true;
                Move(_xy.Lerp(point, weight));
            }

            internal void Hide()
            {
                _xy = new(Read("get_scale_x"), Read("get_scale_y"));
                _hidden = true;
                bone.Hide();
            }

            internal void Restore()
            {
                if (_rotated) bone.SetRotation(_angle);
                if (_moved) Move(_xy);
                if (_hidden)
                {
                    bone.SetScaleX(_xy.X);
                    bone.SetScaleY(_xy.Y);
                }
                _rotated = _moved = _hidden = false;
            }

            public void Dispose() => bone.Dispose();
        }

        public void Dispose()
        {
            if (GodotObject.IsInstanceValid(_layer)) _layer.VisibilityChanged -= Visibility;
            if (GodotObject.IsInstanceValid(_body))
            {
                _animation?.SetTimeScale(_nativeRate);
                if (_hooked)
                {
                    _spine.DisconnectBeforeWorldTransformsChange(_before);
                    _spine.DisconnectWorldTransformsChanged(_after);
                    RestoreJoints();
                }
                _body.Transform = _home;
                _body.ZAsRelative = _relative;
                _body.ZIndex = _z;
                _body.Visible = _visible;
                if (_preview) _body.QueueFree();
            }
            foreach (var joint in _joints.Values) joint.Dispose();
            _animation?.Dispose();
            _skeleton?.Dispose();
        }
    }
}
