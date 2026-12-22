using BBT_STR.Combat.Patterns;
using Godot;
using MegaCrit.Sts2.Core.Combat;

namespace BBT_STR.Combat;

/// <summary>
/// 多人弹幕阶段：本地切换其他玩家 soul 显隐；可见时应用设置中的透明度（0–10）。
/// </summary>
internal static class DanmakuSoulVisibility
{
    private static bool _hideOtherSouls;

    private static bool _active;

    private static DanmakuArena? _arena;

    private static bool _toggleKeyWasDown;

    private static Callable? _processFrameCallable;

    internal static void Register()
    {
        CombatManager.Instance!.CombatEnded += _ => End();
    }

    internal static void Begin(DanmakuArena arena)
    {
        _arena = arena;
        _active = true;
        _toggleKeyWasDown = false;
        SetFrameSignalConnected(true);
        ApplyToArena(arena);
    }

    internal static void End()
    {
        _active = false;
        _arena = null;
        _hideOtherSouls = false;
        _toggleKeyWasDown = false;
        SetFrameSignalConnected(false);
    }

    internal static void ApplyToArena(DanmakuArena arena)
    {
        if (!GodotObject.IsInstanceValid(arena.Node))
        {
            End();
            return;
        }

        var remoteAlpha = DanmakuInput.GetMultiplayerSoulAlpha();
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            if (!DanmakuGreenSoulTurn.ShouldAppear(soul) || DanmakuCelesteMapPattern.InstantSpawn)
            {
                soul.SetSoulVisible(false);
                continue;
            }

            if (soul.IsBoundToLocalPlayer())
            {
                soul.SetSoulVisible(true);
                soul.SetDisplayOpacity(1f);
                continue;
            }

            if (DanmakuGreenSoulTurn.IsSoloPhase)
            {
                soul.SetSoulVisible(true);
                soul.SetDisplayOpacity(1f);
                continue;
            }

            if (_hideOtherSouls || remoteAlpha <= 0f
                || DanmakuCelesteRoomHost.Active?.Hunt?.InCameraRoom(soul) == false)
            {
                soul.SetSoulVisible(false);
                continue;
            }

            soul.SetSoulVisible(true);
            soul.SetDisplayOpacity(remoteAlpha);
        }
    }

    private static void OnProcessFrameSignal()
    {
        if (!_active || _arena == null)
            return;

        if (!GodotObject.IsInstanceValid(_arena.Node))
        {
            End();
            return;
        }

        // 当前框使用开框时的透明度，暂停菜单保存的设置从下次开框生效。
        ApplyToArena(_arena);

        var down = DanmakuInput.IsToggleSoulsHeld();
        if (StrControlsPanel.IsOpen || DanmakuArenaHost.IsOverlayBlocking())
        {
            _toggleKeyWasDown = down;
            return;
        }
        if (!down)
        {
            _toggleKeyWasDown = false;
            return;
        }

        if (_toggleKeyWasDown)
            return;

        _toggleKeyWasDown = true;
        _hideOtherSouls = !_hideOtherSouls;
        ApplyToArena(_arena);
    }

    private static void SetFrameSignalConnected(bool connected)
    {
        var tree = Engine.GetMainLoop() as SceneTree;
        if (tree == null)
            return;

        _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

        if (connected)
        {
            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
            return;
        }

        if (tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            tree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }
}
