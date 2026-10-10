using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;

namespace BBT_STR.Combat;

/// <summary>
/// 全员死亡时的全屏黑幕与演出层；灵魂与碎裂动画挂在此层之上。
/// </summary>
internal sealed class DanmakuDeathPresentationHost
{
    internal const int OverlayZIndex = 200;

    internal const int AnimationZIndex = 201;

    internal const int DecisionZIndex = 202;

    internal const int WhiteFadeZIndex = 203;

    internal Control Node { get; }

    private ColorRect _blackScreen = null!;

    private ColorRect _whiteFade = null!;

    private Control _animationLayer = null!;

    private static DanmakuDeathPresentationHost? _instance;

    private static ColorRect? _promotedWhiteFade;

    private DanmakuDeathPresentationHost(Control node) => Node = node;

    internal static bool IsHoldingWhiteCover => _promotedWhiteFade != null
        && GodotObject.IsInstanceValid(_promotedWhiteFade);

    internal static DanmakuDeathPresentationHost Instance => _instance!;

    internal static bool HasInstance =>
        _instance != null && GodotObject.IsInstanceValid(_instance.Node);

    internal static bool HasActiveBlackScreen =>
        _instance != null && GodotObject.IsInstanceValid(_instance.Node) && _instance._blackScreen.Visible;

    internal Control AnimationLayer => _animationLayer;

    internal static void Register()
    {
        if (_instance != null && GodotObject.IsInstanceValid(_instance.Node))
            return;

        CombatManager.Instance!.CombatEnded += OnCombatEnded;
    }

    internal static void EnsureAttached()
    {
        Register();

        if (_instance != null && GodotObject.IsInstanceValid(_instance.Node))
            return;

        var room = NCombatRoom.Instance;
        if (room == null)
            return;

        var node = new Control
        {
            Name = "DanmakuDeathPresentation",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ProcessMode = Godot.Node.ProcessModeEnum.Always,
            TopLevel = true,
            ZAsRelative = false,
            ZIndex = OverlayZIndex,
        };

        _instance = new DanmakuDeathPresentationHost(node);
        room.AddChildSafely(node);
        room.MoveChildSafely(node, room.GetChildCount() - 1);
        _instance.BuildUi();
        _instance.SyncToViewport();
        _instance.ListenForViewportResize();
    }

    internal static void ShowBlackScreen()
    {
        EnsureAttached();
        if (_instance == null)
            return;

        _instance._blackScreen.Visible = true;
        _instance.SyncToViewport();
    }

    internal static void HideBlackScreen()
    {
        if (_instance == null || !GodotObject.IsInstanceValid(_instance.Node))
            return;

        _instance._blackScreen.Visible = false;
        ClearAnimationLayer();
        DanmakuDeathDecisionPopup.Dismiss();
    }

    internal static void ClearAnimationLayer()
    {
        if (_instance == null || !GodotObject.IsInstanceValid(_instance.Node))
            return;

        foreach (var child in _instance._animationLayer.GetChildren())
        {
            if (GodotObject.IsInstanceValid(child))
                child.QueueFree();
        }
    }

    internal static void Detach()
    {
        if (_instance == null)
            return;

        if (GodotObject.IsInstanceValid(_instance.Node))
            _instance.Node.QueueFree();

        _instance = null;
    }

    /// <summary>将已满白幕挂到 NGame，避免战斗房间卸载时露出死亡画面。</summary>
    internal static void PromoteWhiteCoverToGame()
    {
        EnsureAttached();
        if (_instance == null)
            return;

        _instance._whiteFade.Visible = true;
        _instance._whiteFade.Modulate = Colors.White;
        _instance.SyncToViewport();

        var game = MegaCrit.Sts2.Core.Nodes.NGame.Instance;
        if (game == null)
            return;

        _promotedWhiteFade = _instance._whiteFade;
        _promotedWhiteFade.Reparent(game);
        game.MoveChild(_promotedWhiteFade, game.GetChildCount() - 1);
        _promotedWhiteFade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _promotedWhiteFade.MouseFilter = Control.MouseFilterEnum.Ignore;
        _promotedWhiteFade.ZIndex = 4096;
    }

    internal static void ReleaseWhiteCover()
    {
        if (_promotedWhiteFade != null && GodotObject.IsInstanceValid(_promotedWhiteFade))
            _promotedWhiteFade.QueueFree();

        _promotedWhiteFade = null;
        Detach();
    }

    internal static async Task PlayWhiteFadeAsync(float seconds)
    {
        EnsureAttached();
        if (_instance == null)
            return;

        await _instance.PlayWhiteFadeInternalAsync(seconds);
    }

    private async Task PlayWhiteFadeInternalAsync(float seconds)
    {
        _whiteFade.Visible = true;
        _whiteFade.Modulate = new Color(Colors.White, 0f);
        SyncToViewport();

        var elapsed = 0f;
        while (elapsed < seconds && GodotObject.IsInstanceValid(Node))
        {
            var alpha = Mathf.Clamp(elapsed / seconds, 0f, 1f);
            _whiteFade.Modulate = new Color(Colors.White, alpha);
            var delta = await Node.AwaitProcessFrame();
            elapsed += delta;
        }

        _whiteFade.Modulate = Colors.White;
    }

    private void BuildUi()
    {
        _blackScreen = new ColorRect
        {
            Name = "BlackScreen",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.Black,
            Visible = false,
        };
        Node.AddChildSafely(_blackScreen);

        _whiteFade = new ColorRect
        {
            Name = "WhiteFade",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = Colors.White,
            Visible = false,
            ZIndex = WhiteFadeZIndex,
        };
        Node.AddChildSafely(_whiteFade);

        _animationLayer = new Control
        {
            Name = "AnimationLayer",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = AnimationZIndex,
        };
        Node.AddChildSafely(_animationLayer);
    }

    private void SyncToViewport()
    {
        if (!Node.IsInsideTree())
            return;

        var viewport = Node.GetViewportRect().Size;
        if (viewport == Vector2.Zero)
            viewport = new Vector2(1920f, 1080f);

        Node.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        Node.Position = Vector2.Zero;
        Node.Size = viewport;
        _blackScreen.Position = Vector2.Zero;
        _blackScreen.Size = viewport;
        _whiteFade.Position = Vector2.Zero;
        _whiteFade.Size = viewport;
        _animationLayer.Position = Vector2.Zero;
        _animationLayer.Size = viewport;
    }

    private void ListenForViewportResize()
    {
        var viewport = Node.GetViewport();
        if (viewport == null)
            return;

        viewport.Connect(Viewport.SignalName.SizeChanged, Callable.From(SyncToViewport));
    }

    private static void OnCombatEnded(CombatRoom _)
    {
        if (DanmakuDeathGraceController.IsRetryInProgress || IsHoldingWhiteCover)
            return;

        if (DanmakuDeathHandler.IsAwaitingAllDeathDecision)
            return;

        Detach();
    }
}
