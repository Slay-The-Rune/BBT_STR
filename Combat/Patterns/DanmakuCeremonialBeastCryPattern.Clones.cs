using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// id=62 difficulty 1. Difficulty 0 stays in the other half of this class.
/// The hex ring and the separate clone charge machine are gone. This difficulty
/// runs id=61's phantom runner and asks it for five extra copies.
/// </summary>
internal static partial class DanmakuCeremonialBeastCryPattern
{
    internal static Task RunDifficulty1Async(MonsterModel enemy, int damagePerBullet) =>
        DanmakuCeremonialBeastPlowPattern.RunCryCloneFieldAsync(
            enemy,
            damagePerBullet > 0 ? damagePerBullet : StarContactDamage);
}
