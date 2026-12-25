using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    // Centroids of the five luminous regions, in the local space of bug_blob.
    // The slot and the emitter follow the same live bone through pan and zoom.
    private static readonly Vector2[] Foci = [
        new(153.5f,17.6f),new(173.4f,182.1f),new(226.4f,-81.9f),
        new(248,94.9f),new(191.5f,-175.6f)
    ];
    private readonly GodotObject?[] _thoughts = new GodotObject?[5];
    private int _excited = -1;
    private float _pulse;
    private float? _motion;

    internal Vector2 Nerve(int zone)
    {
        if (!_joints.TryGetValue("bug_blob", out var blob)) return Brain;
        var bone = blob.Bone;
        var u = new Vector2(bone.Call("get_a").AsSingle(), bone.Call("get_c").AsSingle());
        var v = new Vector2(bone.Call("get_b").AsSingle(), bone.Call("get_d").AsSingle());
        return RoomTransform * (blob.Position + u * Foci[zone].X + v * Foci[zone].Y);
    }

    internal void Excite(int zone, float alpha)
    {
        if (_excited >= 0 && zone != _excited && GodotObject.IsInstanceValid(_thoughts[_excited]))
            _thoughts[_excited]!.Call("set_color", new Color(1, 1, 1, 0));
        _excited = zone;
        _pulse = alpha;
    }

    internal void Still(float alpha)
    {
        if (!Valid) return;
        if (_motion == null && _body.HasMethod("get_time_scale") && _body.HasMethod("set_time_scale"))
        {
            _motion = _body.Call("get_time_scale").AsSingle();
            _body.Call("set_time_scale", 0f);
        }
        Layers(4);
        foreach (var item in _hands)
        {
            var a = item.Slot is "brain" or "mass" or "mass_top" or "stem" ? Mathf.Sqrt(alpha) : alpha;
            item.Mesh.SelfModulate = new Color(item.Ink, item.Ink.A * a);
        }
    }

    internal void FinishGrip()
    {
        if (Valid && _body.HasMethod("update_skeleton") && _body.GetMethodArgumentCount("update_skeleton") == 1)
            _body.Call("update_skeleton", 0f);
    }

    internal void RestoreMotion()
    {
        if (_motion is not float previous) return;
        if (GodotObject.IsInstanceValid(_body)) _body.Call("set_time_scale", previous);
        _motion = null;
        if (_layer == 4) Layers(0);
    }

    // Pairs are staged around the horizontal pressure bands, leaving one
    // of the front-facing hands free to travel up through the centre.
    internal void Hands(Vector2[] positions, float[] rotations, float[] scales,
        float[] light, float open, float curl, bool behind = false)
    {
        if (!Valid) return;
        Layers(3);
        for (int i = 0; i < 6; i++)
        {
            var arm = _arms[i];
            arm.Spread = i == 0 ? open : 0;
            arm.Curl = i == 0 ? curl : 0;
            arm.Seek(positions[i], rotations[i], 1, scales[i]);
        }
        foreach (var item in _hands)
        {
            var i = item.Slot[5] - '1';
            if ((uint)i > 5) continue;
            bool palm = item.Slot.EndsWith("_palm", StringComparison.Ordinal);
            var intensity = light[i];
            var surface = i == 0 ? .82f + open * .18f - curl * (palm ? .31f : .04f) : .90f;
            item.Mesh.ZIndex = i == 0 ? (behind ? (palm ? 56 : 58) : (palm ? 62 : 65)) : 60;
            item.Mesh.SelfModulate = item.Ink * new Color(surface * .98f, surface, surface * 1.04f, intensity);
        }
    }
}
