using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuBowlbugRockPosition
{
    private static readonly ConditionalWeakTable<BowlbugRock, DanmakuBowlbugRockPosition> Parked = new();
    private readonly BowlbugRock _rock;
    private readonly ICombatState _combat;
    private readonly NCreature _actor;
    private readonly Vector2 _home;
    private readonly Vector2 _visualHome;
    private readonly Vector2 _offset;
    private bool _cleared;

    private DanmakuBowlbugRockPosition(BowlbugRock rock, NCreature actor, Vector2 canvasOffset)
    {
        _rock = rock;
        _combat = rock.CombatState;
        _actor = actor;
        _home = actor.GlobalPosition;
        _visualHome = actor.Visuals.Position;
        _offset = actor.GetCanvasTransform().BasisXformInv(canvasOffset);
        CombatManager.Instance.CombatEnded += OnCombatEnded;
        CombatManager.Instance.CombatSetUp += OnCombatSetUp;
        actor.TreeExiting += Restore;
        rock.Creature.Died += OnDeath;
        Pose(0f, 1f);
    }

    internal static void Park(BowlbugRock rock, NCreature actor, Node2D stage, Vector2 spot)
    {
        if (Parked.TryGetValue(rock, out var previous))
            previous.Restore();
        var bounds = actor.Visuals.Bounds;
        var homeFeet = bounds.GetGlobalTransformWithCanvas() * (bounds.Size * new Vector2(0.5f, 1f));
        Parked.Add(rock, new(rock, actor, stage.GetGlobalTransformWithCanvas() * spot - homeFeet));
    }

    internal static async Task AlignAfterArenaAsync(BowlbugRock rock)
    {
        if (!Parked.TryGetValue(rock, out var parked))
            return;
        if (!await DanmakuPhase.WaitUntilClearAsync(parked._combat))
        {
            parked.Restore();
            return;
        }
        await DanmakuFrameWait.WaitSecondsAsync(0.35f);
        await parked.AnimateAsync(0.55f, t => parked.Pose(t, 1f));
    }

    internal static async Task ReturnDuringWakeAsync(BowlbugRock rock, Task wake)
    {
        if (!Parked.TryGetValue(rock, out var parked))
        {
            await wake;
            return;
        }
        try
        {
            await Task.WhenAll(wake, parked.AnimateAsync(0.55f, t => parked.Pose(1f - t, 1f - t)));
        }
        finally { parked.Restore(); }
    }

    private void Pose(float actorProgress, float visualProgress)
    {
        if (!GodotObject.IsInstanceValid(_actor) || !GodotObject.IsInstanceValid(_actor.Visuals))
            return;
        _actor.GlobalPosition = _home + _offset * actorProgress;
        _actor.Visuals.Position = _visualHome + _actor.GetGlobalTransform().BasisXformInv(_offset * (visualProgress - actorProgress));
    }

    private async Task AnimateAsync(float seconds, Action<float> frame)
    {
        var elapsed = 0f;
        while (!_cleared && DanmakuPhase.IsCurrentCombat(_combat) && _rock.Creature.IsAlive)
        {
            var t = Mathf.Min(elapsed / seconds, 1f);
            frame(t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(2f * (1f - t), 3f) / 2f);
            if (t >= 1f)
                return;
            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
    }

    private void OnDeath(Creature _) => Pose(1f, 1f);

    private void OnCombatEnded(CombatRoom room)
    {
        if (ReferenceEquals(room.CombatState, _combat))
            Restore();
    }

    private void OnCombatSetUp(ICombatState combat)
    {
        if (!ReferenceEquals(combat, _combat))
            Restore();
    }

    private void Restore()
    {
        if (_cleared)
            return;
        _cleared = true;
        Parked.Remove(_rock);
        CombatManager.Instance.CombatEnded -= OnCombatEnded;
        CombatManager.Instance.CombatSetUp -= OnCombatSetUp;
        _rock.Creature.Died -= OnDeath;
        if (GodotObject.IsInstanceValid(_actor))
        {
            _actor.TreeExiting -= Restore;
            Pose(0f, 0f);
        }
    }
}
