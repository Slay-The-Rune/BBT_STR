using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=36</c> 挥舞。带柄小白斧 <c>spr_ruby_axe_handled</c> 从斧手挥出的一侧掷进框，
/// 按第一章 <c>obj_axebullet</c>（控制器 type 85）向左初速、向右重力划开口朝右的 U，
/// 飞过可玩区右缘后消失。原像素放大 4 倍，判定跟着放大。
/// d=0 三次，相邻斧隔 44 帧。d≥1 四次，间隔 1 秒。
/// 弧线形状仍是向左初速、向右重力，整段按 <see cref="DanmakuRubyRaiderPace.SwingTimeScale"/> 倍时间缩放。
/// </summary>
internal static class DanmakuRubyRaiderSwingPattern
{
    internal const int PatternId = 36;

    /// <summary>与其它 Deltarune 移植相同的框高参考（<see cref="DanmakuKnightToothBullet.DrBoxPx"/>）。</summary>
    private const float DrBoxPx = DanmakuKnightToothBullet.DrBoxPx;

    /// <summary>
    /// 原作 <c>x &gt;= view_x + 700</c> 才销毁。640 宽画面的右缘大约在 +640，多出去 60px。
    /// 这里把可玩区右缘当成那条边。
    /// </summary>
    private const float DestroyPastEdgeDr = 60f;

    /// <summary>出生时判定外缘离可玩区右缘的空隙。</summary>
    private const float SpawnClearancePx = 6f;

    /// <summary>
    /// 时间缩放之后，最慢一把大约 3 秒飞过右缘。上限只防卡死。
    /// 重叠出手后，这是整组斧都离开的上限，不是两把之间的间隔。
    /// </summary>
    private const float FlightCapSeconds = 6.5f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(
            enemy,
            damagePerBullet,
            swings: 3,
            intervalSeconds: DanmakuRubyRaiderPace.SwingIntervalD0Seconds,
            tailSeconds: DanmakuRubyRaiderPace.SwingTailD0Seconds);

    /// <summary>d≥1 四次，间隔 1 秒。弧线按时间缩放加快，开口方向不变。</summary>
    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(
            enemy,
            damagePerBullet,
            swings: 4,
            intervalSeconds: DanmakuRubyRaiderPace.SwingIntervalD1Seconds,
            tailSeconds: DanmakuRubyRaiderPace.SwingTailD1Seconds);

    private static Task RunAsync(
        MonsterModel enemy,
        int damagePerBullet,
        int swings,
        float intervalSeconds,
        float tailSeconds) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            _ = arena;
            if (!await DanmakuRubyRaiderSession.Wait(enemy, field, DanmakuRubyRaiderPace.SwingPreSeconds))
                return;

            var origin = DanmakuRubyRaiderAnchors.TryCenterField(enemy);
            var scale = bounds.Size.Y / DrBoxPx;
            var (spawn, destroyX) = SpawnAndDestroy(bounds, scale);
            var thrown = new List<DanmakuBullet>(swings);
            for (var i = 0; i < swings; i++)
            {
                if (!DanmakuRubyRaiderSession.Alive(enemy, field))
                    return;

                _ = TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.12f));
                DanmakuCombatSounds.PlayWideSlashLow();
                var axe = DanmakuRubyRaiderBullets.CreateSwingAxe(spawn, scale, destroyX, damagePerBullet, origin);
                if (field.SpawnAt(axe, enemy, "ruby.swing.axe", (uint)i) == null)
                    return;

                thrown.Add(axe);
                if (i + 1 < swings && !await DanmakuRubyRaiderSession.Wait(enemy, field, intervalSeconds))
                    return;
            }

            if (!await DanmakuRubyRaiderSession.WaitWhile(
                    enemy,
                    field,
                    () => field.AnyUnconsumed(bullet => thrown.Exists(axe => ReferenceEquals(bullet, axe))),
                    FlightCapSeconds))
                return;

            if (tailSeconds > 0f)
                await DanmakuRubyRaiderSession.Wait(enemy, field, tailSeconds);
        });

    /// <summary>
    /// 原作出生在 <c>view_x + 540</c>、<c>battlesolid.y</c>。这里是弧线的起点：可玩区右缘外、框心高度，
    /// 旋转判定整个在框外，灵魂贴着右缘也不会一出生就被打中。斧子先从斧手身上甩到这里，再接原弧线。
    /// 销毁线保证在起点右边，否则第一帧就会被删掉。
    /// </summary>
    private static (Vector2 Spawn, float DestroyX) SpawnAndDestroy(Rect2 bounds, float scale)
    {
        var right = bounds.Position.X + bounds.Size.X;
        var spawnX = right + DanmakuRubyRaiderBullets.SwingAxeReach + SpawnClearancePx;
        var destroyX = Mathf.Max(right + DestroyPastEdgeDr * Mathf.Max(scale, 0.01f), spawnX + 24f);
        return (new Vector2(spawnX, bounds.GetCenter().Y), destroyX);
    }
}
