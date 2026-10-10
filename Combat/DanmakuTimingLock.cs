using System.Reflection;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕阶段保持实时：SpeedX 会把 <c>Cmd.Wait</c> / 战斗计时乘上约 0.1（默认 10 倍速）。
/// 出牌回合仍享受加速；战斗框打开后把等待还原，避免弹幕被压成无法躲避。
/// </summary>
internal static class DanmakuTimingLock
{
    internal const string SpeedXHarmonyId = "sts2.piyixiajiuhenfen.speedx";

    private static readonly object ResolveGate = new();

    private static bool _lookupDone;

    private static MethodInfo? _getGameplaySpeedMultiplier;

    internal static bool ShouldKeepRealtime() =>
        DanmakuPhase.IsActive
        || DanmakuArenaHost.IsVisible
        || DanmakuDeathPresentationGate.IsBlocking
        || DanmakuDeathHandler.IsAwaitingAllDeathDecision;

    internal static float ToUnscaledDelta(float scaledDelta)
    {
        var scale = (float)Engine.TimeScale;
        if (scale > 0.0001f && Mathf.Abs(scale - 1f) > 0.0001f)
            scaledDelta /= scale;

        return scaledDelta;
    }

    internal static float RestoreExternalWait(float seconds) =>
        (float)RestoreExternalWait((double)seconds);

    internal static double RestoreExternalWait(double seconds)
    {
        if (!ShouldKeepRealtime() || seconds <= 0d)
            return seconds;

        var multiplier = TryGetSpeedXWaitMultiplier();
        if (multiplier <= 0f || multiplier >= 0.999f)
            return seconds;

        return seconds / multiplier;
    }

    private static float TryGetSpeedXWaitMultiplier()
    {
        ResolveSpeedX();
        if (_getGameplaySpeedMultiplier == null)
            return 1f;

        try
        {
            return _getGameplaySpeedMultiplier.Invoke(null, null) is float value && value > 0f
                ? value
                : 1f;
        }
        catch
        {
            return 1f;
        }
    }

    private static void ResolveSpeedX()
    {
        if (_getGameplaySpeedMultiplier != null || _lookupDone)
            return;

        lock (ResolveGate)
        {
            if (_getGameplaySpeedMultiplier != null || _lookupDone)
                return;

            _lookupDone = true;

            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(assembly.GetName().Name, "SpeedX", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var guards = assembly.GetType("SpeedX.Scripts.TurboRuntimeGuards");
                    _getGameplaySpeedMultiplier = guards?.GetMethod(
                        "GetGameplaySpeedMultiplier",
                        BindingFlags.Public | BindingFlags.Static);
                    return;
                }
            }
            catch
            {
                // 未装 SpeedX 时保持 1x。
            }
        }
    }
}
