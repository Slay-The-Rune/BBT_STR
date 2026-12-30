using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

internal sealed partial class DanmakuArena
{
    internal const float FrameTransitionDurationSeconds = 0.5f;

    internal const float FrameMinScale = 0.12f;

    internal const float FrameAfterimageSpawnIntervalSeconds = 0.018f;

    internal const float FrameAfterimageFadeSeconds = 0.22f;

    internal const float TransitionStaggerSeconds = 0.02f;

    private readonly List<FrameAfterimageFade> _frameAfterimages = [];

    private float _frameAfterimageSpawnCooldown;

    private bool _isFrameAnimating;

    // A shattered frame already played its exit. Never materialize an intact afterimage.
    internal bool FrameShattered { get; set; }

    internal bool IsFrameAnimating => _isFrameAnimating;

    internal void PrepareFrameAppearVisualState()
    {
        FrameShattered = false;
        Node.Modulate = Colors.White;
        Node.PivotOffset = Node.Size * 0.5f;
        Node.Scale = Vector2.One * FrameMinScale;
        Node.Rotation = -Mathf.Tau;
    }

    internal void ResetFrameVisualState()
    {
        Node.PivotOffset = Vector2.Zero;
        Node.Scale = Vector2.One;
        Node.Rotation = 0f;
        Node.Modulate = Colors.White;
    }

    internal async Task DelayTransitionStaggerAsync()
    {
        var elapsed = 0f;
        while (elapsed < TransitionStaggerSeconds)
        {
            var delta = await AwaitTransitionFrameAsync();
            elapsed += delta;
        }
    }

    private async Task<float> AwaitTransitionFrameAsync()
    {
        DanmakuPhase.ThrowIfWorkCancelled();
        if (!DanmakuArenaHost.IsCurrentArena(this))
            throw new OperationCanceledException();
        var delta = await Node.AwaitProcessFrame();
        DanmakuPhase.ThrowIfWorkCancelled();
        if (!DanmakuArenaHost.IsCurrentArena(this))
            throw new OperationCanceledException();
        // Soul flight and its frame share a phase-local transition clock.
        return delta * (DanmakuPhase.WorkOpenConfig?.TransitionSpeed ?? 1f);
    }

    internal async Task PlayFrameAppearAsync()
    {
        PrepareFrameAppearVisualState();
        await PlayFrameTransitionAsync(isAppear: true);
    }

    internal async Task PlayFrameDisappearAsync()
    {
        if (FrameShattered)
        {
            Node.Visible = false;
            ResetFrameVisualState();
            return;
        }
        await PlayFrameTransitionAsync(isAppear: false);
    }

    private async Task PlayFrameTransitionAsync(bool isAppear)
    {
        _isFrameAnimating = true;
        try
        {
            await AnimateFrameAsync(isAppear);
        }
        finally
        {
            ClearFrameAfterimages();
            _isFrameAnimating = false;
        }
    }

    private async Task AnimateFrameAsync(bool isAppear)
    {
        ClearFrameAfterimages();
        _frameAfterimageSpawnCooldown = 0f;

        var ghostParent = Node.GetParent();
        if (ghostParent == null)
        {
            ResetFrameVisualState();
            return;
        }

        Node.PivotOffset = Node.Size * 0.5f;
        var startRotation = Node.Rotation;
        var followExit = isAppear ? null : DanmakuPhase.WorkOpenConfig?.FrameExitProgress;

        var elapsed = 0f;
        while (elapsed < FrameTransitionDurationSeconds)
        {
            var delta = await AwaitTransitionFrameAsync();
            elapsed += delta;
            var t = Mathf.Clamp(elapsed / FrameTransitionDurationSeconds, 0f, 1f);
            var eased = isAppear ? EaseOutCubic(t) : EaseInCubic(t);

            if (isAppear)
            {
                Node.Scale = Vector2.One * Mathf.Lerp(FrameMinScale, 1f, eased);
                Node.Rotation = Mathf.Lerp(-Mathf.Tau, 0f, eased);
            }
            else
            {
                Node.Scale = Vector2.One * (1f - eased);
                Node.Rotation = startRotation + Mathf.Tau * eased;
                Node.Modulate = Colors.White with { A = 1f - eased };
                followExit?.Invoke(t);
            }

            _frameAfterimageSpawnCooldown -= delta;
            if (_frameAfterimageSpawnCooldown <= 0f && (isAppear || t < 0.7f))
            {
                SpawnFrameAfterimage(ghostParent);
                _frameAfterimageSpawnCooldown = FrameAfterimageSpawnIntervalSeconds;
            }

            TickFrameAfterimages(delta);
        }

        if (isAppear)
        {
            ResetFrameVisualState();
            await DrainFrameAfterimages();
        }
        else
        {
            Node.Visible = false;
            ResetFrameVisualState();
        }
    }

    private void SpawnFrameAfterimage(Node parent)
    {
        var ghostNode = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = Colors.White with { A = 0.5f },
            ZIndex = Node.ZIndex - 1,
        };

        ghostNode.AddChildSafely(CreateFrameAfterimageVisual());
        parent.AddChildSafely(ghostNode);
        ghostNode.Position = Node.Position;
        ghostNode.Size = Node.Size;
        ghostNode.PivotOffset = Node.PivotOffset;
        ghostNode.Rotation = Node.Rotation;
        ghostNode.Scale = Node.Scale;
        _frameAfterimages.Add(new FrameAfterimageFade(ghostNode, 0.5f));
    }

    private Control CreateFrameAfterimageVisual()
    {
        var container = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = Node.Size,
        };

        if (!TryCopyChewedShape(container))
        {
            var borderNode = Node.GetNodeOrNull<Control>("Border");
            if (borderNode != null)
            {
                var borderCopy = borderNode.Duplicate() as Node;
                if (borderCopy != null)
                    container.AddChildSafely(borderCopy);
            }

            container.AddChildSafely(new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = InteriorFill,
                Position = _interior.Position,
                Size = _interior.Size,
            });
        }

        var infection = Node.GetNodeOrNull<Control>("PhrogInfectionOverlay");
        if (infection != null)
        {
            var copy = infection.Duplicate() as Node;
            if (copy != null)
                container.AddChildSafely(copy);
        }

        return container;
    }

    /// <summary>大啃离场的残影沿用啃过的多边形。默认绿框和矩形底色会把缺口抹平。</summary>
    private bool TryCopyChewedShape(Control container)
    {
        if (!GodotObject.IsInstanceValid(_interior))
            return false;

        var fill = _interior.GetNodeOrNull<Polygon2D>("ChompFill");
        var border = _interior.GetNodeOrNull<Line2D>("ChompBorder");
        if (fill == null || border == null || fill.Polygon is not { Length: >= 3 })
            return false;

        var fillCopy = fill.Duplicate() as Node2D;
        var borderCopy = border.Duplicate() as Node2D;
        if (fillCopy == null || borderCopy == null)
        {
            if (fillCopy != null && GodotObject.IsInstanceValid(fillCopy))
                fillCopy.QueueFree();
            if (borderCopy != null && GodotObject.IsInstanceValid(borderCopy))
                borderCopy.QueueFree();
            return false;
        }

        fillCopy.Position = _interior.Position + fill.Position;
        borderCopy.Position = _interior.Position + border.Position;
        if (fillCopy is Polygon2D fillPoly)
        {
            fillPoly.Polygon = fill.Polygon;
            fillPoly.VertexColors = [];
            fillPoly.Color = DanmakuArena.FrameInteriorFill;
            fillPoly.Modulate = Colors.White;
        }

        if (borderCopy is Line2D borderLine)
        {
            borderLine.DefaultColor = DanmakuArena.FrameGreen;
            borderLine.Points = border.Points;
            borderLine.Width = border.Width;
            borderLine.Closed = true;
            borderLine.Modulate = Colors.White;
        }

        container.AddChildSafely(fillCopy);
        container.AddChildSafely(borderCopy);
        return true;
    }

    private void TickFrameAfterimages(double delta)
    {
        for (var i = _frameAfterimages.Count - 1; i >= 0; i--)
        {
            if (_frameAfterimages[i].TickFade((float)delta))
                _frameAfterimages.RemoveAt(i);
        }
    }

    private async Task DrainFrameAfterimages()
    {
        while (_frameAfterimages.Count > 0)
        {
            var delta = await AwaitTransitionFrameAsync();
            TickFrameAfterimages(delta);
        }
    }

    private void ClearFrameAfterimages()
    {
        foreach (var ghost in _frameAfterimages)
        {
            if (GodotObject.IsInstanceValid(ghost.Node))
                ghost.Node.QueueFree();
        }

        _frameAfterimages.Clear();
        _frameAfterimageSpawnCooldown = 0f;
    }

    private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);

    private static float EaseInCubic(float t) => t * t * t;

    private sealed class FrameAfterimageFade
    {
        internal readonly Control Node;

        private readonly float _startAlpha;

        private float _fadeElapsed;

        internal FrameAfterimageFade(Control node, float startAlpha)
        {
            Node = node;
            _startAlpha = startAlpha;
        }

        internal bool TickFade(float delta)
        {
            _fadeElapsed += delta;
            var t = Mathf.Clamp(_fadeElapsed / FrameAfterimageFadeSeconds, 0f, 1f);
            Node.Modulate = Node.Modulate with { A = (1f - t) * _startAlpha };

            if (t >= 1f)
            {
                Node.QueueFree();
                return true;
            }

            return false;
        }
    }
}
