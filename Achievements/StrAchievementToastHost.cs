using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Achievements;

internal static class StrAchievementToastHost
{
    private const float SlideSeconds = 0.28f;

    private const float HoldSeconds = 3.4f;

    private const float Width = 420f;

    private const float Height = 86f;

    private static readonly Queue<StrAchievementDef> _queue = new();

    private static Control? _layer;

    private static Control? _panel;

    private static double _elapsed;

    private static ToastPhase _phase = ToastPhase.Idle;

    private enum ToastPhase
    {
        Idle,
        In,
        Hold,
        Out,
    }

    internal static void Attach(CanvasLayer layer)
    {
        _layer = new Control
        {
            Name = "ToastHost",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorsPreset = (int)Control.LayoutPreset.FullRect,
        };
        _layer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChildSafely(_layer);
        if (_phase == ToastPhase.Idle)
            ShowNext();
    }

    internal static void Enqueue(StrAchievementDef def)
    {
        _queue.Enqueue(def);
        if (_phase == ToastPhase.Idle)
            ShowNext();
    }

    internal static void Tick(double delta)
    {
        if (_phase == ToastPhase.Idle || _panel == null || _layer == null)
            return;

        _elapsed += delta;
        var viewport = _layer.GetViewportRect().Size;
        var shown = new Vector2(viewport.X - Width - 28f, viewport.Y - Height - 28f);
        var hidden = new Vector2(viewport.X + 16f, shown.Y);

        switch (_phase)
        {
            case ToastPhase.In:
            {
                var t = (float)Math.Clamp(_elapsed / SlideSeconds, 0, 1);
                _panel.Position = hidden.Lerp(shown, EaseOut(t));
                if (t >= 1f)
                {
                    _phase = ToastPhase.Hold;
                    _elapsed = 0;
                }

                break;
            }
            case ToastPhase.Hold:
                _panel.Position = shown;
                if (_elapsed >= HoldSeconds)
                {
                    _phase = ToastPhase.Out;
                    _elapsed = 0;
                }

                break;
            case ToastPhase.Out:
            {
                var t = (float)Math.Clamp(_elapsed / SlideSeconds, 0, 1);
                _panel.Position = shown.Lerp(hidden, EaseIn(t));
                if (t >= 1f)
                {
                    _panel.QueueFree();
                    _panel = null;
                    _phase = ToastPhase.Idle;
                    ShowNext();
                }

                break;
            }
        }
    }

    private static void ShowNext()
    {
        if (_layer == null || _queue.Count == 0)
            return;

        var def = _queue.Dequeue();
        _panel = BuildPanel(def);
        _layer.AddChildSafely(_panel);
        var viewport = _layer.GetViewportRect().Size;
        _panel.Position = new Vector2(viewport.X + 16f, viewport.Y - Height - 28f);
        _phase = ToastPhase.In;
        _elapsed = 0;
        StrAchievementSounds.PlayUnlock();
    }

    private static Control BuildPanel(StrAchievementDef def)
    {
        var panel = new Panel
        {
            CustomMinimumSize = new Vector2(Width, Height),
            Size = new Vector2(Width, Height),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        var style = new StyleBoxFlat
        {
            BgColor = StrAchievementVisuals.SteamPanel,
            BorderColor = StrAchievementVisuals.SteamEdge,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginLeft = 10,
            ContentMarginTop = 10,
            ContentMarginRight = 10,
            ContentMarginBottom = 10,
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var icon = new TextureRect
        {
            Texture = StrAchievementVisuals.LoadIcon(def),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Position = new Vector2(12, 11),
            Size = new Vector2(64, 64),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        icon.Material = StrAchievementVisuals.CreateHsvMaterial(1f, 1f, 1f);
        panel.AddChildSafely(icon);

        var header = new Label
        {
            Text = StrAchievementLoc.Text("TOAST.unlocked"),
            Position = new Vector2(86, 12),
            Size = new Vector2(320, 24),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        StrAchievementVisuals.ApplyFont(header, FontType.Regular, 16);
        header.AddThemeColorOverride("font_color", new Color("A3A3A3"));
        panel.AddChildSafely(header);

        var title = new Label
        {
            Text = StrAchievementLoc.Title(def, unlocked: true),
            Position = new Vector2(86, 38),
            Size = new Vector2(320, 32),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipText = true,
        };
        StrAchievementVisuals.ApplyFont(title, FontType.Bold, 22);
        title.AddThemeColorOverride("font_color", Colors.White);
        panel.AddChildSafely(title);

        return panel;
    }

    private static float EaseOut(float t) => 1f - (1f - t) * (1f - t);

    private static float EaseIn(float t) => t * t;
}
