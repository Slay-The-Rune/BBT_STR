using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>原版怪物弹幕生成锚点（嘴 / 喷口等）。</summary>
internal static class DanmakuMonsterAnchor
{
    /// <summary>毛绒伏地虫喷口：<c>Visuals/SpitParticlesBone</c>（<c>particle_attach</c>）。</summary>
    internal const string FuzzyWurmSpitBonePath = "Visuals/SpitParticlesBone";

    /// <summary>瞄准骨：原版水平对准目标用。</summary>
    internal const string FuzzyWurmAimBonePath = "Visuals/SpineBoneNode";

    /// <summary>墨影幻灵 Attack 喷墨骨（触手尖）。</summary>
    internal const string VantomSprayBonePath = "Visuals/SprayBoneNode";

    /// <summary>墨影幻灵尾巴槽，喷墨骨缺失时的高度回退。</summary>
    internal const string VantomTailSlotPath = "Visuals/TailSlotNode";

    /// <summary>中史莱姆吐液瞄准骨。</summary>
    internal const string SlimeSpitTargetPath = "Visuals/SpitTarget";

    internal static Vector2? TryGetSpitMouthGlobal(MonsterModel monster)
    {
        if (monster is FuzzyWurmCrawler)
        {
            return TryGetSpecialNodeGlobal(monster.Creature, FuzzyWurmSpitBonePath)
                ?? TryGetCreatureCenterGlobal(monster.Creature);
        }

        if (monster is LeafSlimeM or TwigSlimeM)
        {
            return TryGetSpecialNodeGlobal(monster.Creature, SlimeSpitTargetPath)
                ?? TryGetCreatureCenterGlobal(monster.Creature);
        }

        return TryGetCreatureCenterGlobal(monster.Creature);
    }

    internal static Vector2? TryGetSpitMouthFieldLocal(MonsterModel monster)
    {
        var global = TryGetSpitMouthGlobal(monster);
        return global is { } g ? DanmakuCoordBridge.TryGlobalToBulletField(g) : null;
    }

    /// <summary>触手喷墨点在弹场内的位置；只取 Y 用来对齐小圆框。</summary>
    internal static Vector2? TryGetVantomTentacleFieldLocal(MonsterModel monster)
    {
        var global = TryGetVantomTentacleGlobal(monster.Creature);
        return global is { } g ? DanmakuCoordBridge.TryGlobalToBulletField(g) : null;
    }

    internal static float? TryGetVantomTentacleGlobalY(Creature? creature) =>
        TryGetVantomTentacleGlobal(creature)?.Y;

    internal static Vector2? TryGetVantomWhipRootGlobal(Creature creature) =>
        TryGetSpecialNodeGlobal(creature, VantomTailSlotPath) ?? TryGetCreatureCenterGlobal(creature);

    private static Vector2? TryGetVantomTentacleGlobal(Creature? creature)
    {
        if (creature == null)
            return null;

        return TryGetSpecialNodeGlobal(creature, VantomSprayBonePath)
            ?? TryGetSpecialNodeGlobal(creature, VantomTailSlotPath)
            ?? TryGetCreatureCenterGlobal(creature);
    }

    /// <summary>将伏地虫 <c>aim_adjust</c> 水平对准弹场内一点（全局 X），仿原版 AcidGoop。</summary>
    internal static void TryAimFuzzyWurmAtFieldPoint(MonsterModel monster, Vector2 fieldLocalTarget)
    {
        if (monster is not FuzzyWurmCrawler)
            return;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(monster.Creature);
        if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            return;

        var aimNode = creatureNode.GetSpecialNode<Node2D>(FuzzyWurmAimBonePath);
        if (aimNode == null || !GodotObject.IsInstanceValid(aimNode))
            return;

        var targetGlobal = DanmakuCoordBridge.TryBulletFieldToGlobal(fieldLocalTarget);
        if (targetGlobal is not { } target)
            return;

        aimNode.Position = Vector2.Left * (creatureNode.GlobalPosition.X - target.X);
    }

    private static Vector2? TryGetSpecialNodeGlobal(Creature creature, string specialPath)
    {
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            return null;

        var node = creatureNode.GetSpecialNode<Node2D>(specialPath);
        if (node == null || !GodotObject.IsInstanceValid(node))
            return null;

        return node.GlobalPosition;
    }

    private static Vector2? TryGetCreatureCenterGlobal(Creature? creature)
    {
        if (creature == null)
            return null;

        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (creatureNode == null || !GodotObject.IsInstanceValid(creatureNode))
            return null;

        return creatureNode.VfxSpawnPosition;
    }
}
