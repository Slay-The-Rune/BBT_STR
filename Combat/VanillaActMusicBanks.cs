using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Audio;

namespace BBT_STR.Combat;

/// <summary>
/// 原版章节音乐 bank。走廊曲只随机加载 a1/a2 之一；BOSS 事件常在另一份 bank 里。
/// RitsuLib 用 GUID 播走廊曲时也不会补加载 BOSS 所需的 bank。
/// </summary>
internal static class VanillaActMusicBanks
{
    private static readonly string[] AllActMusicBanks =
    [
        "res://banks/desktop/act1_a1.bank",
        "res://banks/desktop/act1_a2.bank",
        "res://banks/desktop/act1_b1.bank",
        "res://banks/desktop/act2_a1.bank",
        "res://banks/desktop/act2_a2.bank",
        "res://banks/desktop/act3_a1.bank",
        "res://banks/desktop/act3_a2.bank",
    ];

    private static readonly HashSet<string> Loaded = new(StringComparer.Ordinal);

    internal static void EnsureCurrentActBanks()
    {
        var paths = RunManager.Instance?.DebugOnlyGetState()?.Act?.MusicBankPaths;
        if (paths is { Length: > 0 })
            Load(paths);
    }

    internal static bool EnsureEventReady(string eventPath)
    {
        EnsureCurrentActBanks();
        Load(AllActMusicBanks);
        FmodStudioServer.TryWaitForAllLoads();
        return EventReady(eventPath);
    }

    internal static bool EventReady(string eventPath) =>
        !string.IsNullOrWhiteSpace(eventPath)
        && FmodStudioServer.TryCheckEventPath(eventPath) == true;

    private static void Load(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !Loaded.Add(path))
                continue;

            if (FmodStudioServer.TryLoadBank(path, FmodStudioLoadBankMode.Normal))
                continue;

            Loaded.Remove(path);
            MainFile.Logger.Warn($"BBT_STR: failed to load music bank {path}");
        }
    }
}
