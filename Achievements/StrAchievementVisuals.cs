using BBT_STR.Combat;
using Godot;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Achievements;

internal static class StrAchievementVisuals
{
    internal const int RowHeight = 148;
    private static readonly Color Dim = new("989898");

    internal static Label Caption(string text, int size, int width, bool wrap = false)
    {
        var font = StrControlsTheme.Font;
        if (!wrap)
            while (size > 18 && font.GetStringSize(text, fontSize: size).X > width - 4)
                size--;
        var label = new Label
        {
            Text = text, ClipText = true, VerticalAlignment = VerticalAlignment.Center,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (wrap)
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", Colors.White);
        return label;
    }

    // Keep the native button as the input and controller focus target. Its original
    // children are still needed by the game's animation and localization callbacks.
    internal static void StyleEntry(NButton button, Label source, bool pause)
    {
        const string frameName = "GalleryFrame";
        if (button.GetNodeOrNull<Label>(frameName + "/Title") is { } existing)
        {
            existing.Text = source.Text;
            return;
        }

        var frame = new Panel
        {
            Name = frameName, MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled,
        };
        button.AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        frame.OffsetLeft = pause ? 18 : 0;
        frame.OffsetRight = -frame.OffsetLeft;
        frame.OffsetTop = pause ? 8 : 4;
        frame.OffsetBottom = -frame.OffsetTop;
        var title = Caption(source.Text, pause ? 36 : 30, pause ? 284 : 164);
        title.Name = "Title";
        title.HorizontalAlignment = HorizontalAlignment.Center;
        frame.AddChild(title);
        title.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        StrControlsTheme.Corners(frame, pause ? 32 : 22, pause ? 7 : 6);
        var normal = StrControlsTheme.Box(pause ? 4 : 3);
        var active = StrControlsTheme.Box(pause ? 4 : 3, true);
        void Highlight(bool focused)
        {
            frame.AddThemeStyleboxOverride("panel", focused ? active : normal);
            title.AddThemeColorOverride("font_color", focused ? Colors.Black : Colors.White);
        }
        button.Connect(NClickableControl.SignalName.Focused, Callable.From<NClickableControl>(_ => Highlight(true)));
        button.Connect(NClickableControl.SignalName.Unfocused, Callable.From<NClickableControl>(_ => Highlight(false)));
        Highlight(button.HasFocus());
        source.Hide();
        button.GetNodeOrNull<TextureRect>("ButtonImage")?.Hide();
    }

    internal static Control CreateHolder(StrAchievementDef def)
    {
        var unlocked = StrAchievementService.IsUnlocked(def.Id);
        var secret = !unlocked && def.Hidden;
        var progress = !secret && def.ProgressTarget > 1;
        var row = new Panel
        {
            Name = "Achievement_" + (int)def.Id,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(700, RowHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        var border = StrControlsTheme.Box(unlocked ? 3 : 2);
        if (!unlocked) border.BorderColor = new Color("686868");
        row.AddThemeStyleboxOverride("panel", border);
        row.AddChild(Icon(def, unlocked, 20, 22, 104));
        var state = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddChild(state);
        state.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        state.OffsetLeft = -50;
        state.OffsetRight = -20;
        state.OffsetTop = 18;
        state.OffsetBottom = 48;
        state.Draw += () => DrawBadge(state, unlocked);

        // Reserve room for a two-line description and the date/progress footer.
        var footer = unlocked || progress;
        var title = Caption(StrAchievementLoc.Title(def, unlocked), 32, 536);
        AddLine(row, title, footer ? 8 : 20, 40, 62);
        var body = Caption(StrAchievementLoc.Description(def, unlocked), 24, 570, wrap: true);
        body.Name = "Info";
        AddLine(row, body, footer ? 48 : 62, 54, 18);
        if (unlocked)
        {
            var date = Caption(FormatUnlockDate(def.Id), 21, progress ? 334 : 548);
            date.Name = "Date";
            AddLine(row, date, 107, 30, progress ? 248 : 16);
        }
        if (progress)
        {
            var current = StrAchievementService.GetProgress(def.Id);
            var count = Caption(FormatProgressCount(def.Id, current, def.ProgressTarget), 21, 112);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            AddLine(row, count, 107, 30, 18);
            var track = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
            AddLine(row, track, 116, 12, 132);
            if (unlocked)
            {
                track.AnchorLeft = 1;
                track.OffsetLeft = -252;
            }
            track.Draw += () => DrawMeter(track, current, def.ProgressTarget);
            track.Resized += track.QueueRedraw;
        }
        return row;
    }

    private static void AddLine(Control row, Control child, int top, int height, int right)
    {
        row.AddChild(child);
        child.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        child.OffsetLeft = 146;
        child.OffsetRight = -right;
        child.OffsetTop = top;
        child.OffsetBottom = top + height;
    }

    internal static void DrawMeter(Control bar, int value, int total)
    {
        if (total <= 0 || bar.Size.X < 8) return;
        var cells = total <= 20 ? total : 1;
        var pitch = (bar.Size.X + 4) / cells;
        var fraction = Math.Clamp((float)value / total, 0, 1);
        for (int i = 0; i < cells; ++i)
        {
            var left = Mathf.Round(i * pitch);
            var width = Mathf.Round((i + 1) * pitch) - left - 4;
            if (width <= 0) continue;
            var cell = new Rect2(left, 0, width, bar.Size.Y);
            bar.DrawRect(cell, Colors.White);
            var inner = cell.Grow(-2);
            bar.DrawRect(inner, Colors.Black);
            var amount = Math.Clamp(fraction * cells - i, 0, 1);
            if (amount > 0)
                bar.DrawRect(new Rect2(inner.Position, new Vector2(Mathf.Round(inner.Size.X * amount), inner.Size.Y)), Colors.White);
        }
    }

    private static void DrawBadge(Control target, bool unlocked)
    {
        // A tick and a closed padlock remain distinct in monochrome.
        string[] pixels = unlocked
            ? [".........",".......##","......###",".....###.","##..###..",".#####...", "..##....."]
            : ["..#####..",".##...##.",".##...##.",".##...##.","#########","####.####","####.####","#########"];
        Paint(target, pixels, unlocked ? Colors.White : Dim, Colors.White);
    }

    internal static Control Icon(StrAchievementDef def, bool unlocked, int x, int y, int side)
    {
        var badge = new Control
        {
            Name = "Icon", Position = new Vector2(x, y), Size = Vector2.One * side,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (!unlocked && def.Hidden)
        {
            var hidden = Caption("?", side * 3 / 4, side);
            hidden.HorizontalAlignment = HorizontalAlignment.Center;
            hidden.Size = badge.Size;
            badge.AddChild(hidden);
            return badge;
        }

        var texture = LoadIcon(def);
        if (texture != null)
        {
            badge.AddChild(new TextureRect
            {
                Size = badge.Size, Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                SelfModulate = unlocked ? Colors.White : Dim,
            });
        }
        else
        {
            var pixels = Symbol(def.Id);
            badge.Draw += () => Paint(badge, pixels, unlocked ? Colors.White : Dim,
                unlocked ? new Color("ff5252") : new Color("626262"));
        }
        return badge;
    }

    private static Texture2D? LoadIcon(StrAchievementDef def)
    {
        static Texture2D? Load(string stem)
        {
            var path = $"res://BBT_STR/images/achievements/{stem}.png";
            return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        }
        var texture = Load(def.InternalName);
        if (texture != null) return texture;
        var snake = StrAchievementCatalog.Snake(def.Id);
        if (snake != def.InternalName) texture = Load(snake);
        return texture ?? (def.Id == StrAchievementId.DarknessFalls ? Load("darkness_fall") : null);
    }

    private static void Paint(Control target, string[] pixels, Color ink, Color accent)
    {
        int w = pixels[0].Length;
        var unit = Mathf.Max(1, Mathf.Floor(Mathf.Min(target.Size.X / w, target.Size.Y / pixels.Length)));
        var origin = ((target.Size - new Vector2(w, pixels.Length) * unit) / 2).Round();
        for (int y = 0; y < pixels.Length; ++y)
        for (int x = 0; x < pixels[y].Length; ++x)
        {
            var pixel = pixels[y][x];
            if (pixel != '.')
                target.DrawRect(new Rect2(origin + new Vector2(x, y) * unit, Vector2.One * unit),
                    pixel == '#' ? ink : accent);
        }
    }

    // Per-achievement pixel art for entries without an illustration in the pack.
    private static string[] Symbol(StrAchievementId id) => id switch
    {
        StrAchievementId.RudeBuster => [
            ".........####",".........##.#","........##.##",".......##.###","......##.###.",
            ".##..##.###..","..####.###...","...######....","....###......","...##.##.....",
            "..##...##....",".##..........","##..........."],
        StrAchievementId.Cough => [
            ".....###.....","..####.####..","###.......###","##....+....##","##....+....##",
            "##..+++++..##","##....+....##",".##...+...##.",".##.......##.","..##.....##..",
            "...###.###...",".....###.....","......#......"],
        StrAchievementId.Undying => [
            "..+++...+++..",".+++++.+++++.","++++++#++++++","+++++##++++++","++++++#++++++",
            ".+++++#+++++.","..++++#++++..","...++###++...","....+++++....",".....+++.....","......+......"],
        StrAchievementId.VioleNtTactics => [
            "......+......",".....+++.....","#.....+.....#","##...###...##",".##.#####.##.",
            ".#####.#####.",".###..+..###.",".##..+++..##.","..#########..",".............","..#########.."],
        StrAchievementId.ButItRefused => [
            ".....#####...","...#########.","..##......###",".##........##","###..++.++..#",
            ".#...+++++...","......+++....",".......+....#",".##........##","..##......##.",
            "...########..",".....####...."],
        StrAchievementId.HyperDeath => Rank(1),
        StrAchievementId.UltraDeath => Rank(2),
        StrAchievementId.WoW => Rank(3),
        StrAchievementId.ThanksForPlaying => [
            "......#......",".....###.....",".....###.....","....##+##....","#####+++#####",
            ".##+++++++##.","..##+++++##..","...##+++##...","...###+###...","..###...###..","..#.......#.."],
        StrAchievementId.DontForget => [
            ".....###.....","....#####....","...##..###...","..##..#####..","..##.######..",
            ".###########.",".###########.",".###########.",".###########.","..#########..",
            "...#######...",".....###....."],
        StrAchievementId.UntilNextTime => [
            ".##..........",".##########..",".##++++++##..",".##+++++##...",".##++++##....",
            ".##+++++##...",".##++++++##..",".##########..",".##..........",".##..........",".##.........."],
        StrAchievementId.ATrueTactician => [
            ".###########.","..##.....##..","..##+++++##..","...##+++##...","....##+##....",
            ".....###.....","......#......",".....###.....","....##+##....","...##.+.##...",
            "..##.+++.##..","..##+++++##..",".###########."],
        StrAchievementId.TensionMax => [
            ".......####..","......####...",".....####....","....####.....","...####......",
            "..##########.",".##########..","......####...",".....####....","....####.....",
            "...###.......","..##.........",".#..........."],
        _ => [".###...###.","#####.#####","###########",".#########.","..#######..","...#####...","....###....",".....#....."],
    };

    private static string[] Rank(int count)
    {
        var lines = new List<string> { ".....+++.....", "......+......", "............." };
        for (int i = 0; i < count; ++i)
            lines.AddRange(["....#####....", "..#########..", "####.....####", "##.........##"]);
        return lines.ToArray();
    }

    private static string FormatUnlockDate(StrAchievementId id)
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

    private static string FormatProgressCount(StrAchievementId id, int current, int target)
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
