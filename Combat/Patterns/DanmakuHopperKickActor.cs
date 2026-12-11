using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperKickActor : IDisposable
{
    private readonly Node2D _original;
    private readonly Node2D _copy;
    private readonly MegaSprite _spine;
    private readonly bool _wasVisible;
    private (string Animation, bool Loop)? _pendingAnimation;

    internal Vector2 Home { get; }

    internal static DanmakuHopperKickActor? Create(DanmakuHopperStage stage)
    {
        if (stage.Actor?.Visuals.GetCurrentBody() is not { } original || !original.IsClass(MegaSprite.spineClassName)
            || original.Duplicate((int)Node.DuplicateFlags.UseInstantiation) is not Node2D copy)
            return null;

        foreach (var child in copy.GetChildren())
        {
            copy.RemoveChild(child);
            child.Free();
        }

        copy.Name = "HopperFlyingKick";
        stage.Layer.AddChild(copy);
        try
        {
            using var resource = original.Call("get_skeleton_data_res");
            copy.Call("set_skeleton_data_res", resource).Dispose();
            return new DanmakuHopperKickActor(stage, original, copy);
        }
        catch
        {
            copy.QueueFree();
            throw;
        }
    }

    private DanmakuHopperKickActor(DanmakuHopperStage stage, Node2D original, Node2D copy)
    {
        _original = original;
        _copy = copy;
        _spine = new MegaSprite(copy);
        var transform = stage.Layer.GetGlobalTransformWithCanvas().AffineInverse() * original.GetGlobalTransformWithCanvas();
        Home = transform.Origin - Vector2.Down * 65f;
        _wasVisible = original.Visible;
        copy.Scale = transform.Scale;
        copy.Hide();
    }

    internal void Place(Vector2 point, float flash)
    {
        _copy.Position = point + Vector2.Down * 65f;
        _copy.Modulate = new Color(1f + flash, 1f + flash, 1f + flash);
        ApplyPendingAnimation();
    }

    internal void Play(string animation, bool loop)
    {
        _pendingAnimation = (animation, loop);
        ApplyPendingAnimation();
    }

    private void ApplyPendingAnimation()
    {
        if (_pendingAnimation is not { } pending)
            return;

        using var state = _spine.TryGetAnimationState();
        if (state == null)
            return;

        _pendingAnimation = null;
        _original.Hide();
        _copy.Show();
        var (animation, loop) = pending;
        state.SetAnimation(animation, loop);
        if (!loop)
        {
            using var entry = state.GetCurrent(0);
            if (entry != null)
            {
                entry.SetMixDuration(0f);
                entry.SetTrackTime(entry.GetAnimationDuration() * 0.43f);
                entry.SetTimeScale(0f);
            }
        }
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_copy))
        {
            _copy.Hide();
            _copy.QueueFree();
        }
        if (GodotObject.IsInstanceValid(_original))
            _original.Visible = _wasVisible;
    }
}
