using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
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
    private static NCombatRoom? _room;

    private static NCapstoneContainer? _capstone;
    private static ActiveScreenContext? _screen;

    /// <summary>弹幕阶段是否希望战斗框可见（与覆盖层临时压制无关）。</summary>
    private static bool _arenaWantedVisible;

    /// <summary>因 Capstone / 地图等覆盖层打开而临时隐藏。</summary>
    private static bool _hiddenForOverlay;
    private static bool _soulsReady;

    private static Vector2? _pendingOuterSize;

    private static bool _pendingAllowThinHeight;

    private static Vector2? _pendingLayoutOffset;

    /// <summary>离场动画把框藏起来、布局也复位之后再跑。大啃在这里才拆掉啃过的多边形。</summary>
    internal static void RunAfterFrameHidden(Action action)
    {
        if (Arena is { } arena)
            arena.AfterFrameHidden.Add(action);
        else
            action();
    }

    private static void FlushAfterFrameHidden(DanmakuArena arena)
    {
        var actions = arena.AfterFrameHidden.ToArray();
        arena.AfterFrameHidden.Clear();
        foreach (var action in actions)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[Arena] after-frame cleanup failed: {ex}");
            }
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
    internal static bool AreSoulsReady => _soulsReady && Arena != null;

    private static DanmakuArena? GetValidArena() =>
        DanmakuPhase.CanUseCurrentArena && _arena is { } arena && Owns(arena) ? arena : null;

    private static bool Owns(DanmakuArena arena) =>
        ReferenceEquals(_arena, arena) && _room != null && ReferenceEquals(_room, NCombatRoom.Instance)
        && GodotObject.IsInstanceValid(arena.Node) && !arena.Node.IsQueuedForDeletion();

    internal static void ResetSouls()
    {
        if (_arena != null && GodotObject.IsInstanceValid(_arena.Node))
            _arena.ResetSouls();
    }

    private static DanmakuArena? Show(bool reveal)
    {
        EnsureOverlayHooks();

        if (!TryEnsureAttached())
            return null;

        _arenaWantedVisible = true;
        _hiddenForOverlay = false;
        _soulsReady = false;

        ApplyOuterSizeForUpcomingPattern();
        _arena!.SyncLayoutToViewport();

        if (_arena.BulletField != null && GodotObject.IsInstanceValid(_arena.BulletField.Node))
            _arena.BulletField.ForceEndSimulation();

        if (!IsOverlayBlocking())
        {
            _arena.PrepareFrameAppearVisualState();
            if (reveal)
                _arena.Node.Visible = true;
            _arena.PrepareSoulsHidden();
            DanmakuPhrogInfectionHost.OnArenaShowing(_arena);
            DanmakuBackgroundDarkener.Show();
        }
        else
        {
            _hiddenForOverlay = true;
            DanmakuBackgroundDarkener.Hide(immediate: true);
        }

        return _arena;
    }

    internal static async Task ShowWithSoulAppearAsync()
    {
        var fillRoom = WantsCelesteRoomBeforeReveal();
        var arena = Show(reveal: !fillRoom);
        if (arena == null)
            return;

        if (!arena.Node.IsInsideTree() && _room is { } room)
            await room.AwaitProcessFrame(DanmakuPhase.MoveCancellation);
        if (!Owns(arena) || !arena.Node.IsInsideTree())
            return;
        arena.SyncLayoutToViewport();

        if (fillRoom && !IsOverlayBlocking())
        {
            DanmakuCelesteAssets.Preload();
            arena.BindSoulsToPlayers();
            DanmakuCelesteRoomHost.TryCreate(arena);
            if (Owns(arena))
                arena.Node.Visible = true;
        }

        if (!IsOverlayBlocking())
        {
            var frameTask = arena.PlayFrameAppearAsync();
            try
            {
                await arena.DelayTransitionStaggerAsync();
                if (Owns(arena) && _arenaWantedVisible)
                    await arena.PlaySoulAppearAsync(animate: !IsOverlayBlocking());
            }
            finally
            {
                await frameTask;
            }
        }
        else
        {
            await arena.PlaySoulAppearAsync(animate: false);
        }

        if (!Owns(arena) || !_arenaWantedVisible)
            return;

        _soulsReady = true;
        DanmakuTimeStopController.OnArenaReady();
        if (!IsOverlayBlocking())
            arena.SetSoulsInputEnabled(true);
    }

    /// <summary>蔚蓝地图回合：框转出来之前就把房间和出生点装好，避免先看到空心黑框。</summary>
    private static bool WantsCelesteRoomBeforeReveal()
    {
        if (DanmakuCelesteMapPattern.InstantSpawn)
            return true;

        return DanmakuDebugOverride.TryPeekConsumed(out var patternId, out _)
            && DanmakuCelesteMapPattern.IsMapPattern(patternId);
    }

    internal static Task HideWithSoulDisappearAsync()
    {
        var arena = Arena;
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;
        _soulsReady = false;
        if (arena == null)
            return Task.CompletedTask;

        arena.SetSoulsInputEnabled(false);
        DanmakuBackgroundDarkener.Hide();

        return PlayDisappearVisualsAsync(arena);
    }

    private static async Task PlayDisappearVisualsAsync(DanmakuArena arena)
    {
        try
        {
            if (!IsOverlayBlocking())
            {
                var soulTask = arena.PlaySoulDisappearAsync();
                try
                {
                    await arena.DelayTransitionStaggerAsync();
                    if (Owns(arena))
                        await arena.PlayFrameDisappearAsync();
                }
                finally
                {
                    await soulTask;
                }
                return;
            }

            arena.SetAllSoulsVisible(false);
        }
        finally
        {
            if (Owns(arena))
            {
                arena.Node.Visible = false;
                arena.ResetLayoutOffset();
                arena.ResetOuterSize();
            }

            FlushAfterFrameHidden(arena);
        }
    }

    /// <summary>开框前指定外框尺寸（蛮兽扁框等）；<see cref="Show"/> 时消费。</summary>
    internal static void RequestOuterSize(
        Vector2 size,
        bool allowThinHeight = false,
        Vector2? layoutOffset = null)
    {
        _pendingOuterSize = size;
        _pendingAllowThinHeight = allowThinHeight;
        _pendingLayoutOffset = layoutOffset;
    }

    internal static void ClearRequestedOuterSize()
    {
        _pendingOuterSize = null;
        _pendingAllowThinHeight = false;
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

        if (DanmakuVantomInkArena.TryApplyPending(_arena))
        {
            ClearRequestedOuterSize();
            return;
        }

        if (_pendingOuterSize is Vector2 pending)
        {
            var extra = _pendingLayoutOffset;
            _arena.SetOuterSize(pending, _pendingAllowThinHeight);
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
        DanmakuPhase.Cancel();
        DanmakuTimeStopController.ClearPhase();
        DanmakuBackgroundDarkener.Detach();
        ClearRequestedOuterSize();
        ReleaseAttachment();
    }

    internal static void ForceHide(DanmakuArena arena)
    {
        if (ReferenceEquals(_arena, arena))
            ReleaseAttachment();
    }

    private static void ReleaseAttachment()
    {
        if (GodotObject.IsInstanceValid(_room))
            _room!.TreeExiting -= Detach;
        _room = null;
        _arenaWantedVisible = false;
        _hiddenForOverlay = false;
        _soulsReady = false;
        if (_arena is not { } arena)
            return;

        _arena = null;
        arena.SetSoulsInputEnabled(false);
        DanmakuInvulnerability.Clear();
        arena.BulletField.ForceEndSimulation();
        FlushAfterFrameHidden(arena);
        arena.DiscardTransitionVisuals();
        if (GodotObject.IsInstanceValid(arena.Node))
        {
            DanmakuArenaShift.Reset(arena);
            arena.Node.QueueFree();
        }

        DanmakuHitboxDebug.OnArenaDetached();
    }

    private static bool TryEnsureAttached()
    {
        var room = NCombatRoom.Instance;
        if (room == null)
            return false;

        if (_arena is { } arena && Owns(arena))
            return true;

        ReleaseAttachment();
        _room = room;
        room.TreeExiting += Detach;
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

    private static void EnsureOverlayHooks()
    {
        EnsureCapstoneHook();
        EnsureScreenContextHook();
    }

    private static void EnsureCapstoneHook()
    {
        var capstone = NCapstoneContainer.Instance;
        if (ReferenceEquals(capstone, _capstone))
            return;

        if (GodotObject.IsInstanceValid(_capstone))
            _capstone!.Changed -= SyncOverlayVisibility;
        _capstone = capstone;
        if (_capstone != null)
            _capstone.Changed += SyncOverlayVisibility;
    }

    private static void EnsureScreenContextHook()
    {
        var screen = ActiveScreenContext.Instance;
        if (ReferenceEquals(_screen, screen))
            return;

        if (_screen != null)
            _screen.Updated -= SyncOverlayVisibility;
        _screen = screen;
        _screen.Updated += SyncOverlayVisibility;
    }

    internal static bool IsOverlayBlocking() =>
        NCapstoneContainer.Instance?.InUse == true
        || NMapScreen.Instance?.IsOpen == true;

    private static void SyncOverlayVisibility()
    {
        if (Arena is not { } arena)
            return;

        if (IsOverlayBlocking())
        {
            if (arena.Node.Visible || (_arenaWantedVisible && !_hiddenForOverlay))
            {
                ApplyArenaVisible(false);
                _hiddenForOverlay = _arenaWantedVisible;
            }
            arena.SetAllSoulsVisible(false);
        }
        else if (_hiddenForOverlay && _arenaWantedVisible)
        {
            if (!arena.IsFrameAnimating)
                arena.ResetFrameVisualState();
            ApplyArenaVisible(true);
            DanmakuSoulVisibility.ApplyToArena(arena);
            if (_soulsReady && !DanmakuDeathHandler.IsAwaitingAllDeathDecision)
                arena.SetSoulsInputEnabled(true);
            _hiddenForOverlay = false;
        }
    }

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

        Detach();
    }
}
