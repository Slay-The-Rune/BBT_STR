using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=43</c> 放狗。红爪跟着灵魂，A 秒后锁死并斩下，反复直到其他怪物的回合结束。
/// 每次斩击猪往前拱一下。d=0 的 A 是 <see cref="DanmakuRubyRaiderHoundBullet.FollowLockSeconds"/>，d≥1 少 0.1 秒。
/// 场上没有其他怪物在行动时，连斩 8 次。每记伤害跟意图：无进阶 4，致命敌人 5。
/// 一只爪淡完后隔 <see cref="GapSeconds"/> 才出下一只，不会接成一片。
/// </summary>
internal static class DanmakuRubyRaiderHoundPattern
{
    internal const int PatternId = 43;

    private const string AttackSfx =
        "event:/sfx/enemy/enemy_attacks/tracker_ruby_raider/tracker_ruby_raider_attack";

    private const float GapSeconds = 0.14f;

    /// <summary>一只爪最长占用时间的上限，防止弹被意外清掉后卡住。</summary>
    private const float ClawTimeoutSeconds = 2f;

    private const float NudgePx = 26f;

    private const float NudgeOutSeconds = 0.05f;

    private const float NudgeBackSeconds = 0.18f;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, DanmakuRubyRaiderHoundBullet.FollowLockSeconds);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet, DanmakuRubyRaiderHoundBullet.FollowLockSeconds - 0.1f);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet, float followSeconds) =>
        DanmakuRubyRaiderSession.Run(enemy, async (arena, field, bounds) =>
        {
            var visuals = NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals;
            var home = visuals != null && GodotObject.IsInstanceValid(visuals) ? visuals.Position : Vector2.Zero;
            Tween? nudge = null;
            _ = TaskHelper.RunSafely(CreatureCmd.TriggerAnim(enemy.Creature, "Attack", 0.8f));
            try
            {
                var strikes = 0;
                var sawOther = false;
                while (DanmakuRubyRaiderSession.Alive(enemy, field))
                {
                    var others = DanmakuEnemyTurns.OthersInProgress(enemy.Creature);
                    if (others)
                        sawOther = true;
                    else if (sawOther || strikes >= DanmakuRubyRaiderHoundBullet.SoloStrikes)
                        break;

                    var soulCenter = DanmakuRubyRaiderSession.TrySoulCenter(arena) ?? bounds.GetCenter();
                    var claw = DanmakuRubyRaiderHoundBullet.Create(bounds, soulCenter, followSeconds, damagePerBullet);
                    if (field.SpawnAt(claw, enemy, "ruby.hound.claw", (uint)strikes) == null)
                        return;

                    var runtime = claw.HoundRuntime!;
                    if (!await DanmakuRubyRaiderSession.WaitWhile(
                            enemy,
                            field,
                            () => !runtime.Slashed && !claw.Consumed,
                            ClawTimeoutSeconds))
                        return;

                    if (runtime.Slashed)
                    {
                        SfxCmd.Play(AttackSfx);
                        nudge = Nudge(visuals, home, nudge);
                    }

                    strikes++;
                    if (!await DanmakuRubyRaiderSession.WaitWhile(
                            enemy,
                            field,
                            () => field.AnyUnconsumed(bullet => ReferenceEquals(bullet, claw)),
                            ClawTimeoutSeconds))
                        return;

                    if (!await DanmakuRubyRaiderSession.Wait(enemy, field, GapSeconds))
                        return;
                }
            }
            finally
            {
                if (nudge != null && GodotObject.IsInstanceValid(nudge))
                    nudge.Kill();
                if (visuals != null && GodotObject.IsInstanceValid(visuals))
                    visuals.Position = home;
            }
        });

    /// <summary>朝玩家一侧（左）猛顶一下再缓回原位。只动位置，不重播攻击动画，连斩时身体不会抽。</summary>
    private static Tween? Nudge(Node2D? visuals, Vector2 home, Tween? previous)
    {
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
            return null;

        if (previous != null && GodotObject.IsInstanceValid(previous))
            previous.Kill();

        visuals.Position = home;
        var tween = visuals.CreateTween();
        tween.SetIgnoreTimeScale(true);
        tween.TweenProperty(visuals, "position", home + new Vector2(-NudgePx, 0f), NudgeOutSeconds)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(visuals, "position", home, NudgeBackSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
        return tween;
    }
}
