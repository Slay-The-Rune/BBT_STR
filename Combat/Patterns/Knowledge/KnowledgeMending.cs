using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeRig
{
    // One native timeline, resampled around the six attachment changes. Hands
    // and stumps retain Spine's skin, draw order, shading and replacement keys.
    private static readonly int[] GrowingArm = [4, 2, 3, 1, 5, 6];
    private static readonly float[] RestoreFrames = [17, 20, 28, 30, 35, 40];
    private static readonly StringName SetArmColor = "set_color";
    private readonly List<(GodotObject Slot, Color Tone)> _cordSlots = [];
    private int _meshKey = -1;
    private Joint[] _trunk = [];
    private bool _mending, _playedHeal;
    private float _lean, _torque, _sway, _rise, _bind;
    private Handhold[] _holds = [];
    private Node2D? _armCanvas;
    private GodotObject? _healState, _healEntry;

    private static float Smooth(float x) => Mathf.SmoothStep(0, 1, x);

    private bool UpperBody(Joint joint)
    {
        for (var j = joint; j != null; j = _joints.GetValueOrDefault(j.Parent))
            if (j.Name == "torso1") return true;
        return false;
    }

    private void LeanIntoFrame(Transform2D fieldToBone)
    {
        // Transform the fresh pose around the waist. The seat, shadow, player
        // anchors, combatant node and the root bone keep their native transforms.
        if (!_joints.TryGetValue("torso1", out var waist)) return;
        var pivot = waist.Position;
        var offset = fieldToBone.BasisXform(new Vector2(_sway, _rise + Math.Abs(_torque) * 29));
        float native = _joints.TryGetValue("neck", out var neck)
            ? Vector2.Up.AngleTo(neck.Position - pivot) : 0;
        float angle = _lean + _torque - native * (_bind * .83f);
        foreach (var joint in _trunk)
            joint.Place(pivot + offset + (joint.Position - pivot).Rotated(angle), angle);
        float nativeOpacity = 1 - Smooth((_bind - .018f) / .04f);
        foreach (var (slot, tone) in _cordSlots)
        {
            ReadOnlySpan<Variant> value = [new Color(tone, tone.A * nativeOpacity)];
            slot.Call(SetArmColor, value);
        }
        var toRoom = fieldToBone.AffineInverse();
        foreach (var grip in _holds) grip.Apply(toRoom, fieldToBone);
        // A hit can move the shoulders after the stage has already painted.
        // Rejoin the forearms to the late Spine pose in the same frame.
        if (GodotObject.IsInstanceValid(_armCanvas)) _armCanvas!.QueueRedraw();
    }

    private float ArmOpacity => Smooth(_bind / .036f);

    internal void DrawArms(Node2D c)
    {
        _armCanvas = c;
        float opacity = ArmOpacity;
        if (opacity < .001f) return;
        foreach (var grip in _holds) grip.Draw(c, opacity);
    }

    internal Vector2 ArmPoint(int hand, float u) => _holds[hand].Point(u);

    private static float HealingFrame(float t)
    {
        float before = KnowledgeWildfire.Beat(0) - 1.21f, pose = 0;
        for (int i = 0; i < RestoreFrames.Length; i++)
        {
            float at = KnowledgeWildfire.Beat(i);
            if (t < at)
            {
                float u = (t - before) / (at - before);
                float into = i == 0 ? Smooth(u) : .32f * Smooth(u / .6f) + .68f * Smooth((u - .58f) / .42f);
                return Mathf.Lerp(pose, RestoreFrames[i] - .07f, into);
            }
            before = at;
            pose = RestoreFrames[i] + .28f;
        }
        return Mathf.Lerp(pose, 59.9f, Smooth((t - before) / 3.27f));
    }

    internal void Mend(Vector2[] sockets, float t, float roll, float hold, float spread)
    {
        if (!Valid) return;
        if (!_mending)
        {
            _trunk = _joints.Values.Where(UpperBody).ToArray();
            _holds = GrowingArm.Select((arm, i) => _arms[arm - 1].Hold(i)).ToArray();
            ReadIdle(_body, _holds);
            foreach (var value in _skeleton!.Call("get_slots").AsGodotArray())
            {
                var slot = value.AsGodotObject();
                string name = slot.Call("get_data").AsGodotObject().Call("get_name").AsString();
                if (name.StartsWith("arm_", StringComparison.Ordinal))
                    _cordSlots.Add((slot, slot.Call("get_color").AsColor()));
            }
            _healState = _body.Call("get_animation_state").AsGodotObject();
            _mending = true;
        }
        if (!_playedHeal && t >= KnowledgeWildfire.Beat(0) - 1.21f && _healState != null)
        {
            _playedHeal = true;
            _healEntry = _healState.Call("set_animation", "heal", false, 0).AsGodotObject();
            _healEntry?.Call("set_mix_duration", 0f);
            _healEntry?.Call("set_time_scale", 0f);
        }
        float key = HealingFrame(t);
        if (GodotObject.IsInstanceValid(_healEntry))
            _healEntry!.Call("set_track_time", key / 30f);

        _bind = hold;
        _lean = roll * spread * 1.05f;
        _rise = KnowledgeWildfire.Offset(t).Y * .30f;
        _sway = KnowledgeWildfire.Offset(t).X * .54f;
        _torque = 0;
        for (int i = 0; i < GrowingArm.Length; i++)
        {
            float age = t - KnowledgeWildfire.Beat(i);
            float sign = i % 2 == 0 ? 1 : -1;
            float wrench = MathF.Sin((age + .08f) * 17) * MathF.Exp(-Math.Abs(age) * 5.3f);
            float tremble = MathF.Sin(age * 75) * MathF.Exp(-Math.Abs(age - .11f) * 8);
            _torque += sign * (.123f * wrench + .036f * tremble);
            _sway += 23 * sign * wrench + 7 * tremble;
            _holds[i].Pose(t, sockets[i], roll, hold, spread);
        }
        if (_playedHeal) _body.Call("update_skeleton", 0f);
        // The heal animation changes draw order as it restores attachments.
        // Resolve slots only on a new authored key, never by setup indices.
        int pose = _playedHeal ? (int)key : -1;
        if (pose != _meshKey)
        {
            _meshKey = pose;
            Layers(0);
        }
        Layers(hold <= 0 ? 0 : spread < .96f ? Carry : Rim);
    }

    internal void EndMending()
    {
        if (!_mending) return;
        _mending = false;
        _armCanvas = null;
        _holds = [];
        Cover(false);
        Layers(0);
        foreach (var (slot, tone) in _cordSlots)
            if (GodotObject.IsInstanceValid(slot)) slot.Call(SetArmColor, tone);
        _cordSlots.Clear();
        if (Valid && GodotObject.IsInstanceValid(_healState) && GodotObject.IsInstanceValid(_healEntry))
        {
            var active = _healState!.Call("get_current", 0).AsGodotObject();
            // get_current creates a new wrapper. Object identity would leave
            // the actor frozen at the final heal key. Do not override death.
            if (active?.Call("get_animation").AsGodotObject()?.Call("get_name").AsString() == "heal")
            {
                active.Call("set_time_scale", 1f);
                _healState.Call("set_animation", "idle_loop", true, 0);
            }
        }
        _healEntry = _healState = null;
    }
}
