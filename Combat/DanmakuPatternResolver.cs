using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕 pattern 解析：<c>effective = min(强化次数, maxDifficulty)</c> → <c>Resolve(id, effective)</c>。
/// </summary>
internal static class DanmakuPatternResolver
{
    /// <summary>按绑定 <paramref name="patternId"/> 与当前强化次数解析并执行 pattern。</summary>
    internal static Task RunBoundAsync(MonsterModel monster, int patternId, int damagePerBullet)
    {
        var effective = ComputeEffectiveDifficulty(patternId, DanmakuStrengthenCounter.Count);
        var runner = ResolveRunner(patternId, effective);
        return runner(monster, damagePerBullet);
    }

    /// <summary>
    /// 伤害 Move 解析：优先消费 <c>dm</c> 覆盖（不钳制），否则走绑定表 + 强化钳制。
    /// </summary>
    internal static Task RunForMoveAsync(MonsterModel monster, int boundPatternId, int damagePerBullet)
    {
        if (DanmakuDebugOverride.TryTakeConsumed(out var overrideId, out var overrideDifficulty))
        {
            var runner = ResolveRunner(overrideId, overrideDifficulty);
            return runner(monster, damagePerBullet);
        }

        return RunBoundAsync(monster, boundPatternId, damagePerBullet);
    }

    /// <summary>
    /// 有效 difficulty：<c>min(强化次数, 已注册上限)</c>；该档未注册则向下落到最近已注册档。
    /// 这样 <c>id=59</c> 在只登记了 <c>d=0</c> 时，强化后仍能播长枪而不是抛错。
    /// </summary>
    internal static int ComputeEffectiveDifficulty(int patternId, int strengthenCount)
    {
        if (strengthenCount < 0)
            throw new ArgumentOutOfRangeException(nameof(strengthenCount), strengthenCount, "Strengthen count must be non-negative.");

        var maxDifficulty = DanmakuPatternRegistry.GetMaxDifficulty(patternId);
        if (maxDifficulty < 0)
            throw CreateUnregisteredIdException(patternId);

        var requested = Math.Min(strengthenCount, maxDifficulty);
        for (var d = requested; d >= 0; d--)
        {
            if (DanmakuPatternRegistry.TryGetRunner(patternId, d, out _))
                return d;
        }

        throw CreateUnregisteredDifficultyException(patternId, requested);
    }

    /// <summary>解析已注册的 <c>(id, difficulty)</c> runner；未注册档抛错。</summary>
    internal static DanmakuPatternRunner ResolveRunner(int patternId, int difficulty)
    {
        if (difficulty < 0)
            throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Pattern difficulty must be non-negative.");

        if (!DanmakuPatternRegistry.IsIdRegistered(patternId))
            throw CreateUnregisteredIdException(patternId);

        if (!DanmakuPatternRegistry.TryGetRunner(patternId, difficulty, out var runner))
            throw CreateUnregisteredDifficultyException(patternId, difficulty);

        return DanmakuBulletResolveAction.UsesActionQueue
            ? (monster, damage) => DanmakuBulletNetworkState.RunPatternAsync(monster, patternId, difficulty, damage, runner)
            : runner;
    }

    private static InvalidOperationException CreateUnregisteredIdException(int patternId)
    {
        var message = $"Danmaku pattern id {patternId} is not registered.";
        MainFile.Logger.Error(message);
        return new InvalidOperationException(message);
    }

    private static InvalidOperationException CreateUnregisteredDifficultyException(int patternId, int difficulty)
    {
        var max = DanmakuPatternRegistry.GetMaxDifficulty(patternId);
        var message =
            $"Danmaku pattern ({patternId}, {difficulty}) is not registered (maxDifficulty for id {patternId} is {max}).";
        MainFile.Logger.Error(message);
        return new InvalidOperationException(message);
    }
}
