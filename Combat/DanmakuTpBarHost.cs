using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// TP 条宿主：战斗全程常驻，与弹幕战斗框显隐无关；
/// Capstone / 地图等覆盖层打开时临时让位。
/// </summary>
internal static class DanmakuTpBarHost
{
    private static DanmakuTpBar? _tpBar;

    private static bool _capstoneHooked;

    private static bool _screenHooked;

    /// <summary>战斗内是否希望 TP 条可见（与覆盖层临时压制无关）。</summary>
    private static bool _tpBarWantedVisible;

    /// <summary>因 Capstone / 地图等覆盖层打开而临时隐藏。</summary>
    private static bool _hiddenForOverlay;

    private static bool _entangled;

    internal static DanmakuTpBar? TpBar => _tpBar;

    internal static void SetEntangled(bool bound)
    {
        _entangled = bound;
        _tpBar?.SetEntangled(bound);
        if (!bound)
            _tpBar?.ClearEntanglePreview();
    }

    internal static void PlayEntangleDrain() => _tpBar?.PlayEntangleDrain();

    internal static void SetEntanglePreview(float percent, bool affordable) =>
        _tpBar?.SetEntanglePreview(percent, affordable);

    internal static void ClearEntanglePreview() => _tpBar?.ClearEntanglePreview();

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void Show()
    {
        var room = NCombatRoom.Instance;
        if (room?.Ui == null)
            return;

        EnsureOverlayHooks();
        EnsureAttached(room.Ui);

        _tpBarWantedVisible = true;
        _hiddenForOverlay = false;

        _tpBar!.SetCombatVisible(true);
        ApplyWantedVisibilityRespectingOverlay();
    }

    internal static async Task RevealWithSlideInAsync()
    {
        var room = NCombatRoom.Instance;
        if (room?.Ui == null)
            return;

        EnsureOverlayHooks();
        EnsureAttached(room.Ui);

        _tpBarWantedVisible = true;
        _hiddenForOverlay = false;

        if (IsOverlayBlocking())
        {
            ApplyTpBarVisible(false);
            _hiddenForOverlay = true;
            return;
        }

        await _tpBar!.PlaySlideInFromLeftAsync();
        ApplyWantedVisibilityRespectingOverlay();
    }

    internal static void Detach()
    {
        if (_tpBar == null)
        {
            DanmakuTensionPoints.Reset();
            return;
        }

        var bar = _tpBar;
        _tpBar = null;
        _tpBarWantedVisible = false;
        _hiddenForOverlay = false;
        _entangled = false;

        bar.DisposeSubscriptions();
        DanmakuTensionPoints.Reset();

        if (!GodotObject.IsInstanceValid(bar.Node))
            return;

        if (!bar.Node.Visible)
        {
            bar.Node.QueueFree();
            return;
        }

        TaskHelper.RunSafely(PlayDetachSlideOutAsync(bar));
    }

    private static async Task PlayDetachSlideOutAsync(DanmakuTpBar bar)
    {
        try
        {
            await bar.PlaySlideOutToLeftAsync();
        }
        finally
        {
            if (GodotObject.IsInstanceValid(bar.Node))
                bar.Node.QueueFree();
        }
    }

    private static void EnsureAttached(Control parent)
    {
        if (_tpBar != null && GodotObject.IsInstanceValid(_tpBar.Node))
            return;

        if (_tpBar != null)
            _tpBar.DisposeSubscriptions();

        _tpBar = DanmakuTpBar.Create();
        _tpBar.SetEntangled(_entangled);
        _tpBar.Node.Visible = false;
        _tpBar.Node.TopLevel = true;
        _tpBar.Node.ZAsRelative = false;
        _tpBar.Node.ZIndex = 128;
        parent.AddChildSafely(_tpBar.Node);
        parent.MoveChildSafely(_tpBar.Node, parent.GetChildCount() - 1);
    }

    private static void EnsureOverlayHooks()
    {
        EnsureCapstoneHook();
        EnsureScreenContextHook();
    }

    private static void EnsureCapstoneHook()
    {
        if (_capstoneHooked)
            return;

        var capstone = NCapstoneContainer.Instance;
        if (capstone == null)
            return;

        capstone.Changed += OnCapstoneChanged;
        _capstoneHooked = true;
    }

    private static void EnsureScreenContextHook()
    {
        if (_screenHooked)
            return;

        ActiveScreenContext.Instance.Updated += OnActiveScreenUpdated;
        _screenHooked = true;
    }

    private static bool IsOverlayBlocking() =>
        NCapstoneContainer.Instance?.InUse == true
        || NMapScreen.Instance?.IsOpen == true;

    private static void ApplyWantedVisibilityRespectingOverlay()
    {
        if (_tpBar == null)
            return;

        if (!IsOverlayBlocking())
        {
            ApplyTpBarVisible(true);
            _hiddenForOverlay = false;
        }
        else
        {
            ApplyTpBarVisible(false);
            _hiddenForOverlay = true;
        }
    }

    private static void SyncOverlayVisibility()
    {
        if (_tpBar == null || !GodotObject.IsInstanceValid(_tpBar.Node))
            return;

        var blocking = IsOverlayBlocking();

        if (blocking)
        {
            if (_tpBarWantedVisible && (_tpBar.Node.Visible || !_hiddenForOverlay))
            {
                ApplyTpBarVisible(false);
                _hiddenForOverlay = true;
            }
        }
        else if (_hiddenForOverlay && _tpBarWantedVisible)
        {
            ApplyTpBarVisible(true);
            _hiddenForOverlay = false;
        }
    }

    private static void OnActiveScreenUpdated() => SyncOverlayVisibility();

    private static void OnCapstoneChanged() => SyncOverlayVisibility();

    private static void ApplyTpBarVisible(bool visible)
    {
        if (_tpBar == null)
            return;

        _tpBar.Node.Visible = visible;
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        DanmakuCombatPerformance.Reset();
        Detach();
    }
}
