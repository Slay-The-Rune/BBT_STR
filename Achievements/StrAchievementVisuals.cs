using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Achievements;

internal static class StrAchievementVisuals
{
    internal const string SoulIconPath = "res://BBT_STR/images/danmaku/soul/red/redheart.png";

    internal const string IconRoot = "res://BBT_STR/images/achievements";

    internal const string BorderPath = "res://images/packed/achievements/achievement_border.png";

    internal const string LockPath = "res://images/packed/achievements/achievement_lock.png";

    internal const string HsvShaderPath = "res://shaders/hsv.gdshader";

    internal static readonly Color Cream = new("FFF6E2");

    internal static readonly Color Gold = StsColors.gold;

    internal static readonly Color LockedRed = new("E85D4C");

    internal static readonly Color DateBlue = new("87CEE8");

    internal static readonly Color SteamPanel = new("1B2838");

    internal static readonly Color SteamEdge = new("66C0F4");

    internal static readonly Color SteamBar = new("67C1F5");

    internal static readonly Color SteamBarTrack = new("3D4450");

    internal static Texture2D? LoadTexture(string path)
    {
        if (!ResourceLoader.Exists(path))
            return null;

        return ResourceLoader.Load<Texture2D>(path);
    }

    internal static Texture2D? LoadIcon(StrAchievementDef def)
    {
        foreach (var stem in IconStems(def))
        {
            var texture = LoadTexture($"{IconRoot}/{stem}.png");
            if (texture != null)
                return texture;
        }

        return LoadTexture(SoulIconPath);
    }

    private static IEnumerable<string> IconStems(StrAchievementDef def)
    {
        yield return def.InternalName;

        var snake = StrAchievementCatalog.Snake(def.Id);
        if (!string.Equals(snake, def.InternalName, StringComparison.OrdinalIgnoreCase))
            yield return snake;

        // 文件名与内部名不完全一致时的别名（已进 PCK 的 darkness_fall.png）
        if (def.Id == StrAchievementId.DarknessFalls)
            yield return "darkness_fall";
    }

    internal static ShaderMaterial? CreateHsvMaterial(float h, float s, float v)
    {
        if (!ResourceLoader.Exists(HsvShaderPath))
            return null;

        var shader = ResourceLoader.Load<Shader>(HsvShaderPath);
        if (shader == null)
            return null;

        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("h", h);
        material.SetShaderParameter("s", s);
        material.SetShaderParameter("v", v);
        return material;
    }

    internal static void ApplyUnlockHsv(CanvasItem icon, bool unlocked)
    {
        if (icon.Material is not ShaderMaterial hsv)
        {
            var created = CreateHsvMaterial(1f, unlocked ? 1f : 0.2f, unlocked ? 1f : 0.5f);
            if (created != null)
                icon.Material = created;
            return;
        }

        hsv.SetShaderParameter("h", unlocked ? 1f : 0.4f);
        hsv.SetShaderParameter("s", unlocked ? 1f : 0.2f);
        hsv.SetShaderParameter("v", unlocked ? 1f : 0.5f);
    }

    internal static Font? UiFont(FontType type, int size)
    {
        var language = MegaCrit.Sts2.Core.Localization.LocManager.Instance?.Language ?? "eng";
        var sub = FontManager.GetSubstituteFont(language, type);
        if (sub != null)
            return sub;

        var path = type == FontType.Bold
            ? "res://themes/kreon_bold_glyph_space_one.tres"
            : "res://themes/kreon_regular_glyph_space_one.tres";
        if (ResourceLoader.Exists(path))
            return ResourceLoader.Load<Font>(path);

        return null;
    }

    internal static void ApplyFont(Label label, FontType type, int size)
    {
        var font = UiFont(type, size);
        if (font != null)
            label.AddThemeFontOverride("font", font);

        label.AddThemeFontSizeOverride("font_size", size);
    }

    internal static void ApplyFont(RichTextLabel label, int size)
    {
        var regular = UiFont(FontType.Regular, size);
        var bold = UiFont(FontType.Bold, size);
        if (regular != null)
            label.AddThemeFontOverride("normal_font", regular);
        if (bold != null)
            label.AddThemeFontOverride("bold_font", bold);

        label.AddThemeFontSizeOverride("normal_font_size", size);
        label.AddThemeFontSizeOverride("bold_font_size", size);
    }

    internal static Control CreateHolder(StrAchievementDef def)
    {
        var unlocked = StrAchievementService.IsUnlocked(def.Id);
        var row = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 108),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = new StyleBoxFlat
        {
            BgColor = SteamPanel,
            ContentMarginLeft = 14,
            ContentMarginRight = 18,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        row.AddThemeStyleboxOverride("panel", style);

        var hbox = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        hbox.AddThemeConstantOverride("separation", 16);
        row.AddChildSafely(hbox);

        var iconWrap = new Control
        {
            CustomMinimumSize = new Vector2(88, 88),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var icon = new TextureRect
        {
            Name = "Icon",
            Texture = LoadIcon(def),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = new Vector2(0, 0),
            Size = new Vector2(88, 88),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        icon.Material = CreateHsvMaterial(1f, unlocked ? 1f : 0.2f, unlocked ? 1f : 0.5f);
        ApplyUnlockHsv(icon, unlocked);
        iconWrap.AddChildSafely(icon);

        var border = new TextureRect
        {
            Texture = LoadTexture(BorderPath),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = new Vector2(-4, -4),
            Size = new Vector2(96, 96),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = CreateHsvMaterial(1f, unlocked ? 1f : 0.4f, unlocked ? 1f : 0.8f),
        };
        icon.AddChildSafely(border);

        var lockIcon = new TextureRect
        {
            Name = "Lock",
            Texture = LoadTexture(LockPath),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = new Vector2(16, 16),
            Size = new Vector2(56, 56),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = !unlocked,
        };
        icon.AddChildSafely(lockIcon);
        hbox.AddChildSafely(iconWrap);

        var infoCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        infoCol.AddThemeConstantOverride("separation", 4);

        var info = new RichTextLabel
        {
            Name = "Info",
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        ApplyFont(info, 22);
        info.AddThemeColorOverride("default_color", Cream);
        info.Text = HolderBbcode(def, unlocked);
        infoCol.AddChildSafely(info);

        if (def.ProgressTarget > 1 && (unlocked || !def.Hidden))
        {
            var current = StrAchievementService.GetProgress(def.Id);
            var rowBar = new HBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            rowBar.AddThemeConstantOverride("separation", 10);

            var bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = def.ProgressTarget,
                Value = current,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 8),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = SteamBarTrack });
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Gold });
            rowBar.AddChildSafely(bar);

            var count = new Label
            {
                Text = FormatProgressCount(def.Id, current, def.ProgressTarget),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            ApplyFont(count, FontType.Regular, 16);
            count.AddThemeColorOverride("font_color", Cream);
            rowBar.AddChildSafely(count);
            infoCol.AddChildSafely(rowBar);
        }

        hbox.AddChildSafely(infoCol);

        var date = new Label
        {
            Name = "Date",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(280, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = unlocked,
            AutowrapMode = TextServer.AutowrapMode.Off,
        };
        ApplyFont(date, FontType.Regular, 18);
        date.AddThemeColorOverride("font_color", DateBlue);
        date.Text = FormatUnlockDate(def.Id);
        hbox.AddChildSafely(date);

        return row;
    }

    internal static string HolderBbcode(StrAchievementDef def, bool unlocked)
    {
        var titleColor = unlocked ? "EFC851" : "E85D4C";
        var title = StrAchievementLoc.Title(def, unlocked);
        var body = StrAchievementLoc.Description(def, unlocked);
        return $"[b][color=#{titleColor}]{title}[/color][/b]\n{body}";
    }

    internal static string FormatUnlockDate(StrAchievementId id)
    {
        var time = StrAchievementService.UnlockTimeUtc(id);
        if (time == null)
            return "";

        var utc = time.Value.UtcDateTime;
        var stamp = StrAchievementLoc.IsZhs
            ? utc.ToString("yyyy年M月d日 HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            : utc.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        return StrAchievementLoc.Format("UNLOCK_DATE.text", ("Date", stamp));
    }

    internal static string FormatProgressCount(StrAchievementId id, int current, int target)
    {
        if (id == StrAchievementId.ATrueTactician)
        {
            var now = current / 1000f;
            var goal = target / 1000f;
            return $"{now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}/{goal.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}s";
        }

        return $"{current}/{target}";
    }
}
