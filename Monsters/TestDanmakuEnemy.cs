using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Audio;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;
using STS2RitsuLib.Scaffolding.Godot;

namespace BBT_STR.Monsters;

/// <summary>
/// 弹幕测试敌人：第 1 轮未知意图（ACT + 弹幕）→ 攻8 → 攻6+守14 → 强化+压迫，其后循环。
/// </summary>
[RegisterMonster]
public sealed partial class TestDanmakuEnemy : ModMonsterTemplate, IDanmakuMonster
{
    private const string VisualsScenePath = "res://BBT_STR/scenes/TestDanmakuMonster.tscn";

    internal const int Attack8Damage = 8;

    internal const int Attack6Damage = 6;

    internal const int DefendBlockAmount = 14;

    internal const int StrengthBuffAmount = 3;

    internal const int MaliceOppressionAmount = 4;

    internal const int ActDanmakuPatternId = 1;

    internal const int OffenseDanmakuPatternId = 2;

    private bool _intentLoopStarted;

    private int _defendsRemainingInCycle;

    public override MonsterAssetProfile AssetProfile => new(VisualsScenePath);

    public override int MinInitialHp => 300;

    public override int MaxInitialHp => 300;

    public override bool HasDeathSfx => false;

    public override DamageSfxType TakeDamageSfxType => DamageSfxType.Armor;

    protected override NCreatureVisuals? TryCreateCreatureVisuals() =>
        RitsuGodotNodeFactories.CreateFromScenePath<NCreatureVisuals>(VisualsScenePath);

    protected override MonsterMoveStateMachine GenerateMoveStateMachine() =>
        TestDanmakuMoveStateMachine.Build(this);

    protected override CreatureAnimator? SetupCustomCreatureAnimator(MegaSprite controller)
    {
        var idle = new AnimState("idle_loop", isLooping: true);
        var attack = new AnimState("attack");
        var hurt = new AnimState("hurt");
        var die = new AnimState("die");

        attack.NextState = idle;
        hurt.NextState = idle;

        var animator = new CreatureAnimator(idle, controller);
        animator.AddAnyState("Idle", idle);
        animator.AddAnyState("Dead", die);
        animator.AddAnyState("Hit", hurt);
        animator.AddAnyState("Attack", attack);
        return animator;
    }
}
