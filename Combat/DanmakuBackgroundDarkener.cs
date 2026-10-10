using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 弹幕回合背景黑幕。插在战斗背景与双方立绘之间，立绘和弹幕框保持原亮度。
/// 对齐 Deltarune <c>obj_darkener</c>：黑矩形最高约半透明，随战斗框入场/退场淡入淡出。
/// </summary>
internal static class DanmakuBackgroundDarkener
{
    /// <summary>黑幕峰值不透明度。DR 绘制为 <c>image_alpha * 0.5</c>。</summary>
    internal const float TargetAlpha = 0.5f;

    private const string NodeName = "DanmakuBackgroundDarkener";

    private static ColorRect? _overlay;

    private static Tween? _tween;

    internal static void Show(bool immediate = false)
    {
        if (!TryEnsure())
            return;

        var overlay = _overlay!;
        overlay.Visible = true;
        if (immediate)
        {
            KillTween();
            overlay.Modulate = Colors.White with { A = TargetAlpha };
            return;
        }

        FadeTo(TargetAlpha, hideAtZero: false);
    }

    internal static void Hide(bool immediate = false)
    {
        if (_overlay == null || !GodotObject.IsInstanceValid(_overlay))
        {
            _overlay = null;
            return;
        }

        if (immediate)
        {
            KillTween();
            _overlay.Modulate = Colors.White with { A = 0f };
            _overlay.Visible = false;
            return;
        }

        FadeTo(0f, hideAtZero: true);
    }

    internal static void Detach()
    {
        KillTween();
        if (_overlay != null && GodotObject.IsInstanceValid(_overlay))
            _overlay.QueueFree();

        _overlay = null;
    }

    private static bool TryEnsure()
    {
        var room = NCombatRoom.Instance;
        var scene = room?.SceneContainer;
        if (room == null || scene == null || !GodotObject.IsInstanceValid(scene))
            return false;

        if (_overlay != null && GodotObject.IsInstanceValid(_overlay) && _overlay.GetParent() == scene)
            return true;

        Detach();

        var ally = room.GetNodeOrNull<Control>("%AllyContainer");
        if (ally == null || ally.GetParent() != scene)
            return false;

        var overlay = new ColorRect
        {
            Name = NodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.Black,
            Modulate = Colors.White with { A = 0f },
            Visible = false,
        };

        var insertAt = ally.GetIndex();
        scene.AddChildSafely(overlay);
        scene.MoveChildSafely(overlay, insertAt);
        overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlay = overlay;
        return true;
    }

    private static void FadeTo(float alpha, bool hideAtZero)
    {
        var overlay = _overlay!;
        KillTween();
        if (Mathf.IsEqualApprox(overlay.Modulate.A, alpha))
        {
            if (hideAtZero && alpha <= 0f)
                overlay.Visible = false;

            return;
        }

        var tween = overlay.CreateTween();
        _tween = tween;
        var appearing = alpha > overlay.Modulate.A;
        tween.TweenProperty(overlay, "modulate:a", alpha, DanmakuArena.FrameTransitionDurationSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(appearing ? Tween.EaseType.Out : Tween.EaseType.In);

        if (!hideAtZero)
            return;

        tween.TweenCallback(Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(overlay))
                return;

            if (overlay.Modulate.A <= 0.001f)
                overlay.Visible = false;
        }));
    }

    private static void KillTween()
    {
        if (_tween != null && GodotObject.IsInstanceValid(_tween))
            _tween.Kill();

        _tween = null;
    }
}
