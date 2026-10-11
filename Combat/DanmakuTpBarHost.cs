using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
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

        if (IsOverlayBlocking())
        {
            _hiddenForOverlay = true;
            if (_tpBar!.Node.Visible)
                TaskHelper.RunSafely(_tpBar.PlaySlideOutToLeftAsync());
            else
                ApplyTpBarVisible(false);

            return;
        }

        _hiddenForOverlay = false;
        if (_tpBar!.IsSliding || _tpBar.Node.Visible)
            return;

        TaskHelper.RunSafely(_tpBar.PlaySlideInFromLeftAsync());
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
            _hiddenForOverlay = true;
            ApplyTpBarVisible(false);
            return;
        }

        _hiddenForOverlay = false;
        if (_tpBar!.IsSliding || _tpBar.Node.Visible)
            return;

        await _tpBar.PlaySlideInFromLeftAsync();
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
            KeepAliveForSlideOut(bar);
            await bar.PlaySlideOutToLeftAsync();
        }
        finally
        {
            if (GodotObject.IsInstanceValid(bar.Node))
                bar.Node.QueueFree();
        }
    }

    /// <summary>战斗 UI 卸掉时条还要滑出，先挂到游戏根上，并且不要再抬到全局最上层。</summary>
    private static void KeepAliveForSlideOut(DanmakuTpBar bar)
    {
        if (!GodotObject.IsInstanceValid(bar.Node) || NGame.Instance is not Control game)
            return;

        if (bar.Node.GetParent() == game)
            return;

        var global = bar.Node.GlobalPosition;
        bar.Node.GetParent()?.RemoveChild(bar.Node);
        bar.Node.TopLevel = false;
        bar.Node.ZAsRelative = true;
        bar.Node.ZIndex = 0;
        game.AddChildSafely(bar.Node);
        bar.Node.GlobalPosition = global;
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
        // 绝对 Z>0 会盖住 GlobalUi、地图、手牌和暂停菜单。跟战斗框一样留在房间 UI 里。
        _tpBar.Node.TopLevel = false;
        _tpBar.Node.ZAsRelative = true;
        _tpBar.Node.ZIndex = 0;
        parent.AddChildSafely(_tpBar.Node);
        PlaceBehindHand(parent, _tpBar.Node);
    }

    private static void PlaceBehindHand(Control parent, Control bar)
    {
        for (var i = 0; i < parent.GetChildCount(); i++)
        {
            var child = parent.GetChild(i);
            if (child == bar)
                continue;

            if (child.Name.ToString().Contains("Hand", StringComparison.OrdinalIgnoreCase))
            {
                parent.MoveChildSafely(bar, i);
                return;
            }
        }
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

    private static void SyncOverlayVisibility()
    {
        if (_tpBar == null || !GodotObject.IsInstanceValid(_tpBar.Node))
            return;

        var blocking = IsOverlayBlocking();

        if (blocking)
        {
            if (_tpBarWantedVisible && !_hiddenForOverlay)
            {
                _hiddenForOverlay = true;
                if (_tpBar.Node.Visible)
                    TaskHelper.RunSafely(_tpBar.PlaySlideOutToLeftAsync());
                else
                    ApplyTpBarVisible(false);
            }
        }
        else if (_hiddenForOverlay && _tpBarWantedVisible)
        {
            _hiddenForOverlay = false;
            if (!_tpBar.Node.Visible || _tpBar.IsSliding)
                TaskHelper.RunSafely(_tpBar.PlaySlideInFromLeftAsync());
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
