using Godot;
using MegaCrit.Sts2.Core.Context;

namespace BBT_STR.Combat;

/// <summary>
/// 每玩家独立 TP（Tension Points）。对内 0～250，对外显示 0～100% 整数（wiki 定案）。
/// </summary>
internal static class DanmakuTensionPoints
{
    internal const float MaxInternal = 250f;

    internal const float InternalPerPercent = 2.5f;

    private static readonly Dictionary<ulong, float> _internalByPlayer = [];
    private static readonly HashSet<ulong> _mindRot = [];

    internal const int MindRotLimit = 85;
    internal static int Capacity(ulong? id) => id is ulong player && _mindRot.Contains(player) ? MindRotLimit : 100;
    internal static float LimitFraction => Capacity(LocalNetId) / 100f;

    // Keep percentages in ordinary TP units, including costs and hover previews.
    // Replayed choices must not cut the owner's capacity twice.
    internal static bool ApplyMindRot(ulong netId)
    {
        if (!_mindRot.Add(netId)) return false;
        if (_internalByPlayer.TryGetValue(netId, out var value))
            _internalByPlayer[netId] = Math.Min(value, MindRotLimit * InternalPerPercent);
        if (netId == LocalNetId) Changed?.Invoke();
        return true;
    }

    internal static event Action? Changed;

    private static ulong? LocalNetId => LocalContext.NetId;

    internal static float Internal => GetInternal(LocalNetId);

    internal static int DisplayPercent => GetDisplayPercent(LocalNetId);

    internal static float FillFraction => GetFillFraction(LocalNetId);

    internal static bool IsFull => GetInternal(LocalNetId) >= Capacity(LocalNetId) * InternalPerPercent - 0.001f;

    internal static float GetInternal(ulong? playerNetId)
    {
        if (playerNetId is not ulong netId)
            return 0f;

        return _internalByPlayer.GetValueOrDefault(netId);
    }

    internal static int GetDisplayPercent(ulong? playerNetId) =>
        Mathf.Clamp(Mathf.FloorToInt(GetInternal(playerNetId) / InternalPerPercent + 0.0001f), 0, 100);

    internal static float GetFillFraction(ulong? playerNetId) =>
        Mathf.Clamp(GetInternal(playerNetId) / MaxInternal, 0f, 1f);

    internal static void Reset()
    {
        if (_internalByPlayer.Count == 0 && _mindRot.Count == 0)
            return;

        _internalByPlayer.Clear();
        _mindRot.Clear();
        Changed?.Invoke();
    }

    internal static float AddPercent(float percent, ulong? playerNetId = null) =>
        AddInternal(percent * InternalPerPercent, playerNetId);

    internal static float RemovePercent(float percent, ulong? playerNetId = null) =>
        AddInternal(-percent * InternalPerPercent, playerNetId);

    internal static float AddInternal(float delta, ulong? playerNetId = null)
    {
        playerNetId ??= LocalNetId;
        if (playerNetId is not ulong netId || delta == 0f)
            return 0f;

        var before = _internalByPlayer.GetValueOrDefault(netId);
        var after = Mathf.Clamp(before + delta, 0f, Capacity(netId) * InternalPerPercent);
        if (Mathf.IsEqualApprox(before, after))
            return 0f;

        _internalByPlayer[netId] = after;

        if (netId == LocalNetId)
        {
            Changed?.Invoke();
            BBT_STR.Achievements.StrAchievementService.NoteTpPercent(GetDisplayPercent(netId));
        }

        return after - before;
    }
}
