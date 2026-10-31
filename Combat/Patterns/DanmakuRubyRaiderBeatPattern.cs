using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=39</c> 殴打。框分三列，<c>spr_ruby_fist</c> 从外侧击穿。
/// 选列权重与小啃兽相同。d=0 和 d≥1 都打四次；d=0 只从下方往上，d≥1 每次可从下或上。不可消弹。
/// </summary>
internal static class DanmakuRubyRaiderBeatPattern
{
    internal const int PatternId = 39;

    private const int BandCount = 3;

    /// <summary>实测续锁：两档都是四次。</summary>
    private const int StrikeCount = 4;

    private const float SoulBandWeightMultiplier = 2.5f;

    private static readonly Random Rng = new();

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, allowFromAbove: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, allowFromAbove: true);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, bool allowFromAbove) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            var current = -1;
            try
            {
                for (var i = 0; i < StrikeCount; i++)
                {
                    if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                        return;

                    var column = PickColumn(current, bounds, arena.LocalSoul);
                    var fromAbove = allowFromAbove && Rng.Next(2) == 0;
                    current = column;
                    TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.12f));
                    DanmakuCombatSounds.PlayColonImpact();
                    var centerX = bounds.Position.X + bounds.Size.X / BandCount * (column + 0.5f);
                    var fist = DanmakuRubyRaiderBullets.CreateFist(bounds, centerX, fromAbove, damagePerBullet);
                    if (field.Spawn(fist, enemy) == null)
                        return;

                    if (!await DanmakuRubyRaiderSession.WaitWhile(
                            enemy,
                            field,
                            () => field.AnyUnconsumed(bullet => ReferenceEquals(bullet, fist)),
                            1.4f))
                        return;

                    if (!await DanmakuRubyRaiderSession.Wait(enemy, field, 0.36f))
                        return;
                }
            }
            finally
            {
                DanmakuRubyRaiderSoulStun.ClearAll();
            }
        });

    /// <summary>不连打同一列；灵魂所在列权重 ×2.5。与小啃兽选带相同。</summary>
    private static int PickColumn(int current, Rect2 bounds, DanmakuSoul? soul)
    {
        var soulBand = -1;
        if (soul != null && GodotObject.IsInstanceValid(soul.Node))
            soulBand = DanmakuNibbitScratchBullet.GetColumnIndexForX(bounds, soul.GetHitbox().GetCenter().X);

        var weights = new float[BandCount];
        var total = 0f;
        for (var i = 0; i < BandCount; i++)
        {
            if (i == current)
                continue;

            weights[i] = i == soulBand ? SoulBandWeightMultiplier : 1f;
            total += weights[i];
        }

        if (total <= 0f)
            return current < 0 ? Rng.Next(BandCount) : (current + 1) % BandCount;

        var roll = (float)Rng.NextDouble() * total;
        for (var i = 0; i < BandCount; i++)
        {
            roll -= weights[i];
            if (roll <= 0f)
                return i;
        }

        return 0;
    }
}
