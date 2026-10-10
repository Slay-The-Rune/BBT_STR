using System.Collections.Generic;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace BBT_STR.Monsters;

/// <summary>
/// 弹幕测试敌人意图：ACT → 攻8 → 攻6+守14 → 强化+压迫 → 循环（攻8 → 攻6+守14 ×2 → 强化+压迫）。
/// </summary>
internal static class TestDanmakuMoveStateMachine
{
    internal const string ActIntentMoveId = "ACT_INTENT";
    internal const string Attack8MoveId = "ATTACK_8";
    internal const string Attack6DefendMoveId = "ATTACK_6_DEFEND";
    internal const string BuffMaliceMoveId = "BUFF_MALICE";
    internal const string DefendFollowupBranchId = "DEFEND_FOLLOWUP";

    internal static MonsterMoveStateMachine Build(TestDanmakuEnemy enemy)
    {
        var actMove = new MoveState(
            ActIntentMoveId,
            enemy.ExecuteActIntentMove,
            new UnknownIntent());

        var attack8Move = new MoveState(
            Attack8MoveId,
            enemy.ExecuteAttack8Move,
            new SingleAttackIntent(TestDanmakuEnemy.Attack8Damage));

        var attack6DefendMove = new MoveState(
            Attack6DefendMoveId,
            enemy.ExecuteAttack6DefendMove,
            new SingleAttackIntent(TestDanmakuEnemy.Attack6Damage),
            new DefendIntent());

        var buffMaliceMove = new MoveState(
            BuffMaliceMoveId,
            enemy.ExecuteBuffMaliceMove,
            new BuffIntent(),
            new CardDebuffIntent());

        var defendFollowup = new ConditionalBranchState(DefendFollowupBranchId);
        defendFollowup.AddState(attack6DefendMove, () => enemy.TryConsumeExtraDefendInCycle());
        defendFollowup.AddState(buffMaliceMove, () => true);

        actMove.FollowUpState = attack8Move;
        attack8Move.FollowUpState = attack6DefendMove;
        attack6DefendMove.FollowUpState = defendFollowup;
        buffMaliceMove.FollowUpState = attack8Move;

        return new MonsterMoveStateMachine(
            [actMove, attack8Move, attack6DefendMove, buffMaliceMove, defendFollowup],
            actMove);
    }
}
