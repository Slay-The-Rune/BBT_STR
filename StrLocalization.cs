using System.Text.Json;
using MegaCrit.Sts2.Core.Localization;

namespace BBT_STR;

/// <summary>原版合并 PCK 的标准表。模组专用界面与成就使用独立的嵌入表，避免覆盖原版同名键。</summary>
internal static class StrLocalization
{
    private static readonly string[] GameTables =
    [
        "cards", "card_keywords", "powers", "afflictions", "intents", "monsters",
        "encounters", "events", "relics", "ancients", "enchantments",
    ];

    private static readonly Dictionary<(string Table, string Language), Dictionary<string, string>> Tables = [];
    private static LocManager? _manager;

    internal static void Register()
    {
        var manager = LocManager.Instance;
        if (manager == null || ReferenceEquals(manager, _manager))
            return;

        _manager?.UnsubscribeToLocaleChange(FillMissingEntries);
        _manager = manager;
        manager.SubscribeToLocaleChange(FillMissingEntries);
        FillMissingEntries();
    }

    internal static string Ui(string key, string fallback) => Get("str_ui", key, fallback);

    internal static string Get(string table, string key, string fallback) =>
        Lookup(table, key, LocManager.Instance?.Language ?? "eng", fallback);

    internal static string Lookup(string table, string key, string language, string fallback)
    {
        // Empty descriptions are intentional. Only absent entries fall back to English.
        if (Load(table, language).TryGetValue(key, out var text))
            return text;
        return Load(table, "eng").GetValueOrDefault(key, fallback);
    }

    private static Dictionary<string, string> Load(string table, string language)
    {
        var id = (table, language);
        if (Tables.TryGetValue(id, out var entries))
            return entries;

        try
        {
            using var stream = typeof(StrLocalization).Assembly.GetManifestResourceStream(
                $"BBT_STR/localization/{table}.{language}.json");
            if (stream != null)
                return Tables[id] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            MainFile.Logger.Warn($"Could not read {table}.{language}: {ex.Message}");
        }
        return Tables[id] = [];
    }

    private static void FillMissingEntries()
    {
        if (_manager == null)
            return;
        foreach (var name in GameTables)
        {
            try
            {
                var target = _manager.GetTable(name);
                var missing = new Dictionary<string, string>();
                foreach (var (key, value) in Load(name, _manager.Language))
                    if (!target.IsLocalKey(key))
                        missing[key] = value;
                foreach (var (key, value) in Load(name, "eng"))
                    if (!target.HasEntry(key))
                        missing.TryAdd(key, value);
                if (missing.Count > 0)
                    target.MergeWith(missing);
            }
            catch (LocException ex)
            {
                MainFile.Logger.Warn($"Missing game table {name}: {ex.Message}");
            }
        }
    }
}
