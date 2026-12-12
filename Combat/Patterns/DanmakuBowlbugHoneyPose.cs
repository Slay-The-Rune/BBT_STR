using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuBowlbugHoneyPose : IDisposable
{
    private const string Neck = "neck";
    private const string Bowl = "item";
    private readonly Node2D _body;
    private readonly Control _field;
    private readonly Transform2D _home;
    private readonly Vector2 _scale;
    private readonly float _facing;
    private readonly MegaSprite? _spine;
    private readonly MegaBone? _neck;
    private readonly Callable _before;
    private readonly Callable _after;
    private readonly bool _hooked;
    private float? _originalNeckRotation;

    internal static readonly Pose Rest = new(0f, 1f, 0f);
    internal Pose Current { get; private set; } = Rest;

    internal readonly record struct Pose(float NeckDegrees, float Squash, float Lean)
    {
        internal Pose Lerp(Pose other, float amount) => new(
            Mathf.Lerp(NeckDegrees, other.NeckDegrees, amount),
            Mathf.Lerp(Squash, other.Squash, amount),
            Mathf.Lerp(Lean, other.Lean, amount));
    }

    internal static DanmakuBowlbugHoneyPose? Capture(MonsterModel enemy, Control field) =>
        NCombatRoom.Instance?.GetCreatureNode(enemy.Creature) is { } actor && actor.Body is { } body
            ? new(body, actor.Visuals.SpineBody, field) : null;

    private DanmakuBowlbugHoneyPose(Node2D body, MegaSprite? spine, Control field)
    {
        _body = body;
        _field = field;
        _spine = spine;
        _home = body.Transform;
        _scale = body.Scale;
        var fieldCenter = field.GetGlobalTransformWithCanvas() * (field.Size * 0.5f);
        _facing = body.GetGlobalTransformWithCanvas().Origin.X > fieldCenter.X ? -1f : 1f;
        using var skeleton = spine?.GetSkeleton();
        _neck = skeleton?.FindBone(Neck);
        _before = Callable.From<GodotObject>(_ => ApplyNeck());
        _after = Callable.From<GodotObject>(_ => RestoreNeck());
        if (_neck != null && spine?.ConnectBeforeWorldTransformsChange(_before) == Error.Ok)
        {
            _hooked = spine.ConnectWorldTransformsChanged(_after) == Error.Ok;
            if (!_hooked)
                spine.DisconnectBeforeWorldTransformsChange(_before);
        }
    }

    internal void Apply(Pose pose)
    {
        if (!GodotObject.IsInstanceValid(_body))
            return;
        Current = pose;
        _body.Scale = _scale * new Vector2(1f / Mathf.Sqrt(pose.Squash), pose.Squash);
        _body.Rotation = _home.Rotation + Mathf.DegToRad(pose.NeckDegrees * _facing * 0.22f);
        _body.Position = _home.Origin + new Vector2(pose.Lean * _facing, (1f - pose.Squash) * 25f);
    }

    private void ApplyNeck()
    {
        if (_neck?.BoundObject is not { } bone || !GodotObject.IsInstanceValid(bone) || !bone.HasMethod("get_rotation"))
            return;
        using var rotation = bone.Call("get_rotation");
        _originalNeckRotation = rotation.AsSingle();
        _neck.SetRotation(_originalNeckRotation.Value + Current.NeckDegrees);
    }

    // Restore the local angle after Spine calculates the posed matrices so the next idle frame starts clean.
    private void RestoreNeck()
    {
        if (_originalNeckRotation is not { } rotation)
            return;
        _originalNeckRotation = null;
        _neck?.SetRotation(rotation);
    }

    internal Vector2? GetRimPosition()
    {
        if (!GodotObject.IsInstanceValid(_body) || !GodotObject.IsInstanceValid(_field))
            return null;
        var bowl = _spine?.GetGlobalBoneTransform(Bowl);
        var canvas = bowl is { } transform
            ? _body.GetCanvasTransform() * transform.Origin + new Vector2(15f * _facing, -13f)
            : _body.GetGlobalTransformWithCanvas().Origin + new Vector2(25f * _facing, -98f);
        return _field.GetGlobalTransformWithCanvas().AffineInverse() * canvas;
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_body))
        {
            if (_hooked)
            {
                _spine!.DisconnectBeforeWorldTransformsChange(_before);
                _spine.DisconnectWorldTransformsChanged(_after);
                RestoreNeck();
            }
            _body.Transform = _home;
        }
        _neck?.Dispose();
    }
}
