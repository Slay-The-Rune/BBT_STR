using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Audio;

namespace BBT_STR.Combat.Patterns;

// Keep local input independent from audio availability. Only the anticipation
// may stretch. Once the first squeeze lands all contacts share the same clock.
internal sealed class KnowledgeTempo
{
    private const float Beat = 2 * KnowledgeRules.HalfBeat;
    // The phase change starts a pickup half a beat before the destination.
    // The source is still on its previous beat when the parameter is armed.
    private const float Pickup = KnowledgeRules.HalfBeat;
    // Centre the three visible contacts between the sampled transition
    // onset and the beat marker. This does not move the parameter request.
    private const float PhaseOffset = 1f / 60f;
    private const float ArmAhead = Pickup + .085f + PhaseOffset;
    private readonly GodotObject? _event;
    private readonly int _from;
    private readonly float _lead;
    private bool _changed;
    internal bool Listening { get; private set; }
    internal float Time { get; private set; }

    internal KnowledgeTempo()
    {
        try
        {
            if (NRunMusicController.Instance is { } music &&
                AccessTools.Field(music.GetType(), "_proxy")?.GetValue(music) is GodotObject proxy &&
                proxy.Get("_musicEv").AsGodotObject() is { } ev && ev.HasMethod("get_timeline_position"))
                _event = ev;
        }
        catch (Exception) { _event = null; }
        _from = Position();
        Listening = _from > 0;
        _lead = Listening ? 1.18f + Mathf.PosMod(Pickup - _from * .001f - 1.18f, Beat) + PhaseOffset : 1.36f;
        Time = -_lead;
    }

    private int Position()
    {
        if (_event == null || !GodotObject.IsInstanceValid(_event)) return -1;
        return _event.Call("get_timeline_position").AsInt32();
    }

    internal void Advance(float dt)
    {
        Time += dt;
        if (Listening && !_changed)
        {
            var now = Position();
            var local = (now - _from) * .001f - _lead;
            // Menus, slow renderers, unclocked audio and phase loops cannot
            // eat the wind-up or stall the encounter.
            if (now <= 0 || Math.Abs(local - Time) > .145f) Listening = false;
            else Time += Mathf.Clamp((local - Time) * .32f, -dt * .4f, dt * .35f);
        }
        if (!_changed && Time >= -ArmAhead)
        {
            _changed = true;
            NRunMusicController.Instance?.UpdateMusicParameter("knowledge_demon_progress", 1f);
        }
    }
}
