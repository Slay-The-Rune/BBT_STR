using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 同场存活红宝石劫掠者数量，以及弹幕密度。
/// 设计稿公式写成 <c>1/(0.6+0.2n)</c>，但举例是单只 1.0、两只约 0.71、三只约 0.56，
/// 与 <c>1/(0.6+0.4n)</c> 一致。按举例实现；改 <see cref="DensityPerAlive"/> 即可回到字面公式。
/// </summary>
internal static class DanmakuRubyRaiderCount
{
    internal const float DensityOffset = 0.6f;

    /// <summary>字面稿为 0.2；0.4 才对得上「单只 1.0 / 两只约 0.71 / 三只约 0.56」。</summary>
    internal const float DensityPerAlive = 0.4f;

    /// <summary>左侧来袭同时存在的上限。只允许 <c>d≥1</c> 的 pattern 申请。</summary>
    internal const int MaxLeftThreats = 2;

    private static int _leftThreats;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static bool IsRubyRaider(MonsterModel? monster) =>
        monster is AxeRubyRaider
            or AssassinRubyRaider
            or BruteRubyRaider
            or CrossbowRubyRaider
            or TrackerRubyRaider;

    /// <summary>同场存活劫掠者数。无人时按 1，避免密度除出异常值。</summary>
    internal static int CountAlive()
    {
        var state = CombatManager.Instance?.DebugOnlyGetState();
        if (state == null)
            return 1;

        var count = 0;
        foreach (var enemy in state.Enemies)
        {
            if (enemy.IsAlive && IsRubyRaider(enemy.Monster))
                count++;
        }

        return count < 1 ? 1 : count;
    }

    internal static float DensityFor(int alive)
    {
        if (alive < 1)
            alive = 1;

        return 1f / (DensityOffset + DensityPerAlive * alive);
    }

    internal static float CurrentDensity() => DensityFor(CountAlive());

    /// <summary>拥挤时拉长间隔（密度 1 不变，0.56 约 1.79 倍）。</summary>
    internal static float ScaleInterval(float baseSeconds, float density)
    {
        if (density <= 0.05f)
            return baseSeconds;

        return baseSeconds / density;
    }

    /// <summary>拥挤时减少附加物数量，但不低于 <paramref name="min"/>。</summary>
    internal static int ScaleCount(int baseCount, float density, int min)
    {
        var scaled = (int)MathF.Round(baseCount * density);
        if (scaled < min)
            scaled = min;
        if (scaled < 1)
            scaled = 1;
        return scaled;
    }

    internal static bool TryAcquireLeftThreat()
    {
        if (_leftThreats >= MaxLeftThreats)
            return false;

        _leftThreats++;
        return true;
    }

    internal static void ReleaseLeftThreat()
    {
        if (_leftThreats > 0)
            _leftThreats--;
    }

    internal static int ActiveLeftThreats => _leftThreats;

    private static void OnCombatEnded(CombatRoom _) => _leftThreats = 0;
}
