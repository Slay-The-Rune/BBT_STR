using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=1010 difficulty=0</c>：空黑框，不生成子弹。用来练橙魂上下移动和蓄力冲刺。
/// 进入时由 <see cref="DanmakuSoulColorOverride"/> 强制橙魂；阶段结束按其它换魂测试一样清掉本次覆盖。
/// </summary>
internal static class DanmakuOrangeSoulTestPattern
{
    internal const int PatternId = 1010;

    /// <summary>练习时长（秒）。到点结束敌人回合，灵魂颜色按阶段结束规则还原。</summary>
    internal const float PracticeSeconds = 120f;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        _ = enemy;
        _ = damagePerBullet;

        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var elapsed = 0f;
        while (elapsed < PracticeSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (DanmakuArenaHost.Arena != arena || !GodotObject.IsInstanceValid(arena.Node))
                return;

            elapsed += await DanmakuFrameWait.NextDeltaAsync();
        }
    }
}
