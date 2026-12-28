using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    // Solve against the live knuckles and phalanges of the six different hands.
    // Compute the wrist from the finger pads, rather than translating the hand
    // by a constant length while the animation is scaling its bones.
    private sealed partial class Handhold
    {
        private readonly int _station, _id, _side, _row;
        private readonly Joint _shoulder, _wrist, _knuckle;
        private readonly Joint[] _digits;
        private readonly Link[] _links;
        private readonly Joint[] _bends;
        private readonly Vector2[] _rest;
        private readonly Vector2[] _at;
        private readonly float[] _turn, _reachScale;
        private Vector2 _socket, _inward, _elbowLag;
        private Vector2 _a, _b, _hinge, _tangent, _c, _d, _twist;
        private float _mix, _time, _age, _reach, _weight, _pitch, _open, _growth;
        private readonly record struct Link(int Parent, int Finger, float Length, int Root = 0, float From = 0, float To = 0);

        internal Handhold(int station, int id, Joint shoulder, Joint wrist, Joint[] flesh, Joint[] fingers)
        {
            _station = station;
            _id = id;
            var socket = KnowledgeWildfire.Socket(station);
            _side = Math.Sign(socket.X);
            _row = Math.Sign(socket.Y);
            _shoulder = shoulder;
            _wrist = wrist;
            _digits = fingers;
            _knuckle = fingers.FirstOrDefault(j => j.Name == $"middle_{id}_a") ?? wrist;
            _links = new Link[fingers.Length];
            _at = new Vector2[fingers.Length];
            _turn = new float[fingers.Length];
            _reachScale = new float[fingers.Length];
            for (int j = 0; j < fingers.Length; j++)
            {
                var name = fingers[j].Name;
                int finger = name.Split('_')[0] switch
                {
                    "thumb" => 0, "index" => 1, "middle" => 2, "ring" => 3,
                    "pinky" or "piky" => 4, _ => -1
                };
                int parent = Array.FindIndex(fingers, v => v.Name == fingers[j].Parent);
                float length = fingers[j].Bone.Call("get_data").AsGodotObject().Call("get_length").AsSingle();
                _links[j] = new Link(parent, finger, length);
            }
            for (int i = 0; i < _links.Length; i++)
            {
                Link link = _links[i];
                if (link.Finger < 0) continue;
                bool child = link.Parent >= 0 && link.Parent < i && _links[link.Parent].Finger == link.Finger;
                float span = _links.Where(l => l.Finger == link.Finger).Sum(l => l.Length);
                var start = child ? _links[link.Parent].To : 0;
                _links[i] = link with { Root = child ? _links[link.Parent].Root : i, From = start,
                    To = start + link.Length / Math.Max(1, span) };
            }
            // In the installed rig each chain is already ordered from the
            // shoulder to the hand by suffix, including the extra bend 2b.
            _bends = flesh.Where(j => j.Name.Contains("_bend_", StringComparison.Ordinal))
                .OrderBy(j => j.Name, StringComparer.Ordinal).ToArray();
            _rest = new Vector2[Math.Max(_bends.Length, 2)];
        }

        private const float Elbow = .58f;
        private Vector2 RestPoint(float u)
        {
            var p = u < Elbow
                ? _a.BezierInterpolate(_b, _hinge - _tangent, _hinge, u / Elbow)
                : _hinge.BezierInterpolate(_hinge + _tangent * ((1 - Elbow) / Elbow), _c, _d, (u - Elbow) / (1 - Elbow));
            if (u > Elbow)
            {
                float s = (u - Elbow) / (1 - Elbow);
                p += _twist * (16 * s * s * (1 - s) * (1 - s) * (1 - 2 * s));
            }
            if (_mix >= 1) return p;
            float t = u * (_rest.Length - 1);
            int j = Math.Clamp((int)t, 0, _rest.Length - 2);
            var rest = _rest[j].CubicInterpolate(_rest[j + 1], _rest[Math.Max(0, j - 1)],
                _rest[Math.Min(_rest.Length - 1, j + 2)], t - j);
            return rest.Lerp(p, _mix);
        }

        internal void Pose(float time, Vector2 socket, float roll, float hold, float spread)
        {
            _time = time;
            _age = time - KnowledgeWildfire.Beat(_station);
            _socket = socket;
            _inward = new Vector2(-_side, 0).Rotated(roll);
            _reach = spread;
            FloatArm(time, roll);
            float unhook = time - (14.97f + (_row + 1) * .079f + (_side > 0 ? .046f : 0));
            _mix = hold;
            _growth = Smooth(_age / .225f);
            float take = Smooth((_age - .11f) / .25f);
            _open = 1 - take * (1 - Smooth(unhook / .31f));

            // Evaluate motion behind the frame at two lags. The palm stays on
            // its rail while the long upper arm is still finishing the throw.
            float delay = .116f + .032f * (_row + 1) + .009f * _side;
            var pin = KnowledgeWildfire.Socket(_station);
            var past = KnowledgeWildfire.Offset(time - delay) + pin.Rotated(KnowledgeWildfire.Angle(time - delay));
            _elbowLag = (past - KnowledgeWildfire.Offset(time) - pin.Rotated(roll)).LimitLength(114) * spread;
            float wind = MathF.Sin(time * 2.83f + _id * 1.79f);
            float strain = _elbowLag.Dot(_inward.Orthogonal()) / 104;
            _weight = Math.Clamp(.6f * strain + .12f * wind, -1, 1);
            float rollIn = MathF.Sin(Mathf.Pi * SatAge(.32f));
            _pitch = _side * ((_row < 0 ? -.51f : _row > 0 ? .52f : _side > 0 ? .21f : -.12f) + .085f * wind)
                + .21f * _weight + _side * (.29f * rollIn - .22f * _open);
        }

        private float SatAge(float duration) => Math.Clamp(_age / duration, 0, 1);

        internal void Apply(Transform2D room, Transform2D bone)
        {
            if (_mix <= 0) return;
            _a = room * _shoulder.Position;
            Vector2 nativeWrist = room * _wrist.Position;
            var knuckle = room * _knuckle.Position - nativeWrist;
            float span = Math.Max(1, knuckle.Length());
            var palm = _inward.Rotated(_pitch);
            float rotation = knuckle.AngleTo(palm);
            float length = _id switch { 3 => 52, 6 => 49, 2 or 5 => 51, _ => 49 };
            float size = Mathf.Lerp(1, Math.Clamp(length / span, .75f, 2.4f)
                * (.18f + .82f * _growth + .094f * MathF.Sin(SatAge(.33f) * Mathf.Pi)), _reach);
            int thumbSide = _id is 1 or 2 ? -1 : 1;
            var across = _inward.Orthogonal() * thumbSide;
            float wrap = (_row == 0 ? 35 : _row < 0 ? 33 : 32) + 2.2f * _weight;
            float support = length * _inward.Dot(palm) + wrap;
            float openPad = 0;
            float width = 1 + (_id == 3 ? .24f : _id == 6 ? -.10f : _row < 0 ? .066f : .05f) * _reach;
            float pulse = MathF.Exp(-Math.Abs(_age - .36f) * 6);
            for (int i = 0; i < _digits.Length; i++)
            {
                var digit = _digits[i];
                var link = _links[i];
                var native = room * digit.Position - nativeWrist;
                var at = native.Rotated(rotation) * size;
                at += (at - palm * palm.Dot(at)) * (width - 1);
                float twist = rotation;
                _reachScale[i] = 1;
                if (link.Finger >= 0)
                {
                    var direction = room.BasisXform(digit.Axis);
                    float fan = link.Finger switch { 0 => .92f, 1 => .40f, 2 => .09f, 3 => -.25f, _ => -.51f };
                    float take = Smooth((_age - .11f - (4 - link.Finger) * .026f) / .19f);
                    float grasp = (1 - _open) * take;
                    if (link.Root != i)
                    {
                        var prev = _digits[link.Parent];
                        var stride = room.BasisXform(prev.Axis) * (_links[link.Parent].Length * size * _reachScale[link.Parent]);
                        at = _at[link.Parent] + stride.Rotated(_turn[link.Parent]);
                    }
                    bool thumb = link.Finger == 0;
                    if (_id == 3 && thumb) at -= _inward.Orthogonal() * (4.6f * _reach);
                    if (_row < 0 && !thumb && i == link.Root)
                        at -= palm * (4.3f * _reach * _growth);

                    // Place the pads along the rail. Each chain samples its
                    // own arch in proportion to the actual phalanx lengths.
                    // The thumb curves in opposition behind the frame.
                    var root = i == link.Root ? at : _at[link.Root];
                    float along = link.Finger switch
                    {
                        0 => _row < 0 ? 30 : _row > 0 ? 42 : 29,
                        1 => 12, 2 => 0, 3 => -11, _ => -20
                    };
                    float tuck = link.Finger switch { 0 => 4, 1 => 5, 2 => 3, 3 => 7, _ => 17 };
                    var end = palm * length + _inward * (wrap - tuck) - across * along;
                    float bend = thumb ? -6 : (8 - link.Finger * .68f) + 1.8f * _weight + 2 * pulse;
                    var segment = ((end - root) + across * (4 * bend * (1 - link.From - link.To))) * (link.To - link.From);
                    if (_id == 3 && thumb) segment = _inward.Rotated(.79f) * 22;
                    var free = _inward.Rotated(_pitch * .4f + thumbSide * fan);
                    var forward = free.Rotated(free.AngleTo(segment) * grasp);
                    twist = Mathf.LerpAngle(rotation, direction.AngleTo(forward), _reach);
                    float ratio = segment.Length() / Math.Max(1, direction.Length() * link.Length * size);
                    _reachScale[i] = Mathf.Lerp(1, Math.Clamp(ratio, .54f, thumb ? 1.52f : 1.19f), grasp);
                    if (link.Finger is 1 or 2)
                        openPad = Math.Max(openPad, _inward.Dot(at + direction.Rotated(twist) * (link.Length * size)));
                }
                _at[i] = at;
                _turn[i] = twist;
            }
            support = Mathf.Lerp(8, Mathf.Lerp(support, openPad + 12, _open), _growth);
            var offset = _inward.Orthogonal() * (_inward.Cross(palm) * length);
            var aim = _socket - _inward * support + offset * _growth;
            _d = nativeWrist.Lerp(aim, _mix);
            if (_mix < 1)
            {
                _rest[0] = _a;
                for (int i = 1; i < _rest.Length - 1; i++)
                    _rest[i] = room * _bends[i].Position + (_d - nativeWrist) * (i / (_rest.Length - 1f));
                _rest[^1] = _d;
            }
            ShapeArm();
            for (int i = 0; i < _digits.Length; i++)
            {
                var d = _digits[i];
                var pos = _d + (room * d.Position - nativeWrist).Lerp(_at[i], _mix);
                float turn = rotation + Mathf.AngleDifference(rotation, _turn[i]);
                float girth = _links[i].Finger < 0 ? width : Mathf.Lerp(1, width, .53f);
                d.Place(bone * pos, turn * _mix, Mathf.Lerp(1, size * girth, _mix),
                    stretch: Mathf.Lerp(1, _reachScale[i] / girth, _mix));
            }
        }

        private void ShapeArm()
        {
            var outside = -_inward;
            var down = _inward.Orthogonal() * _side;
            float broad = MathF.Sin(_time * 2.15f + 1.41f * _id) * (_sway.Length == 0 ? 1 : .23f);
            float load = MathF.Exp(-Math.Abs(_age - .11f) * 4.7f);
            float sideLoad = 11 * broad + 16 * load + 9 * _weight;
            var kick = _elbowLag * .32f;
            var back = outside.Rotated(_pitch * .68f);
            // Separate the elbow from both ends even before the hand grows.
            // This keeps the return stroke from folding into the outgoing one
            // when the torso passes over a still-short, burnt wrist.
            float span = (_d - _a).Dot(outside);
            float drop = (_d - _a).Dot(down);
            float x, y;
            switch (_row)
            {
                case -1:
                    x = Math.Max(151 + sideLoad, span + 88 + sideLoad);
                    y = Math.Max(55 + 12 * broad, drop + 94);
                    _b = _a + outside * (x * .37f) + down * (.57f * y + 17 * broad);
                    _tangent = outside * 53 - down * 52;
                    _c = _d + back * 43 - down * 8;
                    _twist = down * (19 + 6 * broad) + outside * 8;
                    break;
                case 0:
                    x = Math.Max(177 + sideLoad, span + 126 + sideLoad);
                    y = Math.Max(81, drop - 60 + 14 * broad);
                    _b = _a + outside * (43 + 24 * broad) + down * (y * 1.14f);
                    _tangent = down * 66 + outside * 25;
                    _c = _d + back * 86 + down * (38 - 14 * broad);
                    _twist = down * (12 + 9 * broad) - outside * 5;
                    break;
                default:
                    x = Math.Max(155 + sideLoad, span + 90 + sideLoad);
                    y = Math.Max(108, drop - 48);
                    _b = _a - outside * (27 + 16 * broad) + down * (y * .82f);
                    _tangent = down * 101 + outside * 21;
                    _c = _d + back * 57 + down * (11 - 8 * broad);
                    _twist = outside * (16 + 7 * broad);
                    break;
            }
            _hinge = _a + outside * x + down * y + kick;
            _b += _elbowLag * .27f;
            _c += _elbowLag * .10f;
        }
    }
}
