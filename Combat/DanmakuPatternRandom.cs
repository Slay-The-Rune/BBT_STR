using Godot;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

internal static class DanmakuPatternRandom
{
    internal static Random Create(string purpose) =>
        CreateForCast(purpose) ?? Random.Shared;

    internal static void Initialize(RandomNumberGenerator rng, string purpose)
    {
        if (CreateForCast(purpose) is { } seeded)
            rng.Seed = (ulong)seeded.NextInt64();
        else
            rng.Randomize();
    }

    private static Random? CreateForCast(string purpose)
    {
        if (!DanmakuBulletResolveAction.UsesActionQueue)
            return null;

        return DanmakuBulletNetworkState.PatternEmission?.CreateRandom(
            purpose, RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL);
    }
}
