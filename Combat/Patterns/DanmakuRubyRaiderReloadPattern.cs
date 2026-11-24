using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary><c>id=40</c> 装填。两档都没有弹幕，把弹场空出来。</summary>
internal static class DanmakuRubyRaiderReloadPattern
{
    internal const int PatternId = 40;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet);

    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        RunAsync(enemy, damagePerBullet);

    private static Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = enemy;
        _ = damagePerBullet;
        return Task.CompletedTask;
    }
}
