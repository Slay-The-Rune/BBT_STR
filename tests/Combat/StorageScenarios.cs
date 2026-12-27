using BBT_STR.Combat;
using BBT_STR.Persistence;

internal static class StorageScenarios
{
    private sealed class Files : IStrFiles
    {
        internal readonly Dictionary<string, string> Old = [], Current = [];
        internal bool Fail;
        public string? Read(string name, bool legacy) => (legacy ? Old : Current).GetValueOrDefault(name);
        public void Write(string name, string text)
        {
            if (Fail) throw new IOException("test");
            Current[name] = text;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        const string name = "danmaku_settings.json";
        const string original = """{"MoveUp":["Q"],"Shoot":[],"ExtraKey":42,"MultiplayerSoulOpacity":17}""";
        var files = new Files();
        StrJsonFile<DanmakuSettingsDto> Open() => new(files, name, _ => { }, s => s.Validate());
        files.Old[name] = original;
        var slot = Open();
        check(slot.Value.MoveUp.SequenceEqual(["Q"]) && slot.Value.Shoot.Count == 0
            && slot.Value.MultiplayerSoulOpacity == 10, "import keys, preserve unbound actions, clamp opacity");
        check(slot.Value.RedSoulColor == "FF0000", "legacy settings default to the original red SOUL");
        foreach (var invalid in new[] { null, "", "00000000", "#12345", "Z00000" })
        {
            var badColor = slot.Copy();
            badColor.RedSoulColor = invalid!;
            badColor.Validate();
            check(badColor.RedSoulColor == "FF0000" && badColor.MoveUp.SequenceEqual(["Q"]),
                "invalid color resets only the red SOUL fill");
        }
        check(slot.Value.YellowCharge.Count == 0 && slot.Value.OrangeCharge.Count == 0,
            "legacy unbound Shoot stays unbound for both charges");
        var legacy = new DanmakuSettingsDto { Shoot = ["B", "action:ui_accept"] };
        legacy.Validate();
        legacy.Shoot.Clear();
        legacy.YellowCharge.RemoveAt(0);
        check(legacy.OrangeCharge.SequenceEqual(["B", "action:ui_accept"])
            && legacy.YellowCharge.SequenceEqual(["action:ui_accept"]), "copy legacy fire bindings independently");
        var draft = slot.Copy();
        draft.RedSoulColor = "25ceaf";
        draft.YellowCharge.Add("Y");
        draft.OrangeCharge.Add("O");
        draft.ToggleSouls.Clear();
        var up = ControlBinding.All.Single(c => c.Id == "moveUp");
        up.Edit(draft, -1, "q");
        up.Edit(draft, -1, "Return");
        up.Edit(draft, -1, "Enter");
        check(draft.MoveUp.SequenceEqual(["Q", "Enter"]) && slot.Value.MoveUp.Count == 1,
            "edits are detached and deduplicate aliases");
        up.Edit(draft, 1, "F");
        up.Edit(draft, 0, null);
        files.Fail = true;
        try { slot.Save(draft); throw new Exception("expected storage failure"); }
        catch (IOException) { }
        check(slot.Value.MoveUp.SequenceEqual(["Q"]) && slot.Value.RedSoulColor == "FF0000" && files.Current[name] == original,
            "a failed save does not commit the draft");
        files.Fail = false;
        slot.Save(draft);
        check(Open().Value.MoveUp.SequenceEqual(["F"]) && files.Old[name] == original
            && files.Current[name].Contains("ExtraKey"), "restart preserves edits and unknown fields, leaves old file intact");
        var saved = Open().Value;
        check(saved.RedSoulColor == "25CEAF", "persist custom red SOUL color across restarts");
        check(saved.YellowCharge.SequenceEqual(["Y"]) && saved.OrangeCharge.SequenceEqual(["O"])
            && saved.Shoot.Count == 0 && saved.ToggleSouls.Count == 0, "persist separate charges and removal");
        files.Current[name] = "{";
        check(Open().Value.MoveUp.SequenceEqual(["Q"]) && files.Current[name] == original, "backup recovery");
        files.Current[name] = files.Current[name + ".backup"] = "{";
        var damaged = Open();
        try { damaged.Save(new()); throw new Exception("damaged documents cannot be overwritten"); }
        catch (IOException) { }
        check(files.Current[name] == "{", "bad saves never roll back to a stale legacy copy");
    }
}
