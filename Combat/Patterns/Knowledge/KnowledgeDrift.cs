using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    // Ponder owns the live heal track. Read only the motion between the
    // shoulders and wrists from the installed idle, without playing it on
    // the actor or adding a second sprite to the room.
    private static void ReadIdle(Node2D body, Handhold[] hands)
    {
        if (DisplayServer.GetName() == "headless" || !body.HasMethod("get_skeleton_data_res")) return;
        Node2D? sample = null;
        try
        {
            using var resource = body.Call("get_skeleton_data_res");
            if (resource.AsGodotObject() == null) return;
            sample = ClassDB.Instantiate(body.GetClass()).AsGodotObject() as Node2D;
            if (sample == null) return;
            sample.Call("set_update_mode", 2).Dispose();
            sample.Call("set_skeleton_data_res", resource).Dispose();
            using var pose = sample.Call("get_skeleton").AsGodotObject();
            using var state = sample.Call("get_animation_state").AsGodotObject();
            if (pose == null || state == null || !pose.HasMethod("update_world_transform")
                || !pose.HasMethod("find_bone") || !state.HasMethod("apply")) return;
            using var track = state.Call("set_animation", "idle_loop", true, 0).AsGodotObject();
            using var clip = track?.Call("get_animation").AsGodotObject();
            if (track == null || clip == null) return;
            float duration = clip.Call("get_duration").AsSingle();
            if (!(duration > 0) || !float.IsFinite(duration)) return;
            track.Call("set_mix_duration", 0f).Dispose();
            track.Call("set_time_scale", 0f).Dispose();

            var bends = hands.SelectMany(h => h.BendNames)
                .Select(name => pose.Call("find_bone", name).AsGodotObject()).ToArray();
            if (bends.Any(j => j == null)) return;
            // Sample once at 15 Hz. Playback uses a cyclic cubic curve and the
            // same pausable stage clock as the six restoration cues.
            int count = Math.Clamp(Mathf.RoundToInt(duration * 15), 32, 96);
            var points = new Vector3[bends.Length, count];
            using StringName seek = "set_track_time", update = "update", apply = "apply",
                world = "update_world_transform", x = "get_world_x", y = "get_world_y",
                b = "get_b", d = "get_d";
            for (int frame = 0; frame < count; frame++)
            {
                track.Call(seek, frame * duration / count).Dispose();
                state.Call(update, 0f).Dispose();
                state.Call(apply, pose).Dispose();
                pose.Call(world, 2).Dispose();
                for (int i = 0; i < bends.Length; i++)
                {
                    var joint = bends[i]!;
                    // The transverse basis shrinks and opens as the arm rolls.
                    float breadth = new Vector2(joint.Call(b).AsSingle(), joint.Call(d).AsSingle()).Length();
                    var point = new Vector3(joint.Call(x).AsSingle(), joint.Call(y).AsSingle(), breadth);
                    if (!point.IsFinite()) return;
                    points[i, frame] = point;
                }
            }
            int first = 0;
            foreach (var hand in hands)
                first += hand.SetIdle(points, first, duration);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn("Knowledge Demon idle arm motion unavailable: " + ex.Message);
        }
        finally
        {
            sample?.Free();
        }
    }

    private sealed partial class Handhold
    {
        private Vector3[][] _idle = [];
        private Vector3[] _sway = [];
        private float _cycle;

        internal IEnumerable<string> BendNames => _bends.Select(b => b.Name);

        // Subtract the moving chord, then the average idle pose. Only the
        // changing curvature survives, so the two ends cannot slip off their
        // live anchors. Keep the original phase between all six arms.
        internal int SetIdle(Vector3[,] points, int first, float duration)
        {
            int n = _bends.Length;
            if (n < 3) return n;
            _cycle = duration;
            _sway = new Vector3[n];
            _idle = new Vector3[n - 2][];
            for (int i = 1; i < n - 1; i++)
            {
                var path = _idle[i - 1] = new Vector3[points.GetLength(1)];
                var mean = Vector3.Zero;
                for (int frame = 0; frame < path.Length; frame++)
                {
                    var chord = points[first, frame].Lerp(points[first + n - 1, frame], i / (n - 1f));
                    path[frame] = points[first + i, frame] - chord;
                    mean += path[frame];
                }
                mean /= path.Length;
                for (int frame = 0; frame < path.Length; frame++) path[frame] -= mean;
            }
            return n;
        }

        private void FloatArm(float time, float roll)
        {
            if (_idle.Length == 0) return;
            int count = _idle[0].Length;
            float sample = time * count / _cycle;
            int f = (int)sample;
            float blend = sample - f;
            int at = f % count, next = (at + 1) % count;
            int pre = (at + count - 1) % count, post = (at + 2) % count;
            // The lower pair must reach much further down this frame than
            // their resting length. Keep the bend visible at that scale.
            float scale = (_row < 0 ? .56f : _row > 0 ? .98f : .62f) * _reach;
            var across = Vector2.FromAngle(roll) * scale;
            var vertical = -across.Orthogonal();
            for (int i = 0; i < _idle.Length; i++)
            {
                var track = _idle[i];
                var displacement = track[at].CubicInterpolate(track[next], track[pre], track[post], blend);
                var arc = across * displacement.X + vertical * displacement.Y;
                _sway[i + 1] = new Vector3(arc.X, arc.Y, displacement.Z * .69f * _reach);
            }
        }

        private readonly Vector2[] _path = new Vector2[Rows];
        private readonly float[] _arc = new float[Rows], _roll = new float[Rows];

        // A uniform increment in Bezier time can cross most of an upper arm,
        // or barely advance around a corner. Space the waves by distance to
        // avoid crumpling the skin at the inside of a bent elbow.
        private void Trace()
        {
            _path[0] = _a;
            for (int i = 1; i < Rows; i++)
            {
                _path[i] = RestPoint(i / (Rows - 1f));
                _arc[i] = _arc[i - 1] + _path[i - 1].DistanceTo(_path[i]);
            }
            if (_sway.Length == 0 || _arc[^1] < 1) return;
            for (int i = 1; i < Rows - 1; i++)
            {
                float s = _arc[i] / _arc[^1];
                float x = s * (_sway.Length - 1);
                int k = Math.Min((int)x, _sway.Length - 2);
                var b = _sway[k];
                var c = _sway[k + 1];
                var a = k > 0 ? _sway[k - 1] : -c;
                var d = k + 2 < _sway.Length ? _sway[k + 2] : -b;
                var wave = ((a + 4 * b + c) / 6).BezierInterpolate((2 * b + c) / 3,
                    (b + 2 * c) / 3, (b + 4 * c + d) / 6, x - k);
                float weight = Smooth(Math.Min(s, 1 - s) * 7);
                _path[i] += new Vector2(wave.X, wave.Y) * weight;
                _roll[i] = Math.Clamp(wave.Z * weight, -.24f, .24f);
            }
        }

        internal Vector2 Point(float u)
        {
            float x = Math.Clamp(u, 0, 1) * (Rows - 1);
            int i = Math.Min((int)x, Rows - 2);
            return _path[i].Lerp(_path[i + 1], x - i);
        }
    }
}
