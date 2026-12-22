using System.Text;
using Godot;
using FileAccess = Godot.FileAccess;

namespace BBT_STR.Combat;

internal sealed partial class StrControlsPanel
{
    private Panel? _transfer;
    private Label _transferStatus = null!;
    private int _shareMode, _shareMacro;

    private static string ShareText(string key) => Text("share." + key);

    private Panel TransferPage()
    {
        _panel.Hide();
        _transfer?.Hide();
        _transfer?.QueueFree();
        _transfer = StrControlsTheme.WindowPanel();
        _transfer.Name = "ControlShare";
        _shade.AddChild(_transfer);
        StrControlsTheme.FitWindow(_transfer);
        _transferStatus = Caption("", 54, 836, 1120, 80, 26, wrap: true, parent: _transfer);
        return _transfer;
    }

    private void CloseTransfer()
    {
        _transfer?.Hide();
        _transfer?.QueueFree();
        _transfer = null;
        _panel.Show();
        _panel.GetNode<Button>("ShareControls").GrabFocus();
    }

    private void Notice(string key, bool error = false)
    {
        _transferStatus.Text = ShareText(key);
        _transferStatus.AddThemeColorOverride("font_color", new Color(error ? "ff9587" : "fff86a"));
    }

    private void OpenTransfer()
    {
        var page = TransferPage();
        var saved = DanmakuSettingsRegistration.ReadLayouts();
        var modes = Enum.GetValues<TouchMode>();
        var layouts = modes.Select(m => TouchScheme.Load(saved, m)).ToList();
        var current = layouts[_shareMode];
        var macros = current.Buttons.Where(b => b.Macro).ToArray();
        _shareMacro = Math.Clamp(_shareMacro, 0, Math.Max(0, macros.Length - 1));

        Button Option(string id, string label, int x, int y, int width, Action action) =>
            ActionButton(id, label, x, y, width, action, 84, 30, page);
        void Heading(string key, int x, int y) => Caption(ShareText(key), x, y, 720, 62, 36, parent: page);
        StrControlsTheme.Line(page, 818, 104, 3, 692);
        Heading("import", 54, 96);
        Option("ImportFile", ShareText("open"), 54, 176, 350, () => Exchange(() => PickFile())).GrabFocus();
        Option("ImportClipboard", ShareText("paste"), 424, 176, 350, () => Exchange(() =>
        {
            if (!DisplayServer.HasFeature(DisplayServer.Feature.Clipboard)) throw new NotSupportedException();
            ShowDocument(ControlShare.Parse(DisplayServer.ClipboardGet()), import: true);
        }));

        Heading("presets", 54, 306);
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            Option("Preset" + i, ShareText("preset" + i), 54 + i % 2 * 370, 386 + i / 2 * 104, 350,
                () => LoadPreset(index));
        }
        Option("AllPresets", ShareText("allPresets"), 54, 594, 720, () => LoadPreset(null));
        Caption(ShareText("ground"), 54, 692, 720, 110, 26, wrap: true, parent: page);

        Heading("export", 866, 96);
        Option("ExportKeys", Text("bindings"), 866, 176, 350, () => ShowDocument(ControlShare.Keys(_draft)));
        Option("ExportLayouts", ShareText("layouts"), 1236, 176, 350, () => ShowDocument(ControlShare.Pads(layouts)));

        void Selector(string id, string name, int y, Action<int> change, bool enabled)
        {
            Option(id + "Prev", "‹", 866, y, 92, () => change(-1)).Disabled = !enabled;
            Caption(name, 970, y, 512, 84, 34, parent: page).HorizontalAlignment = HorizontalAlignment.Center;
            Option(id + "Next", "›", 1494, y, 92, () => change(1)).Disabled = !enabled;
        }
        Selector("ShareSoul", Text("pad." + current.Mode), 306, delta =>
        {
            _shareMode = (_shareMode + delta + modes.Length) % modes.Length;
            _shareMacro = 0;
            OpenTransfer();
        }, true);
        Option("ExportLayout", ShareText("layout"), 866, 410, 350, () => ShowDocument(ControlShare.Pads([current])));
        Option("ExportMacros", ShareText("macros"), 1236, 410, 350,
            () => ShowDocument(ControlShare.Combos(current.Mode, macros))).Disabled = macros.Length == 0;

        Selector("ShareMacro", macros.Length > 0 ? macros[_shareMacro].Name : ShareText("empty"), 554, delta =>
        {
            _shareMacro = (_shareMacro + delta + macros.Length) % macros.Length;
            OpenTransfer();
        }, macros.Length > 1);
        Option("ExportMacro", ShareText("single"), 866, 658, 720,
            () => ShowDocument(ControlShare.Combos(current.Mode, [macros[_shareMacro]]))).Disabled = macros.Length == 0;
        ActionButton("CloseShare", Text("pad.cancel"), 1240, 844, 346, CloseTransfer, parent: page);
        Notice("hint");
    }

    private void LoadPreset(int? index) => Exchange(() =>
    {
        var presets = ControlShare.BluePresets().Macros!;
        var localized = presets.Select((macro, i) => macro with { Name = ShareText("preset" + i) }).ToList();
        ShowDocument(new ControlShare
        {
            Mode = TouchMode.Blue, Macros = index is int i ? [localized[i]] : localized,
        }, import: true);
    });

    private void ShowDocument(ControlShare data, bool import = false)
    {
        var page = TransferPage();
        var title = data.Bindings != null ? Text("bindings") :
            data.Layouts != null ? Text("touch") : Text("pad." + data.Mode) + "  ·  " + Text("pad.macro");
        Caption(ShareText(import ? "import" : "export") + "   /   " + title, 86, 108, 1468, 72, 42, parent: page);
        StrControlsTheme.Line(page, 86, 204, 1468, 3);
        string summary;
        if (data.Bindings != null)
            summary = string.Join("   ·   ", data.Bindings.Keys.Select(Text));
        else if (data.Layouts != null)
            summary = string.Join("   ·   ", data.Layouts.Select(l => Text("pad." + l.Mode)));
        else
        {
            var macros = data.Macros!;
            summary = string.Join("   ·   ", macros.Select(m => m.Name));
            if (macros.Count == 1)
                summary += "\n\n" + string.Join("  ›  ", macros[0].Steps.Select(s =>
                    $"{TouchPadView.Label(s.Action)} ({s.DelayMs}/{s.HoldMs})"));
        }
        Caption(summary, 86, 225, 1468, 276, 32, wrap: true, parent: page);
        var hint = data.Bindings != null ? "replaceKeys" : data.Layouts != null ? "replaceLayouts" : "append";
        Caption(ShareText(import ? hint : "output"), 86, 512, 1468, 112, 30, wrap: true, parent: page);
        if (import)
        {
            var preview = ActionButton("PreviewShare", ShareText("preview"), 86, 666, 700,
                () => Exchange(() => Preview(data)), 96, 32, page);
            preview.GrabFocus();
        }
        else
        {
            ActionButton("SaveShare", ShareText("file"), 86, 666, 700,
                () => Exchange(() => PickFile(data)), 96, 32, page).GrabFocus();
            ActionButton("CopyShare", ShareText("copy"), 854, 666, 700, () => Exchange(() =>
            {
                if (!DisplayServer.HasFeature(DisplayServer.Feature.Clipboard)) throw new NotSupportedException();
                DisplayServer.ClipboardSet(data.Encode());
                Notice("copied");
            }), 96, 32, page);
        }
        ActionButton("BackShare", ShareText("back"), 1240, 844, 346, OpenTransfer, parent: page);
        if (data.Macros?.Count == 1) Notice("timing");
    }

    private void Preview(ControlShare data)
    {
        if (data.Bindings != null)
        {
            foreach (var row in ControlBinding.All)
            {
                if (!data.Bindings.TryGetValue(row.Id, out var keys)) continue;
                var target = row.Keys(_draft);
                target.Clear();
                target.AddRange(keys);
                RefreshKeys(row);
            }
            CloseTransfer();
            _status.Text = Text("pad.importPreview");
            _status.AddThemeColorOverride("font_color", new Color("fff86a"));
            return;
        }
        if (!data.TryPreview(TouchPadView.SafeArea(_viewport), out var draft, out var first))
        {
            Notice("full", error: true);
            return;
        }
        CloseTransfer();
        _ = new DanmakuTouchEditor(_layout, draft, first);
    }

    private void Exchange(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Control share failed: {ex.GetType().Name}");
            if (_transfer != null) Notice(ex is InvalidDataException or System.Text.Json.JsonException
                ? "invalid" : "failed", error: true);
        }
    }

    private void PickFile(ControlShare? data = null)
    {
        var owner = _transfer;
        if (!DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile))
        {
            Notice("failed", error: true);
            return;
        }
        var json = data?.Encode();
        var save = data != null;
        var name = data?.Bindings != null ? "Keys" : data?.Layouts is { Count: 1 } layouts
            ? layouts[0].Mode + "-Layout" : data?.Macros != null ? data.Mode + "-Macros" : "Layouts";
        if (data?.Macros is { Count: 1 } macros)
            name += "-" + string.Concat(macros[0].Name.Where(char.IsLetterOrDigit));
        var callback = Callable.From<bool, string[], int>((accepted, paths, _) =>
        {
            // Native dialogs can return after the settings panel has already closed.
            if (!accepted || _closed || !ReferenceEquals(_transfer, owner) || paths.Length == 0) return;
            Exchange(() =>
            {
                // Android document providers may return a content URI instead of a filesystem path.
                using var file = FileAccess.Open(paths[0], save ? FileAccess.ModeFlags.Write : FileAccess.ModeFlags.Read)
                    ?? throw new IOException();
                if (json != null)
                {
                    if (!file.StoreBuffer(Encoding.UTF8.GetBytes(json))) throw new IOException();
                    file.Flush();
                    if (file.GetError() != Error.Ok) throw new IOException();
                    Notice("saved");
                }
                else
                {
                    var bytes = file.GetBuffer(ControlShare.MaxBytes + 1);
                    if (bytes.Length > ControlShare.MaxBytes) throw new InvalidDataException();
                    ShowDocument(ControlShare.Parse(new UTF8Encoding(false, true).GetString(bytes)), import: true);
                }
            });
        });
        var result = DisplayServer.FileDialogShow(ShareText(save ? "file" : "open"),
            OS.GetSystemDir(OS.SystemDir.Downloads), save ? $"BBT_STR-{name}-{DateTime.Now:yyyyMMdd-HHmmss}.json" : "",
            false, save ? DisplayServer.FileDialogMode.SaveFile : DisplayServer.FileDialogMode.OpenFile,
            save ? new[] { "*.json;JSON;application/json" } :
                new[] { "*.json,*.strmacro;JSON;application/json,application/octet-stream,text/plain" }, callback);
        if (result != Error.Ok) Notice("failed", error: true);
    }
}
