using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=48</c> <c>d=0</c> 藤蔓蹒跚者挥击。复用蛮兽爪击的扁框两巡，伤害改为 6（7）。
/// </summary>
internal static class DanmakuVineShamblerSwipePattern
{
    internal const int PatternId = 48;

    internal static Task RunDifficulty0Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuMawlerStrikeOps.RunClawAsync(enemy, damagePerBullet, "SwipePower");
}
