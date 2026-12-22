using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperKickActor : IDisposable
{
    private readonly Node2D _original;
    private readonly Node2D _copy;
    private readonly MegaSprite _spine;
    private readonly Node2D? _hand;
    private readonly Transform2D _grip;
    private readonly Callable _worldChanged;
    private readonly bool _hooked;
    private readonly bool _wasVisible;
    private static readonly Vector2 HoverCenter = new(-45, -835);
    // back leg 2 in the extended frame (6/30). The animation then swings the foot overhead.
    private static readonly Vector2 ShinCenter = new(-574, -1213);
    private bool _kicking;
    private (string Animation, bool Loop)? _pendingAnimation;

    internal Vector2 Home { get; }

    internal static DanmakuHopperKickActor? Create(DanmakuHopperStage stage)
    {
        if (stage.Actor?.Visuals.GetCurrentBody() is not { } original || !original.IsClass(MegaSprite.spineClassName)
            || ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D copy)
            return null;

        // Duplicate() also clones Spine's internal mesh children. Build a fresh rig instead.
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
        DanmakuHopperAntenna.Tint(_spine);
        var transform = stage.Layer.GetGlobalTransformWithCanvas().AffineInverse() * original.GetGlobalTransformWithCanvas();
        Home = transform * HoverCenter;
        _wasVisible = original.Visible;
        copy.Scale = Vector2.One * 0.17f;
        copy.Hide();
        // Keep the real stolen card on its original rig. The temporary kicking
        // skeleton has no CardBoneNode, so follow its live grip with a preview.
        if (stage.CardMarker is { } marker && marker.GetChildren().OfType<NCard>().FirstOrDefault()?.Model is { } model
            && stage.Actor?.Visuals.SpineBody?.GetGlobalBoneTransform("card_target_bone") is { } bone)
        {
            _grip = bone.AffineInverse() * marker.GlobalTransform;
            _hand = new Node2D { Name = "HopperGrip", ZIndex = 1 };
            copy.AddChild(_hand);
            DanmakuHopperStage.MakeCard(_hand, model, 1f);
            _worldChanged = Callable.From<GodotObject>(_ => FollowCard());
            _hooked = _spine.ConnectWorldTransformsChanged(_worldChanged) == Error.Ok;
        }
    }

    private void FollowCard()
    {
        if (_hand != null && _spine.GetGlobalBoneTransform("card_target_bone") is { } bone)
            _hand.GlobalTransform = bone * _grip;
    }

    internal void Place(Vector2 point, float flash)
    {
        _copy.Position = point - _copy.Transform.BasisXform(_kicking ? ShinCenter : HoverCenter);
        _copy.Modulate = new Color(1f + flash, 1f + flash, 1f + flash);
        ApplyPendingAnimation();
        if (!_hooked)
            FollowCard();
    }

    internal void Play(string animation, bool loop)
    {
        _kicking = !loop;
        _copy.Rotation = _kicking ? -0.184f : 0;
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
                entry.SetTrackTime(0.20f);
                entry.SetTimeScale(0f);
            }
        }
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_copy))
        {
            if (_hooked)
                _spine.DisconnectWorldTransformsChanged(_worldChanged);
            _copy.Hide();
            _copy.QueueFree();
        }
        if (GodotObject.IsInstanceValid(_original))
            _original.Visible = _wasVisible;
    }
}
