using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>Move only the Spine body. Health, intent, creature slots and combat targeting stay at home.</summary>
internal sealed class LivingFogActor : IDisposable
{
    private readonly NCreature _actor;
    private readonly Node2D _body;
    private readonly Control _interior;
    private readonly Transform2D _home;
    private readonly int _z;
    private readonly bool _relative;
    private readonly Vector2 _anchor;
    private readonly float _scale;
    private readonly bool _bomb;
    internal Vector2 Start { get; }

    internal static LivingFogActor? Capture(MonsterModel enemy, Control interior, bool bomb)
    {
        if ((bomb ? enemy is not GasBomb : enemy is not LivingFog)
            || NCombatRoom.Instance?.GetCreatureNode(enemy.Creature) is not { } actor
            || actor.Visuals.SpineBody?.IsAnimationStateReady() != true)
            return null;
        return new(actor, interior, bomb);
    }

    private LivingFogActor(NCreature actor, Control interior, bool bomb)
    {
        _actor = actor;
        _bomb = bomb;
        _body = actor.Visuals.Body;
        _interior = interior;
        _home = _body.Transform;
        _z = _body.ZIndex;
        _relative = _body.ZAsRelative;
        var bounds = actor.Visuals.Bounds;
        var center = bounds.GetGlobalTransform() * (bounds.Size * .5f);
        var width = bounds.Size.X * bounds.GetGlobalTransform().X.Length();
        _scale = Mathf.Min(1f, (bomb ? 111f : 194f) / Mathf.Max(width, 1f));
        // Reference the idle mouth once. The spine's own wind-up must still be free to move.
        if (!bomb)
            center = _body.GetNodeOrNull<Node2D>("AttackFXNode")?.GlobalPosition
                ?? center + new Vector2(-width * .31f, width * .09f);
        _anchor = _body.ToLocal(center);
        Start = interior.GetGlobalTransform().AffineInverse() * center;
        _body.ZAsRelative = false;
        _body.ZIndex = 1;
    }

    internal void Trigger(string name)
    {
        if (GodotObject.IsInstanceValid(_actor)) _actor.SetAnimationTrigger(name);
    }

    internal void Pose(Vector2 point, float amount, Vector2 stretch)
    {
        if (!GodotObject.IsInstanceValid(_body)) return;
        _body.Scale = _home.Scale * stretch * Mathf.Lerp(1f, _scale, amount);
        _body.Rotation = _home.Rotation + (_bomb ? 0f : .68f * amount);
        _body.GlobalPosition += _interior.GetGlobalTransform() * point - _body.ToGlobal(_anchor);
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_body)) return;
        _body.Transform = _home;
        _body.ZIndex = _z;
        _body.ZAsRelative = _relative;
    }
}
