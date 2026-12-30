using Godot;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// Hand the current attacker's live Spine body over to the front-facing
/// instance in the ring. Never move the creature, intent or hitbox itself.
internal sealed class BoxingLeap(PunchConstruct enemy) : IDisposable
{
    internal const string Script = "res://BBT_STR/spine/punch_construct/leap.gd";
    private Node2D? _body;
    private float _homeAlpha;
    private bool _parked;

    internal async Task TakeOff()
    {
        var combat = enemy.CombatState;
        if (NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals.GetCurrentBody() is not { } body ||
            !body.IsVisibleInTree() || body.IsQueuedForDeletion()) return;

        _body = body;
        _homeAlpha = body.Modulate.A;
        var rig = new Node { Name = "BoxingTakeoff" };
        try
        {
            rig.SetScript(GD.Load<GDScript>(Script));
            body.GetParent().AddChild(rig);
            if (!rig.Call("bind_body", body).AsBool()) return;

            const float spring = 6, exit = 16;
            float elapsed = 0;
            while (elapsed < exit)
            {
                float dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!DanmakuPhase.IsCurrentCombat(combat) || !enemy.Creature.IsAlive ||
                    !GodotObject.IsInstanceValid(body) || !body.IsInsideTree() ||
                    !GodotObject.IsInstanceValid(rig) || !rig.IsInsideTree()) return;
                if (BoxingStage.Paused) continue;
                float next = Math.Min(exit, elapsed + BoxingRound.ActionHz * dt);
                if (elapsed < spring && next >= spring) BoxingStage.Fx("snd_heavyswing", .48f, 1.19f);
                elapsed = next;
                rig.Call("rise", elapsed / spring, (elapsed - spring) / (exit - spring)).Dispose();
            }
            _parked = true;
            body.Modulate = body.Modulate with { A = 0f };
        }
        finally
        {
            if (GodotObject.IsInstanceValid(rig))
            {
                rig.Call("unbind").Dispose();
                rig.QueueFree();
            }
        }
    }

    internal void Return(float progress)
    {
        if (_parked && GodotObject.IsInstanceValid(_body) && !_body!.IsQueuedForDeletion())
            _body.Modulate = _body.Modulate with { A = _homeAlpha * Mathf.SmoothStep(.32f, .85f, progress) };
    }

    public void Dispose() => Return(1f);
}
