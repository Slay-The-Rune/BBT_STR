using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat;

/// <summary>
/// Deltarune 式全员死亡决策 UI：上部 <c>gameover.png</c>（3/8 屏高）+ 下部再战 / 放弃。
/// 多人模式下选项右侧显示投票者头像（2×3 网格），全员投完后由主机计票。
/// </summary>
internal sealed class DanmakuDeathDecisionPopup
{
    internal enum Choice
    {
        Retry,
        GiveUp,
    }

    private const string GameOverTexturePath = "res://BBT_STR/images/danmaku/gameover.png";

    private const string VonwaonFontPath = "res://BBT_STR/fonts/VonwaonBitmap-16px/VonwaonBitmap-16px.ttf";

    private const float TitleHeightFraction = 1f / 3f;

    private const float TitleTopFraction = 0.1f;

    private const float TitleHorizontalAnchor = 0.5f;

    private const float TitleOffsetXPx = 0f;

    private const float TitleOffsetYPx = 0f;

    private const float TitleFadeSeconds = 0.7f;

    private const float OptionFadeSeconds = 0.8f;

    private const float OptionFadeDelaySeconds = 0.22f;

    private const int VoteIconColumns = 3;

    private const int VoteIconRows = 2;

    private static readonly Color NormalTextColor = Colors.White;

    private static readonly Color HoverTextColor = new("fdfc00");

    private const string MultiplayerRetryDisabledNotice = "精力不足 以后再鸽";

    private static readonly Color DisabledTextColor = new(0.55f, 0.55f, 0.55f, 0.75f);

    private static DanmakuDeathDecisionPopup? _activePopup;

    private TaskCompletionSource<Choice>? _choiceTcs;

    private TextureRect _title = null!;

    private OptionButton _retryButton = null!;

    private OptionButton _giveUpButton = null!;

    private Label? _retryDisabledNotice;

    private bool _multiplayerMode;

    private bool _wasMouseDown;

    internal Control Node { get; }

    private DanmakuDeathDecisionPopup(Control node) => Node = node;

    internal static async Task<Choice> ShowAndWaitAsync()
    {
        if (_activePopup != null && GodotObject.IsInstanceValid(_activePopup.Node))
            return await _activePopup.WaitForChoiceAsync();

        DanmakuDeathPresentationHost.EnsureAttached();

        var node = new Control
        {
            Name = "DanmakuDeathDecisionPopup",
            MouseFilter = Control.MouseFilterEnum.Stop,
            ProcessMode = Godot.Node.ProcessModeEnum.Always,
            ZIndex = DanmakuDeathPresentationHost.DecisionZIndex,
        };

        var popup = new DanmakuDeathDecisionPopup(node);
        popup._multiplayerMode = IsMultiplayer();
        popup.BuildUi();
        node.TreeExiting += popup.OnTreeExiting;

        DanmakuDeathPresentationHost.Instance.Node.AddChildSafely(node);
        popup.ListenForViewportResize();
        popup.SyncLayout();
        _activePopup = popup;
        Callable.From(popup.SyncLayout).CallDeferred();
        popup.PlayRevealAnimation();

        if (popup._multiplayerMode)
        {
            var combatState = CombatManager.Instance?.DebugOnlyGetState();
            if (combatState != null)
            {
                DanmakuDeathDecisionVoteSync.Begin(combatState.Players);
                DanmakuDeathDecisionVoteSync.VotesChanged += popup.OnVotesChanged;
                DanmakuDeathDecisionVoteSync.Resolved += popup.OnVoteResolved;
                popup.RefreshVoteIcons();
            }
        }

        var choiceTask = popup.WaitForChoiceAsync();
        _ = TaskHelper.RunSafely(popup.PollHoverUntilChoiceAsync(choiceTask));
        return await choiceTask;
    }

    internal static void Dismiss()
    {
        if (_activePopup == null || !GodotObject.IsInstanceValid(_activePopup.Node))
            return;

        _activePopup.UnhookVoteSync();
        _activePopup.Node.QueueFree();
        _activePopup = null;
    }

    private void OnTreeExiting()
    {
        UnhookVoteSync();
        if (_activePopup == this)
            _activePopup = null;
    }

    private void UnhookVoteSync()
    {
        DanmakuDeathDecisionVoteSync.VotesChanged -= OnVotesChanged;
        DanmakuDeathDecisionVoteSync.Resolved -= OnVoteResolved;
        DanmakuDeathDecisionVoteSync.Reset();
    }

    private void OnVotesChanged() => RefreshVoteIcons();

    private void OnVoteResolved(Choice choice) => ResolveChoice(choice);

    private Task<Choice> WaitForChoiceAsync()
    {
        _choiceTcs = new TaskCompletionSource<Choice>();
        return _choiceTcs.Task;
    }

    private void BuildUi()
    {
        Node.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _title = new TextureRect
        {
            Name = "GameOverTitle",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Modulate = Colors.Transparent,
        };
        if (ResourceLoader.Exists(GameOverTexturePath))
            _title.Texture = GD.Load<Texture2D>(GameOverTexturePath);

        var font = ResourceLoader.Exists(VonwaonFontPath) ? GD.Load<Font>(VonwaonFontPath) : null;

        _retryButton = new OptionButton("再战", font, OnRetryPressed, _multiplayerMode);
        _giveUpButton = new OptionButton("放弃", font, OnGiveUpPressed, _multiplayerMode);
        _retryButton.Modulate = Colors.Transparent;
        _giveUpButton.Modulate = Colors.Transparent;

        if (_multiplayerMode)
        {
            _retryDisabledNotice = new Label
            {
                Name = "RetryDisabledNotice",
                Text = MultiplayerRetryDisabledNotice,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = Colors.Transparent,
            };
            if (font != null)
                _retryDisabledNotice.AddThemeFontOverride(ThemeConstants.Label.Font, font);
            _retryButton.SetDisabled(true);
        }

        Node.AddChildSafely(_title);
        if (_retryDisabledNotice != null)
            Node.AddChildSafely(_retryDisabledNotice);
        Node.AddChildSafely(_retryButton.Node);
        Node.AddChildSafely(_giveUpButton.Node);
    }

    private void RefreshVoteIcons()
    {
        if (!_multiplayerMode)
            return;

        var retryVoters = DanmakuDeathDecisionVoteSync.GetPlayersForChoice(Choice.Retry);
        var giveUpVoters = DanmakuDeathDecisionVoteSync.GetPlayersForChoice(Choice.GiveUp);

        _retryButton.RefreshVoteIcons(retryVoters);
        _giveUpButton.RefreshVoteIcons(giveUpVoters);

        // 投票后才创建 TextureRect；须重新布局以设置 icon 尺寸（否则为 0×0 不可见）。
        SyncLayout();
        UpdateLocalSelectionHighlight();

        #region agent log
        DanmakuSyncDebugLog.Write(
            "DanmakuDeathDecisionPopup.cs:RefreshVoteIcons",
            "vote icons refreshed",
            new
            {
                voteSyncActive = DanmakuDeathDecisionVoteSync.IsActive,
                retryCount = retryVoters.Count,
                giveUpCount = giveUpVoters.Count,
                retryIconSizes = _retryButton.DescribeVoteIconSizes(),
                giveUpIconSizes = _giveUpButton.DescribeVoteIconSizes(),
                netRole = RunManager.Instance?.NetService.Type.ToString(),
            },
            "I");
        #endregion
    }

    private void UpdateLocalSelectionHighlight()
    {
        if (!_multiplayerMode)
            return;

        var combatState = CombatManager.Instance?.DebugOnlyGetState();
        if (combatState == null)
            return;

        var localPlayer = LocalContext.GetMe(combatState);
        if (localPlayer == null)
            return;

        var localVote = DanmakuDeathDecisionVoteSync.GetVote(localPlayer);
        _retryButton.SetSelected(localVote == Choice.Retry);
        _giveUpButton.SetSelected(localVote == Choice.GiveUp);
    }

    private void PlayRevealAnimation()
    {
        var tween = Node.CreateTween().SetParallel(true);
        tween.TweenProperty(_title, "modulate:a", 1f, TitleFadeSeconds)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(_retryButton.Node, "modulate:a", 1f, OptionFadeSeconds)
            .SetDelay(OptionFadeDelaySeconds)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Cubic);
        if (_retryDisabledNotice != null)
        {
            tween.TweenProperty(_retryDisabledNotice, "modulate:a", 1f, OptionFadeSeconds)
                .SetDelay(OptionFadeDelaySeconds)
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Cubic);
        }
        tween.TweenProperty(_giveUpButton.Node, "modulate:a", 1f, OptionFadeSeconds)
            .SetDelay(OptionFadeDelaySeconds)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Cubic);
    }

    private void SyncLayout()
    {
        if (!Node.IsInsideTree())
            return;

        var viewport = Node.GetViewportRect().Size;
        if (viewport == Vector2.Zero)
            viewport = new Vector2(1920f, 1080f);

        Node.Position = Vector2.Zero;
        Node.Size = viewport;

        var titleHeight = viewport.Y * TitleHeightFraction;
        var titleWidth = titleHeight;
        if (_title.Texture != null)
        {
            var textureSize = _title.Texture.GetSize();
            if (textureSize.Y > 0f)
                titleWidth = titleHeight * (textureSize.X / textureSize.Y);
        }

        _title.Position = new Vector2(
            viewport.X * TitleHorizontalAnchor - titleWidth * TitleHorizontalAnchor + TitleOffsetXPx,
            viewport.Y * TitleTopFraction + TitleOffsetYPx);
        _title.Size = new Vector2(titleWidth, titleHeight);

        var optionAreaTop = viewport.Y * 0.5f;
        var optionAreaHeight = viewport.Y - optionAreaTop;
        var optionWidth = _multiplayerMode
            ? Mathf.Min(viewport.X * 0.38f, 440f)
            : Mathf.Min(viewport.X * 0.28f, 280f);
        var optionHeight = Mathf.Min(optionAreaHeight * 0.42f, 160f);
        var gap = Mathf.Max(viewport.X * 0.08f, 48f);
        var centerY = optionAreaTop + optionAreaHeight * 0.5f;
        var leftX = viewport.X * 0.5f - gap * 0.5f - optionWidth;
        var rightX = viewport.X * 0.5f + gap * 0.5f;

        _retryButton.ConfigureLayout(
            new Vector2(leftX, centerY - optionHeight * 0.5f),
            new Vector2(optionWidth, optionHeight));
        _giveUpButton.ConfigureLayout(
            new Vector2(rightX, centerY - optionHeight * 0.5f),
            new Vector2(optionWidth, optionHeight));

        if (_retryDisabledNotice != null)
        {
            var noticeHeight = Mathf.Min(optionAreaHeight * 0.12f, 36f);
            var noticeFontSize = Mathf.Max(10, Mathf.RoundToInt(noticeHeight * 0.72f));
            _retryDisabledNotice.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, noticeFontSize);
            _retryDisabledNotice.AddThemeColorOverride(ThemeConstants.Label.FontColor, DisabledTextColor);
            _retryDisabledNotice.Position = new Vector2(leftX, centerY - optionHeight * 0.5f - noticeHeight - 6f);
            _retryDisabledNotice.Size = new Vector2(optionWidth, noticeHeight);
        }
    }

    private void ListenForViewportResize()
    {
        var viewport = Node.GetViewport();
        if (viewport == null)
            return;

        viewport.Connect(Viewport.SignalName.SizeChanged, Callable.From(SyncLayout));
    }

    private void OnRetryPressed()
    {
        if (_multiplayerMode)
            return;

        HandleOptionPressed(Choice.Retry);
    }

    private void OnGiveUpPressed() => HandleOptionPressed(Choice.GiveUp);

    private void HandleOptionPressed(Choice choice)
    {
        if (_multiplayerMode && choice == Choice.Retry)
            return;
        if (_multiplayerMode)
        {
            DanmakuDeathDecisionVoteSync.SubmitLocalVote(choice);
            RefreshVoteIcons();
            return;
        }

        ResolveChoice(choice);
    }

    private void ResolveChoice(Choice choice)
    {
        if (_choiceTcs == null || _choiceTcs.Task.IsCompleted)
            return;

        _choiceTcs.TrySetResult(choice);
    }

    private async Task PollHoverUntilChoiceAsync(Task<Choice> choiceTask)
    {
        while (!choiceTask.IsCompleted && GodotObject.IsInstanceValid(Node))
        {
            await Node.AwaitProcessFrame();
            var mousePos = Node.GetGlobalMousePosition();
            _retryButton.UpdateHover(mousePos, fromInput: false);
            _giveUpButton.UpdateHover(mousePos, fromInput: false);

            var mouseDown = Input.IsMouseButtonPressed(MouseButton.Left);
            if (mouseDown && !_wasMouseDown)
            {
                if (!_multiplayerMode && _retryButton.GetGlobalRect().HasPoint(mousePos))
                    OnRetryPressed();
                else if (_giveUpButton.GetGlobalRect().HasPoint(mousePos))
                    OnGiveUpPressed();
            }

            _wasMouseDown = mouseDown;
        }
    }

    private static bool IsMultiplayer() =>
        RunManager.Instance?.NetService.Type.IsMultiplayer() == true;

    private sealed class OptionButton
    {
        private readonly Label _label;

        private readonly Action _onPressed;

        private readonly bool _multiplayerMode;

        private readonly GridContainer _voteIconGrid;

        private readonly List<TextureRect> _voteIcons = [];

        private bool _hovered;

        private bool _selected;

        private bool _disabled;

        internal Control Node { get; }

        internal Color Modulate
        {
            get => Node.Modulate;
            set => Node.Modulate = value;
        }

        internal OptionButton(
            string text,
            Font? font,
            Action onPressed,
            bool multiplayerMode)
        {
            _onPressed = onPressed;
            _multiplayerMode = multiplayerMode;
            Node = new Control
            {
                MouseFilter = Control.MouseFilterEnum.Stop,
                FocusMode = Control.FocusModeEnum.None,
                ProcessMode = Godot.Node.ProcessModeEnum.Always,
            };

            _label = new Label
            {
                Name = "Label",
                Text = text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            if (font != null)
                _label.AddThemeFontOverride(ThemeConstants.Label.Font, font);

            _voteIconGrid = new GridContainer
            {
                Name = "VoteIcons",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Columns = VoteIconColumns,
                Visible = multiplayerMode,
            };

            Node.AddChildSafely(_label);
            Node.AddChildSafely(_voteIconGrid);
            Node.GuiInput += OnGuiInput;
        }

        internal void SetDisabled(bool disabled)
        {
            _disabled = disabled;
            Node.MouseFilter = disabled
                ? Control.MouseFilterEnum.Ignore
                : Control.MouseFilterEnum.Stop;
            UpdateLabelColor();
        }

        internal void ConfigureLayout(Vector2 position, Vector2 size)
        {
            Node.Position = position;
            Node.Size = size;
            Node.CustomMinimumSize = size;

            var fontSize = Mathf.RoundToInt(size.Y * 0.42f);
            _label.AddThemeFontSizeOverride(ThemeConstants.Label.FontSize, fontSize);

            if (_multiplayerMode)
            {
                var iconSize = Mathf.Max(12f, size.Y * 0.36f);
                var gridWidth = iconSize * VoteIconColumns + 4f * (VoteIconColumns - 1);
                var gridHeight = iconSize * VoteIconRows + 4f * (VoteIconRows - 1);
                var labelWidth = Mathf.Max(size.X * 0.34f, fontSize * 2f);

                _label.Position = new Vector2(0f, 0f);
                _label.Size = new Vector2(labelWidth, size.Y);

                _voteIconGrid.Position = new Vector2(labelWidth + 6f, (size.Y - gridHeight) * 0.5f);
                _voteIconGrid.CustomMinimumSize = new Vector2(gridWidth, gridHeight);

                foreach (var icon in _voteIcons)
                {
                    icon.CustomMinimumSize = new Vector2(iconSize, iconSize);
                    icon.Size = new Vector2(iconSize, iconSize);
                }
            }
            else
            {
                _label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            }

            UpdateLabelColor();
        }

        internal void RefreshVoteIcons(IReadOnlyList<Player> voters)
        {
            if (!_multiplayerMode)
                return;

            while (_voteIcons.Count > voters.Count)
            {
                var last = _voteIcons[^1];
                _voteIcons.RemoveAt(_voteIcons.Count - 1);
                last.QueueFree();
            }

            while (_voteIcons.Count < voters.Count)
            {
                var icon = new TextureRect
                {
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                };
                _voteIconGrid.AddChildSafely(icon);
                _voteIcons.Add(icon);
            }

            for (var i = 0; i < voters.Count; i++)
                _voteIcons[i].Texture = DanmakuDeathDecisionCharacterIcons.TryLoad(voters[i]);
        }

        internal string DescribeVoteIconSizes()
        {
            if (_voteIcons.Count == 0)
                return "none";

            var first = _voteIcons[0];
            return $"{_voteIcons.Count}@{first.Size.X:F0}x{first.Size.Y:F0},tex={first.Texture != null}";
        }

        internal void SetSelected(bool selected)
        {
            _selected = selected;
            UpdateLabelColor();
        }

        internal Rect2 GetGlobalRect() => Node.GetGlobalRect();

        internal void UpdateHover(Vector2 globalMousePos, bool fromInput)
        {
            var hoveredNow = GetGlobalRect().HasPoint(globalMousePos);
            if (hoveredNow == _hovered)
                return;

            _hovered = hoveredNow;
            UpdateLabelColor();
        }

        private void UpdateLabelColor()
        {
            if (_disabled)
            {
                _label.SelfModulate = DisabledTextColor;
                return;
            }

            var color = _hovered || _selected ? HoverTextColor : NormalTextColor;
            _label.SelfModulate = color;
        }

        private void OnGuiInput(InputEvent @event)
        {
            if (_disabled)
                return;
            if (@event is InputEventMouse mouseEvent)
                UpdateHover(mouseEvent.GlobalPosition, fromInput: true);

            if (@event is InputEventMouseButton mouseButton
                && mouseButton.ButtonIndex == MouseButton.Left
                && mouseButton.Pressed)
            {
                _onPressed();
            }
        }
    }
}
