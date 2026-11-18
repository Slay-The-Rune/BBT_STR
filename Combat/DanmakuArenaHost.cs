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

    private static DanmakuArena? _openingArena;

    private static NCapstoneContainer? _boundCapstone;

    private static bool _screenHooked;

    /// <summary>弹幕阶段是否希望战斗框可见（与覆盖层临时压制无关）。</summary>
    private static bool _arenaWantedVisible;

    /// <summary>因 Capstone / 地图等覆盖层打开而临时隐藏。</summary>
    private static bool _hiddenForOverlay;

    private static Vector2? _pendingOuterSize;

    private static bool _pendingAllowThinHeight;

    private static bool _pendingAllowTight;

    private static Vector2? _pendingLayoutOffset;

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

    private static DanmakuArena? GetValidArena() =>
        _arena is { } arena && IsCurrentArena(arena) ? arena : null;

    internal static bool IsCurrentArena(DanmakuArena arena) =>
        DanmakuPhase.CanAccessArena && IsAttachedArena(arena);

    internal static bool IsAttachedArena(DanmakuArena arena) =>
        ReferenceEquals(_arena, arena)
        && NCombatRoom.Instance is { } room && GodotObject.IsInstanceValid(room)
        && room.IsInsideTree() && !room.IsQueuedForDeletion()
        && GodotObject.IsInstanceValid(arena.Node) && arena.Node.IsInsideTree()
        && !arena.Node.IsQueuedForDeletion() && ReferenceEquals(arena.Node.GetParent(), room);

    internal static bool IsArenaOpen(DanmakuArena arena) => _arenaWantedVisible && IsCurrentArena(arena);

    internal static void ResetSouls() => Arena?.ResetSouls();

    private static void Show(bool prepareFrameAppear, bool reveal)
    {
        if (!TryEnsureAttached())
            return;

        EnsureOverlayHooks();
        _arenaWantedVisible = true;
        _hiddenForOverlay = false;

        ApplyOuterSizeForUpcomingPattern();
        _arena!.SyncLayoutToViewport();
        SyncArenaLayerForOrangeBox();

        if (_arena.BulletField != null && GodotObject.IsInstanceValid(_arena.BulletField.Node))
            _arena.BulletField.ForceEndSimulation();

        var blocking = IsOverlayBlocking();
        _arena.SplitSouls?.SetOverlayBlocked(blocking);
        if (!blocking)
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
            ApplyArenaVisible(false);
        }
    }

    internal static async Task ShowWithSoulAppearAsync()
    {
        DanmakuPhase.ThrowIfWorkCancelled();
        var split = Arena?.SplitSouls;
        var hasSplit = split?.PersistsBetweenRounds == true;
        var fillRoom = !hasSplit && WantsCelesteRoomBeforeReveal();
        Show(prepareFrameAppear: !hasSplit, reveal: !fillRoom);
        if (Arena is not { } arena)
            return;

        _openingArena = arena;
        try
        {
            if (hasSplit)
            {
                await split!.EnterAsync();
            }
            else
            {
                if (fillRoom && !IsOverlayBlocking())
                {
                    DanmakuCelesteAssets.Preload();
                    arena.BindSoulsToPlayers();
                    DanmakuCelesteRoomHost.TryCreate(arena);
                    if (IsCurrentArena(arena))
                        arena.Node.Visible = true;
                }

                if (!IsCurrentArena(arena))
                    return;

                if (IsOverlayBlocking())
                    await arena.PlaySoulAppearAsync();
                else
                    await Task.WhenAll(arena.PlayFrameAppearAsync(), PlaySoulAfterStaggerAsync());
            }

            if (IsCurrentArena(arena) && _arenaWantedVisible && split?.DeathPlayback == null)
            {
                DanmakuTimeStopController.OnArenaReady(arena);
                if (!IsOverlayBlocking())
                    arena.SetSoulsInputEnabled(true);
            }
        }
        catch (OperationCanceledException) when (!IsCurrentArena(arena))
        {
            // 房间卸载会中断旧场地的帧等待。
        }
        finally
        {
            if (DanmakuPhase.CanAccessArena && ReferenceEquals(_openingArena, arena))
                _openingArena = null;
        }

        async Task PlaySoulAfterStaggerAsync()
        {
            await arena.DelayTransitionStaggerAsync();
            if (IsCurrentArena(arena) && _arenaWantedVisible)
                await arena.PlaySoulAppearAsync();
        }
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
        if (!DanmakuPhase.CanAccessArena)
            return;

        _openingArena = null;
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;

        if (Arena is not { } arena)
            return;

        ApplyArenaVisible(false);
        arena.ResetFrameVisualState();
        arena.SetAllSoulsVisible(false);
        arena.FlushFrameHiddenCallbacks();
    }

    internal static Task HideWithSoulDisappearAsync()
    {
        TaskHelper.RunSafely(HideWithSoulDisappearAndAwaitAsync());
        return Task.CompletedTask;
    }

    internal static Task HideWithSoulDisappearAndAwaitAsync()
    {
        if (Arena is not { } arena || !_arenaWantedVisible)
        {
            Hide();
            return Task.CompletedTask;
        }

        arena.SetSoulsInputEnabled(false);
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;
        DanmakuBackgroundDarkener.Hide();

        return PlayDisappearVisualsAsync(arena);
    }

    private static async Task PlayDisappearVisualsAsync(DanmakuArena arena)
    {
        var split = arena.SplitSouls;
        try
        {
            if (split?.PersistsBetweenRounds == true)
                await split.ParkAsync();
            else if (IsOverlayBlocking())
                await arena.PlaySoulDisappearAsync();
            else
                await Task.WhenAll(arena.PlaySoulDisappearAsync(), PlayFrameAfterStaggerAsync());
        }
        catch (OperationCanceledException) when (!IsCurrentArena(arena))
        {
            // 场地卸载时清理当前场地的退场回调。
        }
        finally
        {
            if (split?.PersistsBetweenRounds != true && IsCurrentArena(arena) && !_arenaWantedVisible)
            {
                arena.ResetLayoutOffset();
                arena.ResetOuterSize();
            }

            if (DanmakuPhase.CanAccessArena)
                arena.FlushFrameHiddenCallbacks();
        }

        async Task PlayFrameAfterStaggerAsync()
        {
            await arena.DelayTransitionStaggerAsync();
            if (IsCurrentArena(arena) && !_arenaWantedVisible)
                await arena.PlayFrameDisappearAsync();
        }
    }

    /// <summary>开框前指定外框尺寸（蛮兽扁框等）；<see cref="Show"/> 时消费。</summary>
    internal static void RequestOuterSize(
        Vector2 size,
        bool allowThinHeight = false,
        Vector2? layoutOffset = null,
        bool allowTight = false)
    {
        if (!DanmakuPhase.CanAccessArena)
            return;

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
        BindCapstone(null);
        DanmakuBackgroundDarkener.Detach();
        DetachArena();
        ClearRequestedOuterSize();
    }

    private static void DetachArena()
    {
        if (_arena is not { } arena)
            return;

        _arena = null;
        _openingArena = null;
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;

        DanmakuTimeStopController.OnArenaDetached(arena);
        arena.SetSoulsInputEnabled(false);
        arena.SplitSouls?.Dispose();
        DanmakuInvulnerability.Clear();
        arena.FlushFrameHiddenCallbacks();
        arena.FreeTransitionSouls();

        if (GodotObject.IsInstanceValid(arena.Node))
        {
            DanmakuArenaShift.Reset(arena);
            arena.Node.QueueFree();
        }

        DanmakuHitboxDebug.OnArenaDetached();
    }

    private static bool TryEnsureAttached()
    {
        if (NCombatRoom.Instance is not { } room || !GodotObject.IsInstanceValid(room)
            || !room.IsInsideTree() || room.IsQueuedForDeletion())
            return false;

        if (Arena != null)
            return true;

        DetachArena();
        _arena = DanmakuArena.Create();
        _arena.Node.Visible = false;
        // 必须 ≤0：绝对 Z>0 会画在 GlobalUi/TopBar（z=0）之上，框外弹幕会盖住顶栏。
        _arena.Node.ZIndex = 0;
        room.AddChildSafely(_arena.Node);
        room.MoveChildSafely(_arena.Node, room.GetChildCount() - 1);
        _arena.SyncLayoutToViewport();
        _arena.ListenForViewportResize();

        return IsCurrentArena(_arena);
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
        BindCapstone(NCapstoneContainer.Instance);
        EnsureScreenContextHook();
    }

    private static void BindCapstone(NCapstoneContainer? capstone)
    {
        if (ReferenceEquals(_boundCapstone, capstone))
            return;

        if (GodotObject.IsInstanceValid(_boundCapstone))
            _boundCapstone!.Changed -= OnCapstoneChanged;
        _boundCapstone = capstone;
        if (capstone != null)
            capstone.Changed += OnCapstoneChanged;
    }

    private static void EnsureScreenContextHook()
    {
        if (_screenHooked)
            return;

        ActiveScreenContext.Instance.Updated += OnActiveScreenUpdated;
        _screenHooked = true;
    }

    internal static bool IsOverlayBlocking() =>
        NCapstoneContainer.Instance?.InUse == true
        || NMapScreen.Instance?.IsOpen == true;

    private static void SyncOverlayVisibility()
    {
        if (Arena is not { } arena)
            return;

        var blocking = IsOverlayBlocking();
        arena.SplitSouls?.SetOverlayBlocked(blocking);
        if (blocking)
        {
            if (_arenaWantedVisible && (arena.Node.Visible || !_hiddenForOverlay))
            {
                ApplyArenaVisible(false);
                _hiddenForOverlay = true;
            }
        }
        else if (_hiddenForOverlay && _arenaWantedVisible)
        {
            var opening = ReferenceEquals(_openingArena, arena);
            if (!opening)
                arena.ResetFrameVisualState();
            ApplyArenaVisible(true);
            if (!opening)
                arena.SetSoulsInputEnabled(true);
            _hiddenForOverlay = false;
        }
    }

    private static void OnActiveScreenUpdated() => SyncOverlayVisibility();

    private static void OnCapstoneChanged() => SyncOverlayVisibility();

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
}
