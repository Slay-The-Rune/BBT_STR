using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=3 difficulty=0</c>：鬼祟珊瑚群践踏上沿（待实现）。
/// </summary>
internal static class DanmakuColonStompPattern
{
    internal static Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = enemy;
        _ = damagePerBullet;
        return Task.CompletedTask;
    }
}
