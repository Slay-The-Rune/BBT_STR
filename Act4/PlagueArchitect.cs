using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Act4;

[RegisterMonster]
public sealed class PlagueArchitect : ModMonsterTemplate
{
    // The underlying HP is the final body, so normal encounter scaling applies once.
    public override int MinInitialHp => 260;
    public override int MaxInitialHp => MinInitialHp;
    public override bool HasDeathSfx => false;
    public override MonsterAssetProfile AssetProfile => new("res://scenes/creature_visuals/architect.tscn");
    protected override NCreatureVisuals TryCreateCreatureVisuals() => ModelDb.Monster<Architect>().CreateVisuals();
    protected override CreatureAnimator SetupCustomCreatureAnimator(MegaSprite controller) =>
        ModelDb.Monster<Architect>().GenerateAnimator(controller);

    internal bool IsSealed { get; private set; }
    private int _resolved;
    private int _nextRound = 2;
    private Creature? _vision;
    private VisionStage _stage = null!;

    private int Damage => IsSealed ? 8 + _resolved * 2 : 32;

    public override async Task AfterAddedToRoom()
    {
        await base.AfterAddedToRoom();
        _stage = new VisionStage();
        var context = new ThrowingPlayerChoiceContext();
        await PowerCmd.Apply<ArchitectInvinciblePower>(context, Creature, 200, Creature, null);
        await PowerCmd.Apply<TwistedPlaguePower>(context, Creature, VisionSequence.All.Length, Creature, null);
        IsSealed = true;
        SetHpDisplay(HpDisplay.InfiniteWithoutNumbers);
        Speak("opening");
    }

    private void SetHpDisplay(HpDisplay display)
    {
        Creature.HpDisplay = display;
        Creature.GetCreatureNode()?.GetNodeOrNull<NCreatureStateDisplay>("%HealthBar")
            ?.GetNodeOrNull<NHealthBar>("%HealthBar")?.RefreshValues();
    }

    private void Speak(string key) =>
        TalkCmd.Play(L10NMonsterLookup(Id.Entry + ".talk." + key), Creature, VfxColor.DarkGray, VfxDuration.VeryLong);

    public override bool ShouldAllowTargeting(Creature target) => !IsSealed || target != Creature;
    public override bool ShouldAllowHitting(Creature creature) => !IsSealed || creature != Creature;
    public override bool ShouldDie(Creature creature) => !IsSealed || creature != Creature;

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (IsSealed && creature == Creature)
            await CreatureCmd.SetCurrentHp(Creature, Creature.MaxHp);
    }

    public override async Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!IsSealed || side != CombatSide.Player || _vision != null || combatState.RoundNumber < _nextRound)
            return;

        _nextRound = combatState.RoundNumber + 2;
        var vision = (AncientVision)ModelDb.Monster<AncientVision>().ToMutable();
        vision.Definition = VisionSequence.All[_resolved];
        _vision = combatState.CreateCreature(vision, CombatSide.Enemy, null);
        await CreatureCmd.Add(_vision);
        if (_vision != null)
            _stage.Enter(Creature, _vision, _resolved);
    }

    public override async Task AfterDeath(PlayerChoiceContext choiceContext, Creature creature,
        CardModel? source, bool wasRemovalPrevented, float deathAnimLength)
    {
        if (wasRemovalPrevented || creature != _vision)
            return;

        _vision = null;
        _resolved++;
        _stage.Exit(Creature);
        if (_resolved == VisionSequence.All.Length)
        {
            IsSealed = false;
            SetHpDisplay(HpDisplay.Normal);
        }
        if (Creature.GetPower<TwistedPlaguePower>() is { } plague)
            await PowerCmd.Decrement(plague);

        SetMoveImmediate((MoveState)MoveStateMachine!.States["SHATTER"], forceTransition: true);
        Speak(_resolved.ToString());
    }

    public override void BeforeRemovedFromRoom()
    {
        _stage?.Exit(Creature);
        base.BeforeRemovedFromRoom();
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var choose = new ConditionalBranchState("CHECK_VISION");
        var strike = new MoveState("VERDICT", Verdict, new SingleAttackIntent(() => Damage)) { FollowUpState = choose };
        var absent = new MoveState("ABSENT", _ => Task.CompletedTask, new HiddenIntent()) { FollowUpState = choose };
        var broken = new MoveState("SHATTER", _ => Task.CompletedTask, new StunIntent()) { FollowUpState = choose };
        choose.AddState(absent, () => _vision != null);
        choose.AddState(strike, () => true);
        return new MonsterMoveStateMachine([strike, absent, broken, choose], strike);
    }

    private async Task Verdict(IReadOnlyList<Creature> targets)
    {
        if (_vision != null)
            return;
        await DamageCmd.Attack(Damage).FromMonster(this).WithAttackerAnim("Attack", 0.4f)
            .WithHitFx("vfx/vfx_attack_lightning").Execute(null);
    }
}
