using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib;
using STS2RitsuLib.Utils;

namespace BBT_STR.Achievements;

internal static class StrAchievementLoc
{
    internal const string Stem = "str_achievements";

    private static bool _localeHooked;

    internal static I18N? Source { get; set; }

    internal static bool IsZhs =>
        string.Equals(LocManager.Instance?.Language, "zhs", StringComparison.OrdinalIgnoreCase);

    internal static void Register(I18N i18N)
    {
        Source = i18N;
        i18N.Changed += TryMergeIntoVanillaAchievements;
        TryMergeIntoVanillaAchievements();
        EnsureLocaleHooked();
    }

    internal static void EnsureLocaleHooked()
    {
        if (_localeHooked || LocManager.Instance == null)
            return;

        try
        {
            LocString.SubscribeToLocaleChange(TryMergeIntoVanillaAchievements);
            _localeHooked = true;
            TryMergeIntoVanillaAchievements();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR achievements: locale hook skipped ({ex.Message})");
        }
    }

    internal static string Text(string key)
    {
        EnsureLocaleHooked();
        if (TryResolve(key, out var text))
            return text;

        return Fallback(key);
    }

    internal static string Format(string key, params (string Name, string Value)[] vars)
    {
        var text = Text(key);
        foreach (var (name, value) in vars)
            text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);

        return text;
    }

    internal static string Title(StrAchievementDef def, bool unlocked)
    {
        if (!unlocked && def.Hidden)
            return Text("LOCKED.title");

        return Text(def.LocKey + ".title");
    }

    internal static string Description(StrAchievementDef def, bool unlocked)
    {
        if (!unlocked && def.Hidden)
            return Text("LOCKED.secretDescription");

        return Text(def.LocKey + ".description");
    }

    private static bool TryResolve(string key, out string text)
    {
        if (TryI18N(key, out text))
            return true;

        foreach (var table in EnumerateTables())
        {
            try
            {
                var locTable = LocManager.Instance?.GetTable(table);
                if (locTable?.HasEntry(key) != true)
                    continue;
                var raw = locTable.GetRawText(key);
                if (!string.IsNullOrWhiteSpace(raw) && !string.Equals(raw, key, StringComparison.Ordinal))
                {
                    text = raw;
                    return true;
                }
            }
            catch
            {
                // next table
            }
        }

        text = "";
        return false;
    }

    private static bool TryI18N(string key, out string text)
    {
        text = "";
        var i18N = Source;
        if (i18N == null)
            return false;

        if (i18N.TryGet(key, out var value) && IsUsable(key, value))
        {
            text = value;
            return true;
        }

        var prefixed = Stem + "." + key;
        if (i18N.TryGet(prefixed, out value) && IsUsable(key, value))
        {
            text = value;
            return true;
        }

        return false;
    }

    private static IEnumerable<string> EnumerateTables()
    {
        yield return RitsuLibFramework.GetI18NLocTableId(MainFile.ModId, Stem);
        yield return "achievements";
        yield return Stem;
    }

    private static bool IsUsable(string key, string? value) =>
        !string.IsNullOrWhiteSpace(value) && !string.Equals(value, key, StringComparison.Ordinal);

    private static void TryMergeIntoVanillaAchievements()
    {
        try
        {
            var table = LocManager.Instance?.GetTable("achievements");
            if (table == null)
                return;

            var merged = new Dictionary<string, string>();
            foreach (var key in AllKeys())
                merged[key] = TryI18N(key, out var text) ? text : Fallback(key);

            table.MergeWith(merged);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"BBT_STR achievements: loc merge skipped ({ex.Message})");
        }
    }

    private static IEnumerable<string> AllKeys()
    {
        yield return "MENU.gallery";
        yield return "GALLERY.title";
        yield return "GALLERY.back";
        yield return "GALLERY.progressAll";
        yield return "GALLERY.progress";
        yield return "UNLOCK_DATE.text";
        yield return "TOAST.unlocked";
        yield return "LOCKED.title";
        yield return "LOCKED.secretDescription";
        foreach (var def in StrAchievementCatalog.All)
        {
            yield return def.LocKey + ".title";
            yield return def.LocKey + ".description";
        }
    }

    private static string Fallback(string key)
    {
        if (Entries.TryGetValue(key, out var pair))
            return IsZhs ? pair.Zhs : pair.Eng;

        return key;
    }

    private static readonly Dictionary<string, (string Eng, string Zhs)> Entries = new()
    {
        ["MENU.gallery"] = ("Gallery", "陈列"),
        ["GALLERY.title"] = ("Gallery", "陈列"),
        ["GALLERY.back"] = ("Back", "返回"),
        ["GALLERY.progressAll"] = ("You've unlocked all achievements! {Unlocked}/{Total}", "您已解锁所有成就！{Unlocked}/{Total}"),
        ["GALLERY.progress"] = ("Achievements unlocked {Unlocked}/{Total}", "已解锁成就 {Unlocked}/{Total}"),
        ["UNLOCK_DATE.text"] = ("Unlocked: {Date} UTC", "解锁时间：{Date} UTC"),
        ["TOAST.unlocked"] = ("Achievement Unlocked", "成就已解锁"),
        ["LOCKED.title"] = ("Locked", "锁定"),
        ["LOCKED.secretDescription"] = (
            "The details for this Achievement are a secret...",
            "这是一个秘密……"),
        ["FAINT_COURAGE.title"] = ("Faint Courage", "轻语"),
        ["FAINT_COURAGE.description"] = ("Die for the first time.", "第一次死亡。"),
        ["DARKNESS_FALLS.title"] = ("Darkness Falls", "黑暗降临"),
        ["DARKNESS_FALLS.description"] = ("Give up after your first death.", "第一次死亡后放弃。"),
        ["RUDE_BUSTER.title"] = ("Rude Buster", "粗暴碎击"),
        ["RUDE_BUSTER.description"] = ("Defeat an enemy for the first time.", "第一次击败敌人。"),
        ["COUGH.title"] = ("Cough", "咳嗽"),
        ["COUGH.description"] = ("Finish a combat without touching a single bullet.", "一场战斗中不碰撞任何弹幕。"),
        ["WITH_YOUR_POWERS_COMBINED.title"] = ("With Your Powers Combined", "相映生辉！"),
        ["WITH_YOUR_POWERS_COMBINED.description"] = ("Pilot every SOUL color.", "操作过所有颜色的灵魂。"),
        ["UNDYING.title"] = ("Undying", "Undying"),
        ["UNDYING.description"] = (
            "Defeat an Elite or Boss while at 1 HP.",
            "击杀精英或 BOSS 时只剩 1 滴血。"),
        ["VIOLENT_TACTICS.title"] = ("VioleNt Tactics", "大棒策略"),
        ["VIOLENT_TACTICS.description"] = ("Defeat a Boss for the first time.", "第一次击败 BOSS。"),
        ["BUT_IT_REFUSED.title"] = ("But It Refused", "但是它拒绝了"),
        ["BUT_IT_REFUSED.description"] = ("Retry after your first death.", "第一次死亡后重试。"),
        ["HYPERDEATH.title"] = ("HyperDeath", "HyperDeath"),
        ["HYPERDEATH.description"] = ("Clear Act 1 without touching a bullet.", "无伤通关第一层。"),
        ["ULTRADEATH.title"] = ("UltraDeath", "UltraDeath"),
        ["ULTRADEATH.description"] = ("Clear Act 2 without touching a bullet.", "无伤通关第二层。"),
        ["WOW.title"] = ("WoW", "WoW"),
        ["WOW.description"] = ("Clear Act 3 without touching a bullet.", "无伤通关第三层。"),
        ["THANKS_FOR_PLAYING.title"] = ("Thanks For Playing!", "感谢你的游玩！"),
        ["THANKS_FOR_PLAYING.description"] = (
            "Clear a whole run without touching a bullet.",
            "无伤通关整局游戏。"),
        ["DONT_FORGET.title"] = ("Don't Forget", "别忘记"),
        ["DONT_FORGET.description"] = ("Find the egg room and take the egg.", "找到蛋房并获得蛋。"),
        ["UNTIL_NEXT_TIME.title"] = ("Until Next Time", "下次再见"),
        ["UNTIL_NEXT_TIME.description"] = ("Win a run.", "通关一局游戏。"),
        ["A_TRUE_TACTICIAN.title"] = ("A True Tactician", "真正的战术家"),
        ["A_TRUE_TACTICIAN.description"] = (
            "Give your SOUL at least 2.5 seconds of invulnerability.",
            "让灵魂拥有 2.5 秒以上的无敌帧。"),
        ["TENSION_MAX.title"] = ("TensionMax", "紧迫满点"),
        ["TENSION_MAX.description"] = ("Reach 100 TP.", "获得 100 点 TP。"),
    };
}
