using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace BBT_STR.Act4;

internal record VisionDefinition(string Key, int Hp, int Damage, int Hits = 1);

internal static class VisionSequence
{
    internal static readonly VisionDefinition[] All =
    [
        new("darv", 24, 8),
        new("tezcatara", 30, 5, 2),
        new("pael", 36, 12),
        new("nonupeipe", 40, 5, 3),
        new("tanx", 48, 18),
        new("vakuu", 52, 7, 3),
        new("orobas", 60, 24)
    ];
}

[RegisterMonster]
public sealed class AncientVision : ModMonsterTemplate
{
    internal VisionDefinition Definition { get; set; } = VisionSequence.All[0];
    public override int MinInitialHp => Definition.Hp;
    public override int MaxInitialHp => Definition.Hp;
    public override bool HasDeathSfx => false;
    public override LocString Title => L10NMonsterLookup(Id.Entry + "." + Definition.Key + ".name");
    public override IEnumerable<string> AssetPaths => [];

    protected override NCreatureVisuals TryCreateCreatureVisuals()
    {
        var visuals = new NCreatureVisuals { Name = "AncientVision" };
        void Attach(Node child)
        {
            visuals.AddChild(child);
            child.Owner = visuals;
            child.UniqueNameInOwner = true;
        }
        Attach(new Sprite2D
        {
            Name = "Visuals", Texture = GD.Load<Texture2D>($"res://BBT_STR/images/monsters/{Definition.Key}.png"),
            Position = new Vector2(0, -176), Scale = Vector2.One * 1.38f
        });
        Attach(new Control
        {
            Name = "Bounds", Position = new Vector2(-160, -312), Size = new Vector2(320, 312),
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        Attach(new Marker2D { Name = "IntentPos", Position = new Vector2(0, -348) });
        Attach(new Marker2D { Name = "CenterPos", Position = new Vector2(0, -150) });
        Attach(new Marker2D { Name = "TalkPos", Position = new Vector2(-120, -244) });
        return visuals;
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var move = new MoveState("ECHO", Echo, Definition.Hits == 1
            ? new SingleAttackIntent(Definition.Damage)
            : new MultiAttackIntent(Definition.Damage, Definition.Hits));
        move.FollowUpState = move;
        return new MonsterMoveStateMachine([move], move);
    }

    private async Task Echo(IReadOnlyList<Creature> targets)
    {
        await DamageCmd.Attack(Definition.Damage).WithHitCount(Definition.Hits)
            .FromMonster(this).WithHitFx("vfx/vfx_attack_slash").Execute(null);
    }
}
