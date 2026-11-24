using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// <c>id=3 difficulty=0</c> 空占位，不是践踏实现。
/// 鬼祟珊瑚首次 Zoom 解析到这里并立刻结束，避免未注册抛错。没有子弹。
/// <c>DanmakuColonShatterPattern</c> 没有源文件，这里不转发到它。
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
