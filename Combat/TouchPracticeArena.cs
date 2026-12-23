using Godot;

namespace BBT_STR.Combat;

internal sealed partial class SoulSimulation
{
    internal required DanmakuArena Arena { get; init; }
    internal required DanmakuSoul Soul { get; init; }
    internal required DanmakuTouchPad Pad { get; init; }
    internal required TextureRect PracticeView { get; init; }
    internal required DanmakuSoulColor Color { get; init; }
    internal static DanmakuArena? CurrentArena => Practice?.Arena ?? DanmakuArenaHost.Arena;
}

/// <summary>Render the combat controllers in their own viewport. The editor drives
/// the frame explicitly and never registers it with the battle or network.</summary>
internal sealed class TouchPracticeArena : IDisposable
{
    private readonly SubViewport _view = new()
    {
        Disable3D = true, TransparentBg = true, GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible,
        ProcessMode = Godot.Node.ProcessModeEnum.Always,
    };
    internal TextureRect Node { get; } = new()
    {
        Name = "PracticeView", MouseFilter = Control.MouseFilterEnum.Ignore,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
    };

    private SoulSimulation? _session;
    private TouchMode _mode;

    internal TouchPracticeArena()
    {
        Node.AddChild(_view);
        Node.Texture = _view.GetTexture();
    }

    private static DanmakuArenaOpenConfig Opening(TouchMode mode) => mode switch
    {
        TouchMode.Blue => new() { SoulColor = DanmakuSoulColor.Blue, Layout = DanmakuArenaLayout.BlueTest },
        TouchMode.Orange => DanmakuArenaOpenSetup.Orange(),
        TouchMode.Split => DanmakuArenaOpenConfig.Custom(DanmakuSplitSoulSession.OuterSize)
            with { SoulColor = DanmakuSoulColor.Red },
        TouchMode.Green => new() { SoulColor = DanmakuSoulColor.Green },
        TouchMode.Purple => new() { SoulColor = DanmakuSoulColor.Purple },
        TouchMode.Yellow => new() { SoulColor = DanmakuSoulColor.Yellow },
        TouchMode.Cyan => new() { SoulColor = DanmakuSoulColor.Cyan },
        _ => new() { SoulColor = DanmakuSoulColor.Red },
    };

    internal void Reset(DanmakuTouchPad pad)
    {
        var layout = pad.Layout;
        if (layout.Scale <= 0) return;
        var mode = layout.Scheme.Mode;
        var config = Opening(mode);
        var rebuild = _session == null || _mode != mode;
        if (rebuild)
        {
            if (_session != null)
            {
                StopLoops();
                var old = _session.Arena.Node;
                _view.RemoveChild(old);
                old.QueueFree();
            }
            _mode = mode;
            _session = new SoulSimulation
            {
                Arena = DanmakuArena.CreateFrame(), Soul = DanmakuSoul.Create(),
                Pad = pad, Color = config.SoulColor!.Value, PracticeView = Node,
            };
            _view.AddChild(_session.Arena.Node);
        }

        var session = _session!;
        using var scope = session.Enter();
        var arena = session.Arena;
        var soul = session.Soul;
        // Compute dimensions at the real viewport size before fitting the entire
        // result between the editor toolbar and the touch controls.
        _view.Size = (Vector2I)Node.GetViewportRect().Size.Round();
        DanmakuArenaOpenLayout.Apply(arena, config);
        // The cyan counter and blade can extend past the glass. Reserve that space
        // in the isolated viewport while keeping the playfield centered on screen.
        var margin = mode == TouchMode.Cyan ? new Vector2(56, 72) : Vector2.Zero;
        var extent = arena.OuterSize + margin * 2;
        _view.Size = (Vector2I)extent.Ceil();
        arena.Node.Position = margin;
        arena.Node.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        var scale = Mathf.Min(layout.Scale, Mathf.Min(
            (layout.Area.Size.X - 100 * layout.Scale) / extent.X,
            (layout.Area.Size.Y - 560 * layout.Scale) / extent.Y));
        Node.Size = (extent * scale).Round();
        Node.Position = (layout.Area.GetCenter() - Node.Size / 2 - Vector2.Down * (30 * layout.Scale)).Round();

        if (rebuild) arena.AttachPracticeSoul(soul);
        switch (mode)
        {
            case TouchMode.Blue:
                DanmakuBlueSoulGameplay.Reset();
                soul.SetPhysicsDucking(false);
                break;
            case TouchMode.Orange:
                DanmakuOrangeSoulGameplay.Reset();
                break;
            case TouchMode.Cyan:
                DanmakuCyanSoulGameplay.Reset();
                break;
            case TouchMode.Yellow:
                DanmakuYellowSoulGameplay.Reset();
                break;
            case TouchMode.Purple:
                DanmakuPurpleSoulGameplay.Reset();
                DanmakuPurpleSoulGameplay.SetMode(DanmakuPurpleSoulMode.Rails);
                break;
            case TouchMode.Green:
                DanmakuGreenSoulGameplay.OnPhaseEntered();
                break;
            case TouchMode.Split:
                if (rebuild) DanmakuSplitSoulSession.AttachPracticePair(arena, soul);
                else DanmakuSplitSoulSession.ResetPracticePair(soul);
                return;
        }
        soul.ResetToCenter();
        soul.StampActiveSoulColor();
        if (mode == TouchMode.Cyan) Patterns.SeapunkPattern.Practice(arena, soul);
        if (mode == TouchMode.Orange) DanmakuOrangeSoulGameplay.PlaceLogicPosition(soul);
        soul.TickLocalControls(0, Time.GetTicksMsec());
    }

    internal void Tick(float dt)
    {
        if (_session is not { } session) return;
        using var scope = session.Enter();
        if (DanmakuTimeStopController.IsActive)
            DanmakuTimeStopController.Advance(session.Arena, dt);
        else
        {
            if (session.Color == DanmakuSoulColor.Cyan)
            {
                var scale = DanmakuCyanSoulGameplay.ImpactScale();
                if (scale == 0) return;
                dt *= scale;
            }
            session.Soul.TickLocalControls(dt, Time.GetTicksMsec());
            if (session.Color == DanmakuSoulColor.Cyan)
                DanmakuCyanSoulGameplay.Cuts?.TickTail(dt);
        }
        if (session.Color == DanmakuSoulColor.Green)
            DanmakuGreenSoulGameplay.TickShield(session.Soul, dt);
    }

    public void Dispose()
    {
        StopLoops();
        _session = null;
    }

    private void StopLoops()
    {
        if (_session == null) return;
        using var scope = _session.Enter();
        if (_session.Color == DanmakuSoulColor.Cyan) DanmakuCyanSoulGameplay.Reset();
        DanmakuYellowSoulSounds.StopChargeBed();
        DanmakuOrangeSoulSounds.StopChargeLoop();
    }
}
