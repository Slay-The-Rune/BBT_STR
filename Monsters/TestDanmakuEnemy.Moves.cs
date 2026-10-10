using System.Collections.Generic;
using System.Threading.Tasks;
using BBT_STR.Combat;
using BBT_STR.Powers;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;

namespace BBT_STR.Monsters;

public sealed partial class TestDanmakuEnemy
{
    internal bool IntentLoopStarted => _intentLoopStarted;

    internal Task ExecuteAttack8Move(IReadOnlyList<Creature> targets)
    {
        if (!DanmakuCombatGate.ShouldReplaceMoveWithDanmaku(this))
            return Attack8MoveVisualOnlyAsync();

        return DanmakuPhase.RunAsync(() => Attack8Move(targets));
    }

    private async Task Attack8MoveVisualOnlyAsync()
    {
        await CreatureCmd.TriggerAnim(Creature, "Attack", 0.35f);
    }

    internal Task ExecuteAttack6DefendMove(IReadOnlyList<Creature> targets) =>
        Attack6DefendMove(targets);

    internal Task ExecuteBuffMaliceMove(IReadOnlyList<Creature> targets) => BuffMaliceMove(targets);

    /// <summary>循环段内第 6 轮后是否还需再打一轮攻6+守14（第 7 轮）。</summary>
    internal bool TryConsumeExtraDefendInCycle()
    {
        if (!_intentLoopStarted || _defendsRemainingInCycle <= 1)
            return false;

        _defendsRemainingInCycle--;
        return true;
    }

    private async Task Attack8Move(IReadOnlyList<Creature> targets)
    {
        await CreatureCmd.TriggerAnim(Creature, "Attack", 0.35f);
        await DanmakuPatternResolver.RunForMoveAsync(this, OffenseDanmakuPatternId, Attack8Damage);

        if (_intentLoopStarted)
            _defendsRemainingInCycle = 2;
    }

    private async Task Attack6DefendMove(IReadOnlyList<Creature> targets)
    {
        await DamageCmd.Attack(Attack6Damage)
            .FromMonster(this)
            .WithAttackerAnim("Attack", 0.35f)
            .Execute(null);
        await CreatureCmd.GainBlock(Creature, DefendBlockAmount, ValueProp.Move, null);
    }

    private async Task BuffMaliceMove(IReadOnlyList<Creature> targets)
    {
        await CreatureCmd.TriggerAnim(Creature, "Cast", 0.35f);

        var choiceContext = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<StrengthPower>(
            choiceContext,
            Creature,
            StrengthBuffAmount,
            Creature,
            null);

        var combatState = Creature.CombatState;
        if (combatState != null)
        {
            foreach (var player in combatState.Players)
            {
                if (!player.Creature.IsAlive)
                    continue;

                await PowerCmd.Apply<TPSuppressPower>(
                    choiceContext,
                    player.Creature,
                    MaliceOppressionAmount,
                    Creature,
                    null);
            }
        }

        if (!_intentLoopStarted)
            _intentLoopStarted = true;
    }
}
