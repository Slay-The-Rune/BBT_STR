using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=39</c> 殴打。框分三列，选列权重与小啃兽相同。
/// <c>spr_ruby_fist</c> 从框外打穿，击打把框往该向推，打中灵魂就僵直飞偏。不可消弹。
/// 每拳先在框外露脸并往后收，再打穿。三列、不可消弹、击中僵直都不变。
/// d=0 和 d≥1 都是三次。d=0 只从下方往上，d≥1 每次可从下或上。
/// </summary>
internal static class DanmakuRubyRaiderBeatPattern
{
    internal const int PatternId = 39;

    private const int BandCount = 3;

    /// <summary>原文两档都是三次。</summary>
    private const int StrikeCount = 3;

    private const float SoulBandWeightMultiplier = 2.5f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, allowFromAbove: false);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, allowFromAbove: true);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, bool allowFromAbove) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            var rng = DanmakuBulletNetworkState.PatternEmission?.CreateRandom(
                "ruby.beat", RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL) ?? Random.Shared;
            var current = -1;
            try
            {
                for (var i = 0; i < StrikeCount; i++)
                {
                    if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                        return;

                    var column = PickColumn(current, bounds, arena.LocalSoul, rng);
                    var fromAbove = allowFromAbove && rng.Next(2) == 0;
                    current = column;
                    _ = TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.12f));
                    var centerX = bounds.Position.X + bounds.Size.X / BandCount * (column + 0.5f);
                    var fist = DanmakuRubyRaiderBullets.CreateFist(
                        bounds,
                        centerX,
                        fromAbove,
                        arena.CurrentFrameThickness,
                        arena.CurrentFrameColor,
                        damagePerBullet);
                    if (field.SpawnAt(fist, enemy, "ruby.beat.fist", (uint)i) == null)
                        return;

                    if (!await DanmakuRubyRaiderSession.WaitWhile(
                            enemy,
                            field,
                            () => field.AnyUnconsumed(bullet => ReferenceEquals(bullet, fist)),
                            1.8f))
                        return;

                    var pause = i + 1 < StrikeCount
                        ? DanmakuRubyRaiderPace.BeatGapSeconds
                        : DanmakuRubyRaiderPace.BeatTailSeconds;
                    if (!await DanmakuRubyRaiderSession.Wait(enemy, field, pause))
                        return;
                }
            }
            finally
            {
                DanmakuRubyRaiderSoulStun.ClearAll();
            }
        });

    /// <summary>不连打同一列；灵魂所在列权重 ×2.5。与小啃兽选带相同。</summary>
    private static int PickColumn(int current, Rect2 bounds, DanmakuSoul? soul, Random rng)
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
            return current < 0 ? rng.Next(BandCount) : (current + 1) % BandCount;

        var roll = (float)rng.NextDouble() * total;
        for (var i = 0; i < BandCount; i++)
        {
            roll -= weights[i];
            if (roll <= 0f)
                return i;
        }

        return 0;
    }
}
