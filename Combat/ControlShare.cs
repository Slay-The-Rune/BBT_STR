using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace BBT_STR.Combat;

/// <summary>Portable controls only. Never deserialize an external document into the live settings.</summary>
internal sealed class ControlShare
{
    internal const int MaxBytes = 256 * 1024;
    private const string Version = "BBT_STR.controls/1";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 12,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    internal sealed record Layout(TouchMode Mode, TouchButton Stick, List<TouchButton> Buttons);
    internal sealed record Macro(string Name, List<TouchStep> Steps);

    [JsonRequired] public string Format { get; init; } = Version;
    public Dictionary<string, List<string>>? Bindings { get; init; }
    public List<Layout>? Layouts { get; init; }
    public TouchMode? Mode { get; init; }
    public List<Macro>? Macros { get; init; }

    internal static ControlShare Keys(DanmakuSettingsDto draft) => new()
    {
        Bindings = ControlBinding.All.ToDictionary(row => row.Id, row => row.Keys(draft).ToList()),
    };

    internal static ControlShare Pads(IEnumerable<TouchScheme> schemes) => new()
    {
        Layouts = schemes.Select(s => new Layout(s.Mode, s.Stick, s.Buttons)).ToList(),
    };

    internal static ControlShare Combos(TouchMode mode, IEnumerable<TouchButton> buttons) => new()
    {
        Mode = mode,
        Macros = buttons.Select(b => new Macro(b.Name, b.Steps)).ToList(),
    };

    internal static ControlShare BluePresets()
    {
        using var stream = typeof(ControlShare).Assembly.GetManifestResourceStream("BBT_STR/Macros/Blue.strmacro")
            ?? throw new FileNotFoundException();
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    internal static ControlShare Parse(string text)
    {
        Check(text.Length <= MaxBytes && Encoding.UTF8.GetByteCount(text) <= MaxBytes);
        var data = JsonSerializer.Deserialize<ControlShare>(text.TrimStart('\uFEFF'), Options)
            ?? throw new InvalidDataException();
        data.Validate();
        return data;
    }

    internal string Encode()
    {
        Validate();
        var json = JsonSerializer.Serialize(this, Options);
        Check(Encoding.UTF8.GetByteCount(json) <= MaxBytes);
        return json;
    }

    private static void Check([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid control share");
    }

    private void Validate()
    {
        Check(Format == Version);
        if (Bindings != null)
        {
            Check(Layouts == null && Macros == null && Mode == null && Bindings.Count > 0);
            foreach (var (id, keys) in Bindings)
            {
                Check(ControlBinding.All.Any(r => r.Id == id) && keys is { Count: <= 64 });
                foreach (var key in keys)
                {
                    Check(!string.IsNullOrWhiteSpace(key) && key.Length <= 128 && !key.Any(char.IsControl));
                    var parsed = DanmakuBinding.Parse(key);
                    Check(parsed.Action != null || parsed.Keys.Length > 0);
                }
            }
        }
        else if (Layouts != null)
        {
            Check(Macros == null && Mode == null && Layouts.Count > 0);
            var seen = new HashSet<TouchMode>();
            foreach (var layout in Layouts)
            {
                Check(layout != null && Enum.IsDefined(layout.Mode) && seen.Add(layout.Mode)
                    && layout.Buttons is { Count: <= TouchScheme.MaxButtons });
                CheckButton(layout.Stick, layout.Mode, stick: true);
                foreach (var button in layout.Buttons) CheckButton(button, layout.Mode);
            }
        }
        else if (Mode is { } mode && Enum.IsDefined(mode) && Macros is { Count: > 0 and <= TouchScheme.MaxButtons })
        {
            foreach (var macro in Macros)
            {
                Check(macro != null && !string.IsNullOrEmpty(macro.Name) && macro.Name == TouchScheme.CleanName(macro.Name));
                CheckSteps(macro.Steps, mode, true);
            }
        }
        else throw new InvalidDataException();
    }

    private static void CheckButton(TouchButton button, TouchMode mode, bool stick = false)
    {
        Check(button != null && button.X is >= 0 and <= 1 && button.Y is >= 0 and <= 1
            && button.Size is >= 65 and <= 160 && button.Name == TouchScheme.CleanName(button.Name)
            && button.CustomLabel == TouchScheme.CleanName(button.CustomLabel));
        if (stick) Check(button.Steps is { Count: 0 } && !button.Macro);
        else CheckSteps(button.Steps, mode, button.Macro);
    }

    private static void CheckSteps(List<TouchStep> steps, TouchMode mode, bool macro)
    {
        Check(steps is { Count: > 0 and <= TouchScheme.MaxSteps } && (macro || steps.Count == 1));
        var available = TouchScheme.Actions(mode, includeDiagonals: true);
        foreach (var step in steps)
            Check(step != null && available.Contains(step.Action) && step.DelayMs is >= 0 and <= TouchScheme.MaxDelay
                && step.HoldMs is >= 10 and <= TouchScheme.MaxDelay);
        Check(steps[0].DelayMs == 0);
    }

    // Build a complete preview off to the side so even a failed batch leaves the editor untouched.
    internal bool TryPreview(Rect2 area, out List<TouchScheme> draft, out TouchMode first)
    {
        var saved = DanmakuSettingsRegistration.ReadLayouts();
        draft = Enum.GetValues<TouchMode>().Select(m => TouchScheme.Load(saved, m)).ToList();
        first = Mode ?? Layouts![0].Mode;
        if (Layouts != null)
        {
            foreach (var layout in Layouts)
            {
                var scheme = new TouchScheme { Mode = layout.Mode, Stick = layout.Stick };
                draft[(int)layout.Mode] = scheme;
                foreach (var button in layout.Buttons)
                    if (!Add(scheme, TouchScheme.CopyButton(button, layout.Mode))) return false;
            }
        }
        else
        {
            var scheme = draft[(int)first];
            // PlaceNew fills each row from the right. Keep pairs in reading order on screen.
            var start = scheme.Buttons.Count;
            foreach (var macro in Macros!.AsEnumerable().Reverse())
            {
                var name = macro.Name;
                for (var i = 2; scheme.Buttons.Any(b => b.Name == name); i++)
                {
                    var suffix = " " + i;
                    name = string.Concat(macro.Name.EnumerateRunes().Take(TouchScheme.MaxName - suffix.Length)) + suffix;
                }
                if (!Add(scheme, new TouchButton { Name = name, Steps = macro.Steps }, place: true)) return false;
            }
            scheme.Buttons.Reverse(start, scheme.Buttons.Count - start);
        }
        return true;

        bool Add(TouchScheme scheme, TouchButton key, bool place = false)
        {
            var pad = new TouchLayout(area, scheme);
            if (scheme.Buttons.Count >= TouchScheme.MaxButtons || ((place || !pad.Fits(key)) && !pad.PlaceNew(key)))
                return false;
            scheme.Buttons.Add(key);
            return true;
        }
    }
}
