using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 橙魂练习。空黑框、不发子弹、不放障碍，强制橙魂，大约 120 秒。
/// 滚屏在 <see cref="DanmakuOrangeSoulGameplay"/> 里，用来感受蓄力和冲刺。
/// </summary>
internal static class DanmakuOrangeSoulTestPattern
{
    internal const int PatternId = 1010;

    private const float DurationSeconds = 120f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        try
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            await DanmakuFrameWait.WaitSecondsAsync(DurationSeconds);
        }
        finally
        {
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}
