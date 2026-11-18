using System.Text.Json;
using BBT_STR.Combat.Patterns;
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
/// 将 <see cref="DanmakuArena"/> 挂到 <see cref="NCombatRoom"/> 并管理显隐。
/// Capstone / 地图等覆盖层打开时临时隐藏。
/// </summary>
internal static class DanmakuArenaHost
{
    private static DanmakuArena? _arena;

    private static bool _capstoneHooked;

    private static bool _screenHooked;

    /// <summary>弹幕阶段是否希望战斗框可见（与覆盖层临时压制无关）。</summary>
    private static bool _arenaWantedVisible;

    /// <summary>因 Capstone / 地图等覆盖层打开而临时隐藏。</summary>
    private static bool _hiddenForOverlay;

    private static Vector2? _pendingOuterSize;

    private static bool _pendingAllowThinHeight;

    private static bool _pendingAllowTight;

    private static Vector2? _pendingLayoutOffset;

    /// <summary>离场动画把框藏起来、布局也复位之后再跑。大啃在这里才拆掉啃过的多边形。</summary>
    private static Action? _afterFrameHidden;

    internal static void RunAfterFrameHidden(Action action)
    {
        var prior = _afterFrameHidden;
        _afterFrameHidden = prior == null
            ? action
            : () =>
            {
                prior();
                action();
            };
    }

    private static void FlushAfterFrameHidden()
    {
        var action = _afterFrameHidden;
        _afterFrameHidden = null;
        if (action == null)
            return;

        try
        {
            action();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[Arena] after-frame cleanup failed: {ex}");
        }
    }

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += OnCombatEnded;
        DanmakuSoulPositionSync.Register();
        DanmakuSoulVisibility.Register();
        DanmakuBulletResolveAction.Register();
        DanmakuShrinkFractionSync.Register();
    }

    internal static bool IsVisible
    {
        get
        {
            var arena = GetValidArena();
            return arena != null && arena.Node.Visible;
        }
    }

    internal static DanmakuArena? Arena => GetValidArena();

    /// <summary>房间卸载等会先销毁 Node，此时清掉陈旧引用，避免读 <c>Visible</c> 抛 ObjectDisposed。</summary>
    private static DanmakuArena? GetValidArena()
    {
        if (_arena == null)
            return null;

        if (!GodotObject.IsInstanceValid(_arena.Node))
        {
            _arena.SplitSouls?.Dispose();
            _arena = null;
            _arenaWantedVisible = false;
            _hiddenForOverlay = false;
            return null;
        }

        return _arena;
    }

    internal static void ResetSouls()
    {
        if (_arena != null && GodotObject.IsInstanceValid(_arena.Node))
            _arena.ResetSouls();
    }

    internal static void Show(bool prepareFrameAppear = false, bool reveal = true)
    {
        EnsureOverlayHooks();

        if (!TryEnsureAttached())
            return;

        _arenaWantedVisible = true;
        _hiddenForOverlay = false;

        ApplyOuterSizeForUpcomingPattern();
        _arena!.SyncLayoutToViewport();
        SyncArenaLayerForOrangeBox();

        if (_arena.BulletField != null && GodotObject.IsInstanceValid(_arena.BulletField.Node))
            _arena.BulletField.ForceEndSimulation();

        if (!IsOverlayBlocking())
        {
            if (prepareFrameAppear)
                _arena.PrepareFrameAppearVisualState();

            if (reveal)
                _arena.Node.Visible = true;
            if (_arena.SplitSouls?.PersistsBetweenRounds != true)
                _arena.PrepareSoulsHidden();
            DanmakuPhrogInfectionHost.OnArenaShowing(_arena);
            DanmakuBackgroundDarkener.Show();
        }
        else
        {
            _hiddenForOverlay = true;
            DanmakuBackgroundDarkener.Hide(immediate: true);
        }

        // #region agent log
        AgentDebugLog("DanmakuArenaHost.Show", "arena show", "A", new
        {
            runId = "post-fix",
            nodeVisible = _arena.Node.Visible,
            wantedVisible = _arenaWantedVisible,
            blocking = IsOverlayBlocking(),
            mapOpen = NMapScreen.Instance?.IsOpen == true,
            capstoneInUse = NCapstoneContainer.Instance?.InUse == true,
        });
        // #endregion
    }

    internal static async Task ShowWithSoulAppearAsync()
    {
        if (Arena is { SplitSouls: { PersistsBetweenRounds: true } split } splitArena)
        {
            Show();
            await split.EnterAsync();
            if (Arena == splitArena && split.DeathPlayback == null && !IsOverlayBlocking())
                splitArena.SetSoulsInputEnabled(true);
            return;
        }

        var fillRoom = WantsCelesteRoomBeforeReveal();
        Show(prepareFrameAppear: true, reveal: !fillRoom);
        if (_arena == null)
            return;

        if (fillRoom && !IsOverlayBlocking())
        {
            DanmakuCelesteAssets.Preload();
            _arena.BindSoulsToPlayers();
            DanmakuCelesteRoomHost.TryCreate(_arena);
            if (GodotObject.IsInstanceValid(_arena.Node))
                _arena.Node.Visible = true;
        }

        if (!IsOverlayBlocking())
        {
            var frameTask = _arena.PlayFrameAppearAsync();
            await _arena.DelayTransitionStaggerAsync();
            await Task.WhenAll(frameTask, _arena.PlaySoulAppearAsync());
        }
        else
        {
            await _arena.PlaySoulAppearAsync();
        }

        if (!IsOverlayBlocking())
            _arena.SetSoulsInputEnabled(true);
    }

    /// <summary>蔚蓝地图回合：框转出来之前就把房间和出生点装好，避免先看到空心黑框。</summary>
    private static bool WantsCelesteRoomBeforeReveal()
    {
        if (DanmakuCelesteMapPattern.InstantSpawn)
            return true;

        return DanmakuDebugOverride.TryPeekConsumed(out var patternId, out _)
            && DanmakuCelesteMapPattern.IsMapPattern(patternId);
    }

    internal static void Hide()
    {
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;

        if (_arena == null)
            return;

        ApplyArenaVisible(false);
        _arena.ResetFrameVisualState();
        _arena.SetAllSoulsVisible(false);
    }

    internal static Task HideWithSoulDisappearAsync()
    {
        if (_arena == null || !_arenaWantedVisible)
        {
            Hide();
            return Task.CompletedTask;
        }

        _arena.SetSoulsInputEnabled(false);
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;
        DanmakuBackgroundDarkener.Hide();

        _ = PlayDisappearVisualsAsync(_arena);
        return Task.CompletedTask;
    }

    internal static Task HideWithSoulDisappearAndAwaitAsync()
    {
        if (_arena == null || !_arenaWantedVisible)
        {
            Hide();
            return Task.CompletedTask;
        }

        _arena.SetSoulsInputEnabled(false);
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;
        DanmakuBackgroundDarkener.Hide();

        return PlayDisappearVisualsAsync(_arena);
    }

    private static async Task PlayDisappearVisualsAsync(DanmakuArena arena)
    {
        var split = arena.SplitSouls;
        try
        {
            if (split?.PersistsBetweenRounds == true)
            {
                await split.ParkAsync();
                return;
            }

            if (!IsOverlayBlocking())
            {
                var soulTask = arena.PlaySoulDisappearAsync();
                await arena.DelayTransitionStaggerAsync();
                await Task.WhenAll(soulTask, arena.PlayFrameDisappearAsync());
                return;
            }

            await arena.PlaySoulDisappearAsync();
        }
        finally
        {
            if (split?.PersistsBetweenRounds != true && GodotObject.IsInstanceValid(arena.Node))
            {
                arena.ResetLayoutOffset();
                arena.ResetOuterSize();
            }

            FlushAfterFrameHidden();
        }
    }

    /// <summary>开框前指定外框尺寸（蛮兽扁框等）；<see cref="Show"/> 时消费。</summary>
    internal static void RequestOuterSize(
        Vector2 size,
        bool allowThinHeight = false,
        Vector2? layoutOffset = null,
        bool allowTight = false)
    {
        _pendingOuterSize = size;
        _pendingAllowThinHeight = allowThinHeight;
        _pendingLayoutOffset = layoutOffset;
        _pendingAllowTight = allowTight;
    }

    internal static void ClearRequestedOuterSize()
    {
        _pendingOuterSize = null;
        _pendingAllowThinHeight = false;
        _pendingAllowTight = false;
        _pendingLayoutOffset = null;
    }

    /// <summary>
    /// 开框前按本次覆盖 pattern 调整尺寸（如 id=999 超大框）；否则恢复默认。
    /// </summary>
    private static void ApplyOuterSizeForUpcomingPattern()
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        _arena.ResetLayoutOffset();
        _arena.ClearFrameOverrides();
        _arena.SetOrangeFrame(false);

        if (_arena.SplitSouls?.PersistsBetweenRounds == true)
        {
            _arena.SetOuterSize(DanmakuSplitSoulSession.OuterSize(DanmakuSplitSoulSession.BattleGap));
            ClearRequestedOuterSize();
            return;
        }

        // 自由飞行、俯冲锁高的橙魂用封闭框，尺寸由招式开框前请求（id=62 d=1、id=64）。
        // 这一支以前丢掉 layoutOffset，敲钟框的下移从这里补上。
        if (DanmakuOrangeSoulGameplay.IsActive && DanmakuOrangeSoulGameplay.ClosedFrame && _pendingOuterSize is Vector2 closed)
        {
            var down = _pendingLayoutOffset?.Y ?? 0f;
            _arena.SetOuterSize(closed, _pendingAllowThinHeight, _pendingAllowTight);
            if (!Mathf.IsZeroApprox(down))
                _arena.ApplyVerticalOffset(down);
            ClearRequestedOuterSize();
            return;
        }

        if (DanmakuOrangeSoulGameplay.IsActive)
        {
            ClearRequestedOuterSize();
            _arena.SetOrangeFrame(true);
            _arena.SetOuterSize(_arena.ComputeOrangeSoulOuterSize());
            _arena.ApplyOrangeSoulDownOffset();
            return;
        }

        if (DanmakuVantomInkArena.TryApplyPending(_arena))
        {
            ClearRequestedOuterSize();
            return;
        }

        if (_pendingOuterSize is Vector2 pending)
        {
            var extra = _pendingLayoutOffset;
            _arena.SetOuterSize(pending, _pendingAllowThinHeight, _pendingAllowTight);
            if (extra is Vector2 offset && offset != Vector2.Zero)
                _arena.ApplyLayoutOffset(offset);
            ClearRequestedOuterSize();
            return;
        }

        if (DanmakuDebugOverride.TryPeekConsumed(out var patternId, out _))
        {
            if (patternId == DanmakuBlueSoulTestPattern.PatternId)
            {
                _arena.SetOuterSize(_arena.ComputeBlueSoulTestOuterSize());
                return;
            }

            if (DanmakuCelesteMapPattern.IsMapPattern(patternId))
            {
                _arena.SetOuterSize(_arena.ComputeCelesteMapOuterSize());
                return;
            }

            if (patternId == DanmakuMawlerClawPattern.PatternId
                || patternId == DanmakuMawlerRipPattern.PatternId
                || patternId == DanmakuVineShamblerSwipePattern.PatternId)
            {
                _arena.SetOuterSize(_arena.ComputeMawlerCorridorOuterSize(), allowThinHeight: true);
                return;
            }

            if (patternId == DanmakuVantomInkBlotPattern.PatternId)
            {
                DanmakuVantomInkArena.ApplyTo(_arena);
                return;
            }
        }

        _arena.ResetOuterSize();
    }

    internal static void Detach()
    {
        DanmakuBackgroundDarkener.Detach();
        if (_arena == null)
            return;

        _arena.SetSoulsInputEnabled(false);
        _arena.SplitSouls?.Dispose();
        DanmakuInvulnerability.Clear();
        DanmakuSoulVisibility.End();

        if (GodotObject.IsInstanceValid(_arena.Node))
        {
            DanmakuArenaShift.Reset(_arena);
            _arena.ResetOuterSize();
            _arena.ResetLayoutOffset();
            _arena.Node.QueueFree();
        }

        DanmakuHitboxDebug.OnArenaDetached();
        _arena = null;
        ClearRequestedOuterSize();
    }

    private static bool TryEnsureAttached()
    {
        var room = NCombatRoom.Instance;
        if (room == null)
            return false;

        if (_arena != null && GodotObject.IsInstanceValid(_arena.Node))
            return true;

        _arena = DanmakuArena.Create();
        _arena.Node.Visible = false;
        // 必须 ≤0：绝对 Z>0 会画在 GlobalUi/TopBar（z=0）之上，框外弹幕会盖住顶栏。
        _arena.Node.ZIndex = 0;
        room.AddChildSafely(_arena.Node);
        room.MoveChildSafely(_arena.Node, room.GetChildCount() - 1);
        _arena.SyncLayoutToViewport();
        _arena.ListenForViewportResize();

        return true;
    }

    /// <summary>
    /// 回合中途换成橙魂扁框（仪式兽被撞开那一下）。尺寸、下移和层级与开框时的橙魂分支一致，立即生效；
    /// 要动画就先用 <see cref="DanmakuArena.SetTweenFrame"/> 补到目标尺寸和位置再调这里收尾。
    /// 调用前应已经把魂色切成橙魂。
    /// </summary>
    internal static void ExpandToOrangeFrame()
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        ClearRequestedOuterSize();
        _arena.ResetLayoutOffset();
        _arena.ClearFrameOverrides();
        _arena.SetOrangeFrame(true);
        _arena.SetOuterSize(_arena.ComputeOrangeSoulOuterSize());
        _arena.ApplyOrangeSoulDownOffset();
        SyncArenaLayerForOrangeBox();
    }

    /// <summary>橙魂自由飞行用的封闭框。开框前没请求到尺寸时（例如 <c>dm</c> 借别的招式跑）在招式里补一次。</summary>
    internal static void SetClosedOrangeFrame(Vector2 outerSize, float downPx = 0f)
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        ClearRequestedOuterSize();
        _arena.ResetLayoutOffset();
        _arena.ClearFrameOverrides();
        _arena.SetOrangeFrame(false);
        _arena.SetOuterSize(outerSize);
        if (!Mathf.IsZeroApprox(downPx))
            _arena.ApplyVerticalOffset(downPx);
        SyncArenaLayerForOrangeBox();
    }

    /// <summary>
    /// 橙魂扁框铺满屏宽，会盖住挂在房间 UI 上的 TP 条。
    /// 只在橙魂把框插到 UI 前面：立绘仍在框下，TP 条和手牌仍在框上，层级关系与其它魂一致。
    /// 其它魂把框放回房间末尾，方框本来就碰不到左侧 TP 条。
    /// </summary>
    private static void SyncArenaLayerForOrangeBox()
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        var room = NCombatRoom.Instance;
        var node = _arena.Node;
        if (room == null || node.GetParent() != room)
            return;

        if (!DanmakuOrangeSoulGameplay.IsActive)
        {
            MoveArenaToEnd(room, node);
            return;
        }

        Node? uiBranch = room.Ui;
        while (uiBranch != null && uiBranch.GetParent() != room)
            uiBranch = uiBranch.GetParent();

        if (uiBranch == null || uiBranch == node)
        {
            MoveArenaToEnd(room, node);
            return;
        }

        if (node.GetIndex() > uiBranch.GetIndex())
            room.MoveChildSafely(node, uiBranch.GetIndex());
    }

    private static void MoveArenaToEnd(Node room, Node arena)
    {
        var last = room.GetChildCount() - 1;
        if (last >= 0 && arena.GetIndex() != last)
            room.MoveChildSafely(arena, last);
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

    private static void SyncOverlayVisibility(string source)
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        var blocking = IsOverlayBlocking();
        string branch;

        if (blocking)
        {
            if (_arenaWantedVisible && (_arena.Node.Visible || !_hiddenForOverlay))
            {
                ApplyArenaVisible(false);
                _hiddenForOverlay = true;
                branch = "hide";
            }
            else
            {
                branch = "noop_blocked";
            }
        }
        else if (_hiddenForOverlay && _arenaWantedVisible)
        {
            _arena.ResetFrameVisualState();
            ApplyArenaVisible(true);
            _arena.SetSoulsInputEnabled(true);
            _hiddenForOverlay = false;
            branch = "restore";
        }
        else
        {
            branch = "noop";
        }

        // #region agent log
        AgentDebugLog("DanmakuArenaHost.SyncOverlayVisibility", "arena overlay sync", "A", new
        {
            runId = "post-fix",
            source,
            branch,
            blocking,
            mapOpen = NMapScreen.Instance?.IsOpen == true,
            capstoneInUse = NCapstoneContainer.Instance?.InUse == true,
            current = ActiveScreenContext.Instance.GetCurrentScreen()?.GetType().Name,
            nodeVisible = _arena.Node.Visible,
            wantedVisible = _arenaWantedVisible,
            hiddenForOverlay = _hiddenForOverlay,
        });
        // #endregion
    }

    private static void OnActiveScreenUpdated() => SyncOverlayVisibility("activeScreen");

    private static void OnCapstoneChanged() => SyncOverlayVisibility("capstone");

    private static void ApplyArenaVisible(bool visible)
    {
        if (_arena == null)
            return;

        _arena.Node.Visible = visible;
        if (visible)
        {
            DanmakuPhrogInfectionHost.OnArenaShowing(_arena);
            DanmakuBackgroundDarkener.Show(immediate: true);
        }
        else
        {
            _arena.SetSoulsInputEnabled(false);
            DanmakuBackgroundDarkener.Hide(immediate: true);
        }
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        if (DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            return;

        DanmakuCombatPerformance.Reset();
        Detach();
    }

    // #region agent log
    private static void AgentDebugLog(string location, string message, string hypothesisId, object data)
    {
        try
        {
            var payload = new Dictionary<string, object?>
            {
                ["sessionId"] = "5e587f",
                ["timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                ["location"] = location,
                ["message"] = message,
                ["hypothesisId"] = hypothesisId,
                ["data"] = data,
            };
            File.AppendAllText(@"D:\modding\debug-5e587f.log", JsonSerializer.Serialize(payload) + "\n");
        }
        catch
        {
            // ignore
        }
    }
    // #endregion
}
