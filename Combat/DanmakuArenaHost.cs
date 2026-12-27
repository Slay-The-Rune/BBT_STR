using BBT_STR.Combat.Patterns;
using BBT_STR.Patches;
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
    // Overlay callbacks run outside the phase's async context. Remember whether
    // this frame owns a moving pivot instead of resetting it on resume.
    private static bool _stagePosesFrame;

    private static DanmakuTouchControls? _touchControls;

    internal static DanmakuTouchPad? TouchPad => _touchControls?.Pad;

    private static void CloseTouchControls()
    {
        _touchControls?.Close();
        _touchControls = null;
        DanmakuSettingsRegistration.ApplyPendingControls();
    }

    private static NCapstoneContainer? _boundCapstone;

    private static bool _screenHooked;

    /// <summary>弹幕阶段是否希望战斗框可见（与覆盖层临时压制无关）。</summary>
    private static bool _arenaWantedVisible;

    internal static bool HasOpenFrame => _arenaWantedVisible;

    /// <summary>因 Capstone / 地图等覆盖层打开而临时隐藏。</summary>
    private static bool _hiddenForOverlay;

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

    private static void Show(bool prepareFrameAppear, bool reveal, float splitFrameWidth)
    {
        if (!TryEnsureAttached())
            return;

        DanmakuCreatureHoverTipPatch.HideExisting();
        EnsureOverlayHooks();
        _arenaWantedVisible = true;
        _hiddenForOverlay = false;

        var config = DanmakuPhase.WorkOpenConfig ?? DanmakuArenaOpenConfig.Default;
        _stagePosesFrame = config.SoulInTransition;
        ApplyOpenConfig(config, splitFrameWidth);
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
            if (_arena.SplitSouls == null)
                _arena.PrepareSoulsHidden();
            DanmakuPhrogInfectionHost.OnArenaShowing(_arena);
            DanmakuBowlbugBiteBox.OnArenaShowing(_arena);
            DanmakuBowlbugHoneyGround.OnArenaShowing(_arena);
            DanmakuLouseWebGround.OnArenaShowing(_arena);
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
        var hasSplit = split != null;
        var sharedSpin = DanmakuPhase.WorkOpenConfig?.Layout == DanmakuArenaLayout.VantomSpin;
        var fillRoom = !hasSplit && WantsCelesteRoomBeforeReveal();
        var wideInk = hasSplit && DanmakuVantomInkArena.UsesDifficulty(DanmakuPhase.WorkOpenConfig, 1);
        var slamInk = hasSplit && DanmakuVantomInkArena.UsesDifficulty(DanmakuPhase.WorkOpenConfig, 2);
        var splitFrameWidth = wideInk ? DanmakuVantomInkArena.SplitFrameWidthPx : DanmakuSplitSoulSession.DefaultFrameWidth;
        Show(prepareFrameAppear: !hasSplit, reveal: !fillRoom, splitFrameWidth);
        if (Arena is not { } arena)
            return;

        CloseTouchControls();
        _touchControls = DanmakuTouchControls.Open(arena);
        _openingArena = arena;
        try
        {
            if (split != null)
            {
                var leftShift = wideInk ? DanmakuVantomInkArena.SplitLeftShiftPx : 0f;
                if (sharedSpin)
                    await split.EnterSharedAsync();
                else if (slamInk)
                    await split.EnterAsync(splitFrameWidth, 0f, DanmakuVantomInkSlamPattern.EntryFrames(arena));
                else
                    await split.EnterAsync(splitFrameWidth, leftShift);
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

                if (DanmakuPhase.WorkOpenConfig?.Unfold is { } unfold)
                {
                    await unfold(arena);
                    if (IsCurrentArena(arena) && _arenaWantedVisible && DanmakuPhase.WorkOpenConfig?.SoulInTransition != true)
                        await arena.PlaySoulAppearAsync();
                }
                else if (IsOverlayBlocking())
                    await arena.PlaySoulAppearAsync();
                else
                    await Task.WhenAll(arena.PlayFrameAppearAsync(), PlaySoulAfterStaggerAsync());
            }

            if (IsCurrentArena(arena) && _arenaWantedVisible && split?.DeathPlayback == null)
            {
                DanmakuBowlbugBiteBox.ApplyGameplayToArena(arena);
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

    private static bool WantsCelesteRoomBeforeReveal() =>
        DanmakuPhase.WorkOpenConfig?.InstantCeleste == true;

    internal static void Hide()
    {
        if (!DanmakuPhase.CanAccessArena)
            return;

        CloseTouchControls();
        _openingArena = null;
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;
        _stagePosesFrame = false;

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

        CloseTouchControls();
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
            if (split != null)
                await split.ParkAsync();
            else if (DanmakuPhase.WorkOpenConfig?.Fold is { } fold)
            {
                if (DanmakuPhase.WorkOpenConfig?.SoulInTransition != true)
                    await arena.PlaySoulDisappearAsync();
                if (IsCurrentArena(arena) && !_arenaWantedVisible)
                    await fold(arena);
            }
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
            if (split == null && IsCurrentArena(arena) && !_arenaWantedVisible)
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

    /// <summary>只读取所属阶段已选定的配置，不再消费进程级尺寸或魂模式请求。</summary>
    private static void ApplyOpenConfig(DanmakuArenaOpenConfig config, float splitFrameWidth)
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node))
            return;

        if (_arena.SplitSouls != null)
        {
            if (config.Layout != DanmakuArenaLayout.VantomSpin)
                config = DanmakuArenaOpenConfig.Custom(DanmakuSplitSoulSession.ComputeOuterSize(splitFrameWidth));
            config = config with { SoulColor = DanmakuSoulColor.Red };
            DanmakuArenaOpenSetup.Activate(config);
        }

        DanmakuArenaOpenLayout.Apply(_arena, config);
    }

    internal static void Detach()
    {
        BindCapstone(null);
        DanmakuBackgroundDarkener.Detach();
        DetachArena();
    }

    private static void DetachArena()
    {
        CloseTouchControls();
        if (_arena is not { } arena)
            return;

        _arena = null;
        _openingArena = null;
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;

        DanmakuTimeStopController.OnArenaDetached(arena);
        DanmakuBowlbugBiteBox.OnArenaDetached(arena);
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
        DanmakuHitboxDebug.OnArenaAttached();

        return IsCurrentArena(_arena);
    }

    /// <summary>
    /// 回合中途换成橙魂扁框（仪式兽被撞开那一下）。尺寸、下移和层级与开框时的橙魂分支一致，立即生效；
    /// 要动画就先用 <see cref="DanmakuArena.SetTweenFrame"/> 补到目标尺寸和位置再调这里收尾。
    /// 调用前应已经把魂色切成橙魂。
    /// </summary>
    internal static void ExpandToOrangeFrame()
    {
        if (_arena == null || !GodotObject.IsInstanceValid(_arena.Node)
            || !DanmakuPhase.TryTransitionToOrange())
            return;

        _arena.ResetLayoutOffset();
        _arena.ClearFrameOverrides();
        _arena.SetOrangeFrame(true);
        _arena.SetOuterSize(_arena.ComputeOrangeSoulOuterSize());
        _arena.ApplyOrangeSoulDownOffset();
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
            if (!opening && !_stagePosesFrame)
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
        _touchControls?.RefreshVisibility();
        if (visible)
        {
            DanmakuPhrogInfectionHost.OnArenaShowing(_arena);
            DanmakuBowlbugBiteBox.OnArenaShowing(_arena);
            DanmakuBowlbugHoneyGround.OnArenaShowing(_arena);
            DanmakuLouseWebGround.OnArenaShowing(_arena);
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
        DanmakuBowlbugHoneyGround.ClearCombat(room.CombatState);
        DanmakuLouseWebGround.ClearCombat(room.CombatState);
        if (!DanmakuCombatGate.WasDanmakuCombat(room))
            return;

        if (DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            return;

        DanmakuCombatPerformance.Reset();
        Detach();
    }
}
