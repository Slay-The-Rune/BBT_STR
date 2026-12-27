using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Audio;

namespace BBT_STR.Combat.Patterns;

internal sealed class KnowledgeTempo
{
    private readonly GodotObject? _event;
    private readonly KnowledgeCadence _clock;
    internal bool Listening => _clock.Listening;
    internal float Time => _clock.Time;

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
        _clock = new KnowledgeCadence(Position());
    }

    private int Position()
    {
        if (_event == null || !GodotObject.IsInstanceValid(_event)) return -1;
        return _event.Call("get_timeline_position").AsInt32();
    }

    internal void Advance(float dt)
    {
        if (_clock.Step(dt, Listening ? Position() : -1))
            NRunMusicController.Instance?.UpdateMusicParameter("knowledge_demon_progress", 1f);
    }
}
