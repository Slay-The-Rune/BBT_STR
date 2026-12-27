using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// Deltarune 式 TP 条：空条 tensionbar；稳定填充 filling_0；增减过渡 filling_2 / filling_1。
/// </summary>
internal sealed partial class DanmakuTpBar
{
    internal const string NodeName = "DanmakuTpBar";

    private enum TransitionKind
    {
        None,
        Gain,
        Loss,
    }

    private const float UiScale = 2f;

    private const float DigitGap = 1f;

    /// <summary>三位数（100）时数字行向左偏移，避免个位 0 压进 TP 条；% 保持原位。</summary>
    private const float ThreeDigitLabelOffsetX = -10f;

    private const float TextBarGap = 10f;

    private const float LabelStackGap = 5f;

    /// <summary>TP Logo / 数值列整体下移，与条体垂直对齐。</summary>
    private const float LabelColumnOffsetY = 28f;

    private const float MaxLetterGap = 1f;

    /// <summary>MAX 竖排时每往下一字向右偏移（与 TP 条斜边平行）。</summary>
    private const float MaxLetterSlopeStepX = 3f;

    private const int MaxLetterCount = 3;

    private static readonly Vector2 MaxLetterSizeM = new(14f, 18f);

    private static readonly Vector2 MaxLetterSizeAx = new(12f, 18f);

    private static readonly Color StableFillSample = new(1f, 127f / 255f, 39f / 255f);

    private static readonly Color FullFillColor = new Color("ffcf20");

    private static readonly Color FullFillModulate = new(
        FullFillColor.R / StableFillSample.R,
        FullFillColor.G / StableFillSample.G,
        FullFillColor.B / StableFillSample.B);

    /// <summary>前沿缓出追趋速率（越大整体越快；曲线为先快后慢）。</summary>
    private const float EdgeChaseRate = 8f;

    /// <summary>稳定橙条缓出追趋速率（低于前沿以保留过渡带）。</summary>
    private const float StableFollowRate = 5f;

    /// <summary>无过渡时收敛速率。</summary>
    private const float SettleRate = 14f;

    private const float FractionEpsilon = 0.0008f;

    private static readonly Vector2 BarSize = new(25f, 196f);

    private static readonly Vector2 LogoSize = new(22f, 44f);

    private static readonly Vector2 DigitSize = new(12f, 18f);

    private static readonly Vector2 PercentSize = new(14f, 18f);

    private static readonly Vector2 MarkerSize = new(19f, 2f);

    /// <summary>控件宽度留出预览读数，滑出时整段一起离开屏幕。</summary>
    private const float PreviewReadoutReserve = 76f;

    /// <summary>
    /// tensionfilling 的不透明条身（tensionbar 描边与它重合）。画布是 25×196，条身只占其中一块：
    /// y=5..22 右侧钉在 x=21、左侧从 21 收到 4；y=23..173 为 x=3..21；
    /// y=174..191 左侧钉在 x=3、右侧收到 3。y=0..4 和 y=192..195 是空边。
    /// 标记若按整张画布摆，就会落在空边上，从尖端伸出去。
    /// </summary>
    private const int BarOpaqueTop = 5;

    private const int BarOpaqueBottom = 191;

    private const int BarOpaqueLeft = 3;

    private const int BarOpaqueRight = 21;

    internal Control Node { get; }

    private Control _emptyBarClip = null!;

    private TextureRect _emptyBarSprite = null!;

    private Control _stableFillClip = null!;

    private TextureRect _stableFillSprite = null!;

    private Control _transitionClip = null!;

    private TextureRect _transitionSprite = null!;

    private Control _markerClip = null!;

    private TextureRect _fillMarker = null!;

    private DanmakuTpBarEntangleFx _entangleFx = null!;

    private Control _previewClip = null!;

    private TextureRect _previewSprite = null!;

    private Control _previewMarkerClip = null!;

    private TextureRect _previewMarker = null!;

    private Control _previewReadout = null!;

    private int _previewShown = int.MinValue;

    private float? _previewPercent;

    private bool _previewAffordable;

    private float _previewClock;

    private TextureRect _tpLogo = null!;

    private Control _visualRoot = null!;

    private Control _digitRow = null!;

    private Control _maxColumn = null!;

    private TextureRect _percentSign = null!;

    private readonly List<TextureRect> _digitSprites = [];

    private readonly List<TextureRect> _maxLetterSprites = [];

    private Vector2 _barOrigin;

    private Vector2 _restPosition;

    /// <summary>稳定橙条高度（0～1，自底向上）。</summary>
    private float _stableFraction;

    /// <summary>过渡外缘高度（0～1，自底向上；≥ 稳定条）。</summary>
    private float _edgeFraction;

    private TransitionKind _transitionKind = TransitionKind.None;

    private int _lastDisplayPercent = -1;

    private bool _lastLabelFull;

    private bool _bracketLeftWasDown;

    private bool _bracketRightWasDown;

    private Callable? _processFrameCallable;

    private SceneTree? _processFrameTree;

    private bool _viewportResizeHooked;

    private int _slideSerial;

    private bool _sliding;

    internal bool IsSliding => _sliding;

    private DanmakuTpBar(Control node) => Node = node;

    internal static DanmakuTpBar Create()
    {
        var node = new Control
        {
            Name = NodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        var bar = new DanmakuTpBar(node);
        bar.BuildVisualTree();
        bar.AttachBreak();
        var target = DanmakuTensionPoints.FillFraction;
        bar._stableFraction = target;
        bar._edgeFraction = target;
        bar._lastDisplayPercent = DanmakuTensionPoints.DisplayPercent;
        bar._lastLabelFull = DanmakuTensionPoints.IsFull;
        bar.Node.CustomMinimumSize = bar.ComputeWidgetSize();
        bar.Node.Size = bar.Node.CustomMinimumSize;
        bar.UpdateVisuals(force: true);
        DanmakuTensionPoints.Changed += bar.OnTensionChanged;
        return bar;
    }

    internal void SyncLayoutToViewport()
    {
        // 视口尺寸变化的信号在战斗收尾、条已摘下后还可能到。
        if (!GodotObject.IsInstanceValid(Node) || !Node.IsInsideTree())
            return;

        var viewport = ViewportSize();

        var widgetSize = ComputeWidgetSize();
        Node.CustomMinimumSize = widgetSize;
        Node.Size = widgetSize;

        Node.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
        _restPosition = ViewportToLocal(RestViewportPosition(viewport, widgetSize));
        if (_sliding)
            return;

        Node.Position = _restPosition;
    }

    /// <summary>不在场景树里（战斗收尾时节点已摘下）不能问自己的视口，退到游戏主视口。</summary>
    private Vector2 ViewportSize()
    {
        var viewport = GodotObject.IsInstanceValid(Node) && Node.IsInsideTree() ? Node.GetViewportRect().Size : Vector2.Zero;
        if (viewport == Vector2.Zero && NGame.Instance is { } game && GodotObject.IsInstanceValid(game) && game.IsInsideTree())
            viewport = game.GetViewportRect().Size;

        return viewport == Vector2.Zero ? new Vector2(1920f, 1080f) : viewport;
    }

    private static Vector2 RestViewportPosition(Vector2 viewport, Vector2 widgetSize) =>
        new(
            40f,
            Mathf.Round(Mathf.Max(0f, (viewport.Y - DanmakuArena.HandReservedBottomPx - widgetSize.Y) * 0.5f)
                + DanmakuArena.VerticalOffsetPx));

    private Vector2 ViewportToLocal(Vector2 viewportPosition)
    {
        if (Node.GetParent() is not CanvasItem parent || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
            return viewportPosition;

        return parent.GetGlobalTransform().AffineInverse() * viewportPosition;
    }

    private Vector2 OffscreenLocalPosition()
    {
        var viewport = ViewportSize();

        var width = Node.Size.X > 1f ? Node.Size.X : ComputeWidgetSize().X;
        var rest = RestViewportPosition(viewport, new Vector2(width, Node.Size.Y > 1f ? Node.Size.Y : ComputeWidgetSize().Y));
        return ViewportToLocal(new Vector2(-width - 32f, rest.Y));
    }

    internal void SetCombatVisible(bool visible)
    {
        SetFrameSignalConnected(visible);
        Node.Visible = visible;

        if (!visible)
            return;

        SyncLayoutToViewport();
        ListenForViewportResize();
        UpdateVisuals(force: true);
    }

    internal void PrepareOffscreenLeft()
    {
        SetFrameSignalConnected(false);
        SyncLayoutToViewport();
        _restPosition = Node.Position;
        Node.Position = new Vector2(-Node.Size.X - 32f, _restPosition.Y);
        Node.Visible = false;
        Node.Modulate = Colors.White;
    }

    internal async Task PlaySlideInFromLeftAsync()
    {
        var serial = ++_slideSerial;
        _sliding = true;
        try
        {
            SyncLayoutToViewport();
            var start = OffscreenLocalPosition();
            Node.Position = new Vector2(start.X, _restPosition.Y);
            Node.Visible = true;
            Node.Modulate = Colors.White;
            SetFrameSignalConnected(true);
            ListenForViewportResize();
            UpdateVisuals(force: true);

            const float durationSeconds = 0.55f;
            var elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                if (serial != _slideSerial || !GodotObject.IsInstanceValid(Node))
                    return;

                var delta = await Node.AwaitProcessFrame();
                if (serial != _slideSerial || !GodotObject.IsInstanceValid(Node))
                    return;

                elapsed += delta;
                var t = Mathf.Clamp(elapsed / durationSeconds, 0f, 1f);
                var eased = 1f - Mathf.Pow(1f - t, 3f);
                Node.Position = new Vector2(Mathf.Lerp(start.X, _restPosition.X, eased), _restPosition.Y);
            }

            if (serial != _slideSerial || !GodotObject.IsInstanceValid(Node))
                return;

            Node.Position = _restPosition;
        }
        finally
        {
            if (serial == _slideSerial)
                _sliding = false;
        }
    }

    /// <summary>向左滑出屏幕（与入场对称的 ease-in）。</summary>
    internal async Task PlaySlideOutToLeftAsync()
    {
        if (!GodotObject.IsInstanceValid(Node) || !Node.Visible)
            return;

        var serial = ++_slideSerial;
        _sliding = true;
        try
        {
            SetFrameSignalConnected(false);
            var start = Node.Position;
            var end = OffscreenLocalPosition();

            const float durationSeconds = 0.55f;
            var elapsed = 0f;
            while (elapsed < durationSeconds)
            {
                if (serial != _slideSerial || !GodotObject.IsInstanceValid(Node))
                    return;

                var delta = await Node.AwaitProcessFrame();
                if (serial != _slideSerial || !GodotObject.IsInstanceValid(Node))
                    return;

                elapsed += delta;
                var t = Mathf.Clamp(elapsed / durationSeconds, 0f, 1f);
                var eased = Mathf.Pow(t, 3f);
                Node.Position = new Vector2(Mathf.Lerp(start.X, end.X, eased), start.Y);
            }

            if (serial != _slideSerial || !GodotObject.IsInstanceValid(Node))
                return;

            Node.Position = new Vector2(end.X, start.Y);
            Node.Visible = false;
        }
        finally
        {
            if (serial == _slideSerial)
                _sliding = false;
        }
    }

    internal void SetEntangled(bool bound) => _entangleFx.SetBound(bound);

    internal void PlayEntangleDrain() => _entangleFx.Punch();

    internal void SetEntanglePreview(float percent, bool affordable)
    {
        _previewPercent = percent;
        _previewAffordable = affordable;
        _entangleFx.SetPreviewPressure(percent > 0.001f);
    }

    internal void ClearEntanglePreview()
    {
        _previewPercent = null;
        _entangleFx.SetPreviewPressure(false);
    }

    internal void DisposeSubscriptions()
    {
        DanmakuTensionPoints.Changed -= OnTensionChanged;
        SetFrameSignalConnected(false);
    }

    private void BuildVisualTree()
    {
        _visualRoot = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Scale = new Vector2(UiScale, UiScale),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        Node.AddChildSafely(_visualRoot);

        _barOrigin = new Vector2(LogoSize.X + TextBarGap, 0f);

        _tpLogo = CreateSprite(DanmakuTpBarAssets.TpLogo, Vector2.Zero, LogoSize);
        _visualRoot.AddChildSafely(_tpLogo);

        _digitRow = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _visualRoot.AddChildSafely(_digitRow);

        _maxColumn = new Control
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _visualRoot.AddChildSafely(_maxColumn);

        _percentSign = CreateSprite(DanmakuTpBarAssets.PercentSign, Vector2.Zero, PercentSize);
        _visualRoot.AddChildSafely(_percentSign);

        _emptyBarClip = CreateBarClip(_barOrigin);
        _emptyBarSprite = CreateBarFillSprite(DanmakuTpBarAssets.BarBackground);
        _emptyBarClip.AddChildSafely(_emptyBarSprite);
        _visualRoot.AddChildSafely(_emptyBarClip);

        _stableFillClip = CreateBarClip(_barOrigin);
        _stableFillSprite = CreateBarFillSprite(DanmakuTpBarAssets.FillStable);
        _stableFillClip.AddChildSafely(_stableFillSprite);
        _visualRoot.AddChildSafely(_stableFillClip);

        _transitionClip = CreateBarClip(_barOrigin);
        _transitionSprite = CreateBarFillSprite(DanmakuTpBarAssets.FillIncrease);
        _transitionClip.Visible = false;
        _transitionClip.AddChildSafely(_transitionSprite);
        _visualRoot.AddChildSafely(_transitionClip);

        _previewClip = CreateBarClip(_barOrigin);
        _previewSprite = CreateBarFillSprite(DanmakuTpBarAssets.FillDecrease);
        _previewClip.Visible = false;
        _previewClip.AddChildSafely(_previewSprite);
        _visualRoot.AddChildSafely(_previewClip);

        _entangleFx = DanmakuTpBarEntangleFx.Create(_visualRoot, _barOrigin, BarSize);

        _markerClip = new Control
        {
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _fillMarker = CreateSprite(DanmakuTpBarAssets.Marker, Vector2.Zero, MarkerSize);
        _markerClip.AddChildSafely(_fillMarker);
        _visualRoot.AddChildSafely(_markerClip);

        _previewMarkerClip = new Control
        {
            Name = "PreviewMarkerClip",
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _previewMarker = CreateSprite(DanmakuTpBarAssets.Marker, Vector2.Zero, MarkerSize);
        _previewMarkerClip.AddChildSafely(_previewMarker);
        _visualRoot.AddChildSafely(_previewMarkerClip);

        _previewReadout = new Control
        {
            Name = "EntanglePreview",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        // 黑边贴图已经按徽章的 2 倍烤好。挂在未缩放的根上，避免再乘一次 UiScale。
        Node.AddChildSafely(_previewReadout);
    }

    private static TextureRect CreateSprite(string path, Vector2 position, Vector2 size)
    {
        var texture = TryLoadTexture(path);
        return new TextureRect
        {
            Position = position,
            Size = size,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
    }

    private static Control CreateBarClip(Vector2 origin) =>
        new()
        {
            Position = origin,
            Size = BarSize,
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

    private static TextureRect CreateBarFillSprite(string path)
    {
        var texture = TryLoadTexture(path);
        return new TextureRect
        {
            Position = Vector2.Zero,
            Size = BarSize,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    private static Texture2D? TryLoadTexture(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;

    private Vector2 ComputeWidgetSize()
    {
        var maxDigits = 3;
        var digitRowWidth = maxDigits * DigitSize.X + (maxDigits - 1) * DigitGap;
        var maxColumnWidth = MaxLetterSizeAx.X + (MaxLetterCount - 1) * MaxLetterSlopeStepX;
        var maxColumnHeight = MaxLetterSizeM.Y + MaxLetterGap + MaxLetterSizeAx.Y + MaxLetterGap + MaxLetterSizeAx.Y;
        var labelWidth = Mathf.Max(Mathf.Max(LogoSize.X, digitRowWidth), Mathf.Max(PercentSize.X, maxColumnWidth));
        var percentLabelHeight = LogoSize.Y + LabelStackGap + DigitSize.Y + LabelStackGap + PercentSize.Y;
        var maxLabelHeight = LogoSize.Y + LabelStackGap + maxColumnHeight;
        var labelHeight = LabelColumnOffsetY + Mathf.Max(percentLabelHeight, maxLabelHeight);
        var baseSize = new Vector2(
            labelWidth + TextBarGap + BarSize.X + PreviewReadoutReserve,
            Mathf.Max(labelHeight, BarSize.Y));
        return baseSize * UiScale;
    }

    private void OnTensionChanged()
    {
        RefreshLimit(true);
        var target = DanmakuTensionPoints.FillFraction;
        if (target > _edgeFraction + FractionEpsilon)
            _transitionKind = TransitionKind.Gain;
        else if (target < _stableFraction - FractionEpsilon)
            _transitionKind = TransitionKind.Loss;
    }

    private void OnProcessFrameSignal()
    {
        if (!GodotObject.IsInstanceValid(Node))
        {
            SetFrameSignalConnected(false);
            return;
        }

        var delta = (float)Node.GetProcessDeltaTime();
        TickBreak(delta);
        TickFillAnimation(delta);
        _entangleFx.Tick(delta);
        _previewClock += delta;
        EntangledTpCardBadge.Tick();
        UpdateVisuals();
        TryDebugAdjustTp();
    }

    private void TickFillAnimation(float delta)
    {
        var target = DanmakuTensionPoints.FillFraction;

        if (target > _edgeFraction + FractionEpsilon)
        {
            _transitionKind = TransitionKind.Gain;
            _edgeFraction = EaseOutChase(_edgeFraction, target, delta, EdgeChaseRate);
            _stableFraction = EaseOutChase(_stableFraction, _edgeFraction, delta, StableFollowRate);
        }
        else if (target < _stableFraction - FractionEpsilon)
        {
            _transitionKind = TransitionKind.Loss;
            _stableFraction = EaseOutChase(_stableFraction, target, delta, EdgeChaseRate);
            _edgeFraction = Mathf.Max(_edgeFraction, _stableFraction);
            _edgeFraction = EaseOutChase(_edgeFraction, _stableFraction, delta, StableFollowRate);
        }
        else
        {
            _stableFraction = EaseOutChase(_stableFraction, target, delta, SettleRate);
            _edgeFraction = EaseOutChase(_edgeFraction, target, delta, SettleRate);
        }

        if (Mathf.IsEqualApprox(_stableFraction, target, FractionEpsilon)
            && Mathf.IsEqualApprox(_edgeFraction, target, FractionEpsilon))
        {
            _stableFraction = target;
            _edgeFraction = target;
            _transitionKind = TransitionKind.None;
        }
    }

    /// <summary>指数缓出追趋：位移量与剩余距离成正比，呈现先快后慢。</summary>
    private static float EaseOutChase(float current, float target, float delta, float rate)
    {
        if (Mathf.IsEqualApprox(current, target, FractionEpsilon))
            return target;

        var blend = 1f - Mathf.Exp(-rate * delta);
        return current + (target - current) * blend;
    }

    private void UpdateVisuals(bool force = false)
    {
        var displayPercent = DanmakuTensionPoints.DisplayPercent;
        var isFull = DanmakuTensionPoints.IsFull && DanmakuTensionPoints.LimitFraction >= 1f;
        if (force || isFull != _lastLabelFull || (!isFull && displayPercent != _lastDisplayPercent))
        {
            _lastDisplayPercent = displayPercent;
            _lastLabelFull = isFull;
            RebuildLabelColumn(isFull, displayPercent);
        }

        UpdateBarLayers();
    }

    private void UpdateBarLayers()
    {
        var target = DanmakuTensionPoints.FillFraction;
        var isEmpty = target <= FractionEpsilon && _edgeFraction <= FractionEpsilon;
        var isFull = target >= 1f - FractionEpsilon && _stableFraction >= 1f - FractionEpsilon;

        if (isEmpty)
        {
            ApplyTopSegmentClip(_emptyBarClip, _emptyBarSprite, 0f, 1f);
            _stableFillClip.Visible = false;
            _transitionClip.Visible = false;
            _markerClip.Visible = false;
            ApplyEntanglePreview();
            return;
        }

        if (isFull)
        {
            _emptyBarClip.Visible = false;
            ApplyBottomSegmentClip(_stableFillClip, _stableFillSprite, 1f);
            _stableFillSprite.Modulate = FullFillModulate;
            _transitionClip.Visible = false;
            _markerClip.Visible = false;
            ApplyEntanglePreview();
            return;
        }

        _stableFillSprite.Modulate = Colors.White;

        var markerFraction = Mathf.Clamp(_edgeFraction, 0f, DanmakuTensionPoints.LimitFraction);
        var stableHeight = Mathf.Clamp(_stableFraction, 0f, markerFraction);
        var transitionHeight = markerFraction - stableHeight;

        ApplyTopSegmentClip(_emptyBarClip, _emptyBarSprite, markerFraction, 1f - markerFraction);
        ApplyBottomSegmentClip(_stableFillClip, _stableFillSprite, stableHeight);
        _stableFillSprite.Modulate = DanmakuTensionPoints.IsFull ? FullFillModulate : Colors.White;

        if (transitionHeight > FractionEpsilon)
        {
            _transitionClip.Visible = true;
            var transitionPath = _transitionKind == TransitionKind.Loss
                ? DanmakuTpBarAssets.FillDecrease
                : DanmakuTpBarAssets.FillIncrease;
            var transitionTexture = TryLoadTexture(transitionPath);
            if (transitionTexture != null)
                _transitionSprite.Texture = transitionTexture;

            ApplyMiddleSegmentClip(_transitionClip, _transitionSprite, stableHeight, transitionHeight);
        }
        else
        {
            _transitionClip.Visible = false;
        }

        if (markerFraction > FractionEpsilon)
            ApplyMarkerClip(markerFraction);
        else
            _markerClip.Visible = false;

        ApplyEntanglePreview();
    }

    /// <summary>悬停缠身攻击牌时，在当前 TP 上标出即将被扣掉的一段。</summary>
    private void ApplyEntanglePreview()
    {
        if (_previewPercent is not float percent || percent <= 0.001f)
        {
            _previewClip.Visible = false;
            _previewMarkerClip.Visible = false;
            _previewReadout.Visible = false;
            return;
        }

        var current = Mathf.Clamp(DanmakuTensionPoints.FillFraction, 0f, 1f);
        var costFraction = Mathf.Clamp(percent / 100f, 0f, 1f);
        var after = Mathf.Max(0f, current - costFraction);
        var span = current - after;
        var pulse = _previewAffordable
            ? 0.72f
            : 0.45f + 0.4f * Mathf.Abs(Mathf.Sin(_previewClock * 7f));
        var tint = _previewAffordable
            ? new Color(1f, 0.9f, 0.45f, pulse)
            : new Color(1f, 0.32f, 0.26f, pulse);

        if (span > FractionEpsilon)
        {
            ApplyMiddleSegmentClip(_previewClip, _previewSprite, after, span);
            _previewSprite.Modulate = tint;
        }
        else
        {
            _previewClip.Visible = false;
        }

        if (current > FractionEpsilon)
            PlaceBarMarker(_previewMarkerClip, _previewMarker, after, new Color(tint.R, tint.G, tint.B, 1f));
        else
            _previewMarkerClip.Visible = false;

        var shown = Mathf.Max(0, Mathf.RoundToInt(percent));
        RebuildPreviewReadout(shown);
        _previewReadout.Visible = true;
        _previewReadout.Modulate = new Color(tint.R, tint.G, tint.B, 1f);
        var mid = span > FractionEpsilon ? (current + after) * 0.5f : Mathf.Max(current, 0.04f);
        var readoutH = PreviewReadoutHeight / UiScale;
        var y = Mathf.Clamp(
            _barOrigin.Y + BarSize.Y * (1f - mid) - readoutH * 0.5f,
            _barOrigin.Y,
            _barOrigin.Y + BarSize.Y - readoutH);
        _previewReadout.Position = new Vector2(_barOrigin.X + BarSize.X + 4f, y) * UiScale;
    }

    /// <summary>烤好黑边之后的读数高度（屏幕像素）。数字高 18×2，上下各 2px 黑边。</summary>
    private static float PreviewReadoutHeight =>
        DigitSize.Y * TpOutlinedGlyph.Scale + TpOutlinedGlyph.OutlinePx * 2f;

    /// <summary>
    /// 跟手牌徽章同一套烤黑边的像素图。减号是按数字笔画生成的 8×2 白条。
    /// 整行乘色，贴图里的黑保持黑色。
    /// </summary>
    private void RebuildPreviewReadout(int percent)
    {
        if (_previewShown == percent && _previewReadout.GetChildCount() > 0)
            return;

        _previewShown = percent;
        foreach (var child in _previewReadout.GetChildren())
        {
            _previewReadout.RemoveChild(child);
            child.QueueFree();
        }

        var pad = (float)TpOutlinedGlyph.OutlinePx;
        var digitContent = DigitSize * TpOutlinedGlyph.Scale;
        var percentContent = PercentSize * TpOutlinedGlyph.Scale;
        var minusContent = TpOutlinedGlyph.MinusSourceSize * TpOutlinedGlyph.Scale;
        var contentY = pad;
        var x = pad;
        AddOutlinedPreviewGlyph(
            TpOutlinedGlyph.Minus(),
            null,
            new Vector2(x, contentY + (digitContent.Y - minusContent.Y) * 0.5f),
            minusContent);
        x += minusContent.X + pad;

        foreach (var ch in percent.ToString())
        {
            if (ch is < '0' or > '9')
                continue;

            var path = DanmakuTpBarAssets.DigitPath(ch - '0');
            AddOutlinedPreviewGlyph(TpOutlinedGlyph.FromPath(path), path, new Vector2(x, contentY), digitContent);
            x += digitContent.X + pad;
        }

        AddOutlinedPreviewGlyph(
            TpOutlinedGlyph.FromPath(DanmakuTpBarAssets.PercentSign),
            DanmakuTpBarAssets.PercentSign,
            new Vector2(x, contentY + (digitContent.Y - percentContent.Y) * 0.5f),
            percentContent);
        x += percentContent.X + pad;

        var size = new Vector2(x, contentY + digitContent.Y + pad);
        _previewReadout.CustomMinimumSize = size;
        _previewReadout.Size = size;
    }

    /// <summary>黑边已经在贴图里。控件从字形外沿往里收 <see cref="TpOutlinedGlyph.OutlinePx"/>。</summary>
    private void AddOutlinedPreviewGlyph(Texture2D? texture, string? fallbackPath, Vector2 contentPos, Vector2 contentSize)
    {
        var pad = TpOutlinedGlyph.OutlinePx;
        if (texture != null)
        {
            var size = contentSize + new Vector2(pad * 2f, pad * 2f);
            _previewReadout.AddChildSafely(CreateScaledSprite(texture, contentPos - new Vector2(pad, pad), size));
            return;
        }

        if (fallbackPath == null)
            return;

        _previewReadout.AddChildSafely(CreateScaledSprite(TryLoadTexture(fallbackPath), contentPos, contentSize));
    }

    private static TextureRect CreateScaledSprite(Texture2D? texture, Vector2 position, Vector2 size) =>
        new()
        {
            Position = position,
            Size = size,
            CustomMinimumSize = size,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

    /// <summary>标记按不透明平行四边形裁切，尖端空边和画布外都不许露出来。</summary>
    private void ApplyMarkerClip(float markerFraction) =>
        PlaceBarMarker(_markerClip, _fillMarker, markerFraction, Colors.White);

    private void PlaceBarMarker(Control clip, TextureRect marker, float markerFraction, Color tint)
    {
        var yFromTop = BarSize.Y * (1f - Mathf.Clamp(markerFraction, 0f, 1f));
        var markerTop = yFromTop - MarkerSize.Y * 0.5f;
        var maxTop = BarOpaqueBottom - MarkerSize.Y + 1f;
        markerTop = Mathf.Clamp(markerTop, BarOpaqueTop, maxTop);

        var topRow = Mathf.Clamp(Mathf.FloorToInt(markerTop), BarOpaqueTop, BarOpaqueBottom);
        var bottomRow = Mathf.Clamp(
            Mathf.FloorToInt(markerTop + MarkerSize.Y - 0.001f),
            BarOpaqueTop,
            BarOpaqueBottom);
        if (!TryOpaqueSpan(topRow, bottomRow, out var left, out var chordWidth))
        {
            clip.Visible = false;
            return;
        }

        var width = Mathf.Min(MarkerSize.X, chordWidth);
        clip.Visible = true;
        clip.ClipContents = true;
        clip.Position = new Vector2(_barOrigin.X + left, _barOrigin.Y + markerTop);
        clip.Size = new Vector2(width, MarkerSize.Y);
        marker.Position = Vector2.Zero;
        marker.Size = new Vector2(width, MarkerSize.Y);
        marker.StretchMode = TextureRect.StretchModeEnum.Scale;
        marker.Modulate = tint;
    }

    /// <summary>y 行上不透明条的闭区间 [left, right]。空边返回 false。</summary>
    private static bool TryOpaqueChord(int y, out int left, out int right)
    {
        if (y < BarOpaqueTop || y > BarOpaqueBottom)
        {
            left = 0;
            right = -1;
            return false;
        }

        if (y < 23)
        {
            left = 26 - y;
            right = BarOpaqueRight;
        }
        else if (y >= 174)
        {
            left = BarOpaqueLeft;
            right = 194 - y;
        }
        else
        {
            left = BarOpaqueLeft;
            right = BarOpaqueRight;
        }

        return right >= left;
    }

    /// <summary>标记盖住的每一行的交集。取最窄的那一段，尖端就不会被 19px 的标记撑出去。</summary>
    private static bool TryOpaqueSpan(int y0, int y1, out int left, out int width)
    {
        left = 0;
        width = 0;
        if (y1 < y0)
            (y0, y1) = (y1, y0);

        var spanLeft = int.MinValue;
        var spanRight = int.MaxValue;
        var any = false;
        for (var y = y0; y <= y1; y++)
        {
            if (!TryOpaqueChord(y, out var rowLeft, out var rowRight))
                continue;

            any = true;
            if (rowLeft > spanLeft)
                spanLeft = rowLeft;

            if (rowRight < spanRight)
                spanRight = rowRight;
        }

        if (!any || spanRight < spanLeft)
            return false;

        left = spanLeft;
        width = spanRight - spanLeft + 1;
        return width >= 1;
    }

    /// <summary>自底向上填充 [0, heightFraction]。</summary>
    private void ApplyBottomSegmentClip(Control clip, TextureRect sprite, float heightFraction)
    {
        var height = heightFraction * BarSize.Y;
        if (height <= 0.5f)
        {
            clip.Visible = false;
            return;
        }

        clip.Visible = true;
        clip.Size = new Vector2(BarSize.X, height);
        clip.Position = new Vector2(_barOrigin.X, _barOrigin.Y + BarSize.Y - height);
        sprite.Position = new Vector2(0f, -(BarSize.Y - height));
    }

    /// <summary>自底向上填充 [baseFraction, baseFraction + spanFraction]。</summary>
    private void ApplyMiddleSegmentClip(Control clip, TextureRect sprite, float baseFraction, float spanFraction)
    {
        var height = spanFraction * BarSize.Y;
        var top = (baseFraction + spanFraction) * BarSize.Y;
        clip.Visible = true;
        clip.ClipContents = true;
        clip.Size = new Vector2(BarSize.X, height);
        clip.Position = new Vector2(_barOrigin.X, _barOrigin.Y + BarSize.Y - top);
        sprite.Position = new Vector2(0f, -(BarSize.Y - top));
        ClampClipInsideBar(clip, sprite);
    }

    /// <summary>裁剪框不许超出条的 25×196。裁掉上沿时把贴图一起上移，切到的还是原来那一段。</summary>
    private void ClampClipInsideBar(Control clip, TextureRect sprite)
    {
        var top = clip.Position.Y;
        var bottom = top + clip.Size.Y;
        var clippedTop = Mathf.Max(top, _barOrigin.Y);
        var clippedBottom = Mathf.Min(bottom, _barOrigin.Y + BarSize.Y);
        if (clippedBottom - clippedTop < 0.5f)
        {
            clip.Visible = false;
            return;
        }

        var trimTop = clippedTop - top;
        clip.Position = new Vector2(clip.Position.X, clippedTop);
        clip.Size = new Vector2(Mathf.Min(clip.Size.X, BarSize.X), clippedBottom - clippedTop);
        sprite.Position = new Vector2(sprite.Position.X, sprite.Position.Y - trimTop);
    }

    /// <summary>条顶向下显示空条 [topFraction, topFraction + spanFraction]（fraction 自底计）。</summary>
    private void ApplyTopSegmentClip(Control clip, TextureRect sprite, float topFraction, float spanFraction)
    {
        var missing = 1f - DanmakuTensionPoints.LimitFraction;
        var height = (spanFraction - missing) * BarSize.Y;
        if (height <= 0.5f)
        {
            clip.Visible = false;
            return;
        }

        clip.Visible = true;
        clip.Size = new Vector2(BarSize.X, height);
        clip.Position = _barOrigin + Vector2.Down * (missing * BarSize.Y);
        sprite.Position = Vector2.Up * (missing * BarSize.Y);
        sprite.Size = BarSize;
    }

    private void RebuildLabelColumn(bool isFull, int percent)
    {
        foreach (var digit in _digitSprites)
            digit.QueueFree();

        _digitSprites.Clear();

        foreach (var letter in _maxLetterSprites)
            letter.QueueFree();

        _maxLetterSprites.Clear();

        _tpLogo.Position = new Vector2(0f, LabelColumnOffsetY);
        var valueY = LabelColumnOffsetY + LogoSize.Y + LabelStackGap;

        if (isFull)
        {
            _digitRow.Visible = false;
            _percentSign.Visible = false;
            _maxColumn.Visible = true;
            _maxColumn.Position = new Vector2(0f, valueY);

            var y = 0f;
            AddMaxLetter(DanmakuTpBarAssets.MaxLetterM, MaxLetterSizeM, 0, ref y);
            AddMaxLetter(DanmakuTpBarAssets.MaxLetterA, MaxLetterSizeAx, 1, ref y);
            AddMaxLetter(DanmakuTpBarAssets.MaxLetterX, MaxLetterSizeAx, 2, ref y);

            y -= MaxLetterGap;
            _maxColumn.CustomMinimumSize = new Vector2(
                MaxLetterSizeAx.X + (MaxLetterCount - 1) * MaxLetterSlopeStepX,
                y);
            _maxColumn.Size = _maxColumn.CustomMinimumSize;
            return;
        }

        _maxColumn.Visible = false;
        _digitRow.Visible = true;
        _percentSign.Visible = true;

        var text = percent.ToString();
        var x = 0f;
        foreach (var ch in text)
        {
            if (ch is < '0' or > '9')
                continue;

            var digit = ch - '0';
            var sprite = CreateSprite(DanmakuTpBarAssets.DigitPath(digit), new Vector2(x, 0f), DigitSize);
            _digitRow.AddChildSafely(sprite);
            _digitSprites.Add(sprite);
            x += DigitSize.X + DigitGap;
        }

        if (x > 0f)
            x -= DigitGap;

        _digitRow.CustomMinimumSize = new Vector2(x, DigitSize.Y);
        _digitRow.Size = _digitRow.CustomMinimumSize;

        var offsetX = percent >= 100 ? ThreeDigitLabelOffsetX : 0f;
        _digitRow.Position = new Vector2(offsetX, valueY);
        _percentSign.Position = new Vector2(0f, valueY + DigitSize.Y + LabelStackGap);
    }

    private void AddMaxLetter(string path, Vector2 size, int rowIndex, ref float y)
    {
        var x = rowIndex * MaxLetterSlopeStepX;
        var sprite = CreateSprite(path, new Vector2(x, y), size);
        _maxColumn.AddChildSafely(sprite);
        _maxLetterSprites.Add(sprite);
        y += size.Y + MaxLetterGap;
    }

    private void TryDebugAdjustTp()
    {
        if (!Node.Visible || StrControlsPanel.IsOpen)
            return;

        var settings = DanmakuInput.GetSettings();
        var shift = DanmakuInput.IsAnyHeld(settings.TpBoost);
        var step = shift ? 16f : 4f;

        var rightDown = DanmakuInput.IsAnyHeld(settings.TpUp);
        if (rightDown && !_bracketRightWasDown)
            DanmakuTensionPoints.AddPercent(step);

        _bracketRightWasDown = rightDown;

        var leftDown = DanmakuInput.IsAnyHeld(settings.TpDown);
        if (leftDown && !_bracketLeftWasDown)
            DanmakuTensionPoints.RemovePercent(step);

        _bracketLeftWasDown = leftDown;
    }

    private void ListenForViewportResize()
    {
        if (_viewportResizeHooked)
            return;

        var viewport = Node.GetViewport();
        if (viewport == null)
            return;

        viewport.Connect(Viewport.SignalName.SizeChanged, Callable.From(SyncLayoutToViewport));
        _viewportResizeHooked = true;
    }

    private void SetFrameSignalConnected(bool connected)
    {
        if (connected)
        {
            if (!GodotObject.IsInstanceValid(Node) || !Node.IsInsideTree())
                return;

            var tree = Node.GetTree();
            if (tree == null)
                return;

            _processFrameTree = tree;
            _processFrameCallable ??= Callable.From(OnProcessFrameSignal);

            if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
                tree.Connect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
            return;
        }

        var disconnectTree = _processFrameTree;
        _processFrameTree = null;
        if (disconnectTree == null || !_processFrameCallable.HasValue)
            return;

        if (disconnectTree.IsConnected(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value))
            disconnectTree.Disconnect(SceneTree.SignalName.ProcessFrame, _processFrameCallable.Value);
    }
}
