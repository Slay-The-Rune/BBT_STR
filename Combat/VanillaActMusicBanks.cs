using MegaCrit.Sts2.Core.Runs;
using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 原版章节音乐 bank。走廊曲只随机加载 a1/a2 之一；BOSS 事件常在另一份 bank 里。
/// 持有插件返回的 bank 引用，避免曲目被提前卸载。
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

    private static readonly Dictionary<string, GodotObject> Loaded = new(StringComparer.Ordinal);

    private static GodotObject? Server =>
        Engine.HasSingleton("FmodServer") ? Engine.GetSingleton("FmodServer") : null;

    internal static void EnsureCurrentActBanks()
    {
        var paths = RunManager.Instance?.DebugOnlyGetState()?.Act?.MusicBankPaths;
        if (paths is { Length: > 0 } && Server is { } server)
            Load(server, paths);
    }

    internal static bool EnsureEventReady(string eventPath)
    {
        // If the plugin API changes, leave the original music controller in charge.
        if (Server is not { } server || !server.HasMethod("check_event_path"))
            return true;

        EnsureCurrentActBanks();
        if (server.Call("check_event_path", eventPath).AsBool())
            return true;
        Load(server, AllActMusicBanks);
        if (server.HasMethod("wait_for_all_loads"))
            server.Call("wait_for_all_loads");
        return server.Call("check_event_path", eventPath).AsBool();
    }

    private static void Load(GodotObject server, IEnumerable<string> paths)
    {
        if (!server.HasMethod("load_bank"))
            return;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !Godot.FileAccess.FileExists(path)
                || (Loaded.TryGetValue(path, out var loaded) && GodotObject.IsInstanceValid(loaded)))
                continue;

            using var result = server.Call("load_bank", path, 0); // FMOD_STUDIO_LOAD_BANK_NORMAL
            if (result.VariantType == Variant.Type.Object && result.AsGodotObject() is { } bank)
                Loaded[path] = bank;
            else
                MainFile.Logger.Warn($"BBT_STR: failed to load music bank {path}");
        }
    }
}
