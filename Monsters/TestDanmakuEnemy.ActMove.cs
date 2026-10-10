using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace BBT_STR.Monsters;

public sealed partial class TestDanmakuEnemy
{
    internal Task ExecuteActIntentMove(IReadOnlyList<Creature> targets)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(this))
            return ActIntentVisualOnlyAsync();

        return DanmakuPhase.RunAsync(() => ActIntentMove(targets));
    }

    private async Task ActIntentVisualOnlyAsync()
    {
        await CreatureCmd.TriggerAnim(Creature, "Cast", 0.35f);
    }

    private async Task ActIntentMove(IReadOnlyList<Creature> targets)
    {
        await CreatureCmd.TriggerAnim(Creature, "Cast", 0.35f);

        var combatState = Creature.CombatState;
        if (combatState != null)
        {
            var choiceContext = new ThrowingPlayerChoiceContext();

            foreach (var player in combatState.Players)
            {
                if (!player.Creature.IsAlive)
                    continue;

                await PowerCmd.Apply<ActPower>(
                    choiceContext,
                    player.Creature,
                    1m,
                    Creature,
                    null);
            }
        }

        await CreatureCmd.TriggerAnim(Creature, "Attack", 0.35f);
        await DanmakuPatternResolver.RunForMoveAsync(this, ActDanmakuPatternId, Attack8Damage);
    }
}
