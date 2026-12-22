using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace BBT_STR.Combat;

/// <summary>战斗中的双半魂。输入、弹伤和联机位置仍以原玩家为单位。</summary>
internal sealed class DanmakuSplitSoulSession : IDisposable
{
    private const float BattleGap = 160f;

    private const float WrapSeconds = 0.22f;
    private const float FlySeconds = 0.26f;
    internal const float PackedBorder = 4f;
    private const float PackedPadding = 6f;
    private const float HoverX = 29f;
    private const float HoverClearance = 36f;

    private readonly DanmakuArena _arena;
    private readonly Control _fieldFrames;
    private readonly Control _transitionLayer;
    private readonly Control _hoverLayer;
    private readonly DanmakuSplitSoulFrame _leftFrame;
    private readonly DanmakuSplitSoulFrame _rightFrame;
    private readonly List<(DanmakuSoul Left, DanmakuSoul Right)> _pairs = [];
    private readonly List<ParkedHalf> _parked = [];
    private readonly Callable _followHover;
    private SceneTree? _hoverTree;
    private bool _firstCutPacked;
    private bool _firstCutReachedHover;
    private bool _disposed;

    internal Creature Boss { get; }
    internal Rect2 LeftBounds { get; private set; }
    internal Rect2 RightBounds { get; private set; }
    internal Task? DeathPlayback { get; private set; }
    internal DanmakuVantomSpinFrame? SharedFrame { get; private set; }

    internal static float DefaultFrameWidth => DanmakuArena.ArenaSize - DanmakuArena.FrameBorderWidth * 2f;

    internal static Vector2 OuterSize => ComputeOuterSize(DefaultFrameWidth);

    internal static Vector2 ComputeOuterSize(float frameWidth) =>
        new((frameWidth + DanmakuArena.FrameBorderWidth * 2f) * 2f + BattleGap, DanmakuArena.ArenaSize);

    // 右框复用纵切和长枪数据，旋转为横向出招。
    internal static Transform2D TurnAcross(Rect2 bounds)
    {
        var center = bounds.GetCenter();
        return new Transform2D(Vector2.Down, Vector2.Left, center - new Vector2(-center.Y, center.X));
    }

    internal DanmakuSplitSoulSession(DanmakuArena arena, Creature boss)
    {
        _arena = arena;
        Boss = boss;
        SetFieldBounds(DefaultFrameWidth, 0f);

        _fieldFrames = new Control { Name = "SplitSoulFrames", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1 };
        arena.Interior.AddChild(_fieldFrames);
        _leftFrame = new DanmakuSplitSoulFrame(_fieldFrames, isLeft: true);
        _rightFrame = new DanmakuSplitSoulFrame(_fieldFrames, isLeft: false);
        SetFieldFrames();

        // 回合间主框隐藏。独立演出层同时容纳头顶框和合魂演出。
        _transitionLayer = new Control { Name = "SplitSoulTransitions", MouseFilter = Control.MouseFilterEnum.Ignore };
        arena.Node.AddSibling(_transitionLayer);
        SetOverlayBlocked(DanmakuArenaHost.IsOverlayBlocking());
        _hoverLayer = new Control { Name = "SplitSoulHover", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _transitionLayer.AddChild(_hoverLayer);
        _followHover = Callable.From(FollowPlayerAnchors);
        _hoverLayer.TreeExiting += StopHoverTracking;

        arena.SplitSouls = this;
        foreach (var soul in arena.Souls)
            AttachPlayer(soul);
    }

    internal void SetOverlayBlocked(bool blocked)
    {
        if (!_disposed && IsAttached(_transitionLayer))
            _transitionLayer.Visible = !blocked;
    }

    private void AttachPlayer(DanmakuSoul left)
    {
        if (!IsAttached(left.Node) || left.RightHalf != null)
            return;

        _pairs.Add((left, AttachHalf(_arena, left, LeftBounds, RightBounds)));
    }

    // Same pair and field geometry without the boss, player anchors or room transitions.
    internal static void AttachPracticePair(DanmakuArena arena, DanmakuSoul soul)
    {
        arena.SetDefaultChromeVisible(false);
        var (left, right) = FieldBounds(DefaultFrameWidth, 0f);
        var border = DanmakuArena.FrameBorderWidth;
        new DanmakuSplitSoulFrame(arena.Interior, true).SetRect(left.Grow(border), border);
        new DanmakuSplitSoulFrame(arena.Interior, false).SetRect(right.Grow(border), border);
        AttachHalf(arena, soul, left, right);
    }

    internal static void ResetPracticePair(DanmakuSoul soul)
    {
        var (left, right) = FieldBounds(DefaultFrameWidth, 0f);
        soul.ConfigurePlayableBounds(left);
        soul.RightHalf!.ConfigurePlayableBounds(right);
        soul.ResetPracticePair();
    }

    private static DanmakuSoul AttachHalf(DanmakuArena arena, DanmakuSoul left, Rect2 leftBounds, Rect2 rightBounds)
    {
        var right = DanmakuSoul.Create();
        right.Node.Name = $"RightHalf_{left.BoundPlayerNetId}";
        right.Node.ZIndex = left.Node.ZIndex;
        arena.Interior.AddChild(right.Node);
        if (left.WholeSpriteTexture is { } texture)
            right.ApplyExternalSoulTexture(texture);
        left.ConfigurePlayableBounds(leftBounds);
        right.ConfigurePlayableBounds(rightBounds);
        left.SetHorizontalHalf(DanmakuSoulHalf.Left);
        right.SetHorizontalHalf(DanmakuSoulHalf.Right);
        left.SnapToPlayableCenter();
        right.SnapToPlayableCenter();
        left.SetRightHalf(right);
        return right;
    }

    internal float BeginFirstCutDrop(Vector2 seam, Vector2 landingOffset)
    {
        _firstCutPacked = true;
        _fieldFrames.Hide();
        _hoverLayer.Show();
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse() * _arena.Interior.GetGlobalTransform();
        foreach (var (left, right) in _pairs)
        {
            PackCutHalf(left, LeftBounds, isLeft: true);
            PackCutHalf(right, RightBounds, isLeft: false);
        }
        return _parked.Select(half => half.StartRect.Size.Y).DefaultIfEmpty(0f).Max();

        void PackCutHalf(DanmakuSoul soul, Rect2 bounds, bool isLeft)
        {
            if (!IsAttached(soul.Node) || !soul.ParticipatesInDanmaku)
                return;

            var visual = soul.GetVisibleHeartBoundsInNode();
            var entry = bounds.GetCenter() - visual.GetCenter();
            var x = isLeft ? seam.X - visual.End.X - PackedPadding : seam.X - visual.Position.X + PackedPadding;
            var start = PackedAt(soul, toHover * new Vector2(x, seam.Y - visual.GetCenter().Y));
            var landing = new Rect2(start.Position + OutwardOffset(landingOffset, isLeft), start.Size);
            soul.ReparentTo(_hoverLayer);
            var frame = new DanmakuSplitSoulFrame(_hoverLayer, isLeft);
            frame.Node.Visible = soul.Node.Visible;
            _parked.Add(new ParkedHalf(soul, frame, entry, start, landing, isLeft));
        }
    }

    internal void DrawFirstCutDrop(Vector2 offset, float edgeProgress)
    {
        if (_disposed || DeathPlayback != null)
            return;

        foreach (var half in _parked)
        {
            var rect = half.StartRect;
            rect.Position += OutwardOffset(offset, half.IsLeft);
            PositionPackedHalf(half, rect, 0f);
            half.Frame.GrowInnerEdge(edgeProgress);
        }
    }

    internal void DrawFirstCutReturn(Vector2 exitVelocity, float duration, float t)
    {
        if (_disposed || DeathPlayback != null)
            return;

        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse();
        foreach (var half in _parked)
        {
            var rect = half.PackedRect;
            var velocity = OutwardOffset(exitVelocity, half.IsLeft);
            UpdateHoverAnchor(half, toHover);
            var destination = half.HoverAnchor is Vector2 anchor
                ? anchor - rect.Size * 0.5f
                : rect.Position + velocity * (duration * 0.25f);

            // 起点切线继承坠落速度，曲线会在划出低弧后自然回升。
            var ease = t * t * (3f - 2f * t);
            var tangent = t * (1f - t) * (1f - t);
            rect.Position = rect.Position.Lerp(destination, ease) + velocity * (duration * tangent);
            PositionPackedHalf(half, rect, 0f);
            half.Frame.GrowInnerEdge(1f);
        }

        _firstCutReachedHover = t >= 1f;
    }

    private static Vector2 OutwardOffset(Vector2 offset, bool isLeft) =>
        new(isLeft ? -offset.X : offset.X, offset.Y);

    internal async Task ParkAsync()
    {
        if (DeathPlayback != null || _disposed)
            return;

        var border = DanmakuArena.FrameBorderWidth;
        var shared = SharedFrame;
        if (!_firstCutPacked)
        {
            foreach (var (left, right) in _pairs)
            {
                ParkHalf(left, ExitBounds(left, LeftBounds), isLeft: true);
                ParkHalf(right, ExitBounds(right, RightBounds), isLeft: false);
            }
        }
        else
        {
            for (var i = 0; i < _parked.Count; i++)
            {
                var half = _parked[i];
                half.Soul.ClearHitFlashVisual();
                half.Frame.GrowInnerEdge(1f);
                if (!_firstCutReachedHover)
                    _parked[i] = half with { PackedRect = new Rect2(half.Frame.Node.Position, half.Frame.Node.Size) };
            }
        }

        _fieldFrames.Hide();
        if (shared == null)
            _arena.Node.Hide();
        _hoverLayer.Show();
        if (!_firstCutPacked && !await AnimateAsync(WrapSeconds, t =>
            {
                foreach (var half in _parked)
                {
                    half.Frame.SetRect(LerpRect(half.StartRect, half.PackedRect, t), Mathf.Lerp(border, PackedBorder, t));
                    if (shared != null)
                        half.Frame.Node.Modulate = Colors.White with { A = t };
                }
                shared?.Fade(1f - t);
            }))
            return;

        if (shared != null)
        {
            _arena.Node.Hide();
            ReleaseSharedFrame();
        }
        if (_firstCutReachedHover || await AnimateAsync(FlySeconds, t => MoveParkedHalves(t)))
            StartHoverTracking();

        Rect2 ExitBounds(DanmakuSoul soul, Rect2 bounds) => shared == null
            ? bounds.Grow(border)
            : soul.GetPlayableClampWorldRect().Grow(23f);
    }

    private void ParkHalf(DanmakuSoul soul, Rect2 bounds, bool isLeft)
    {
        if (!IsAttached(soul.Node) || !soul.ParticipatesInDanmaku)
            return;

        // 回合结束会停掉闪烁刷新；受击若落在结束前，变暗帧会留在小框里。
        soul.ClearHitFlashVisual();
        var fieldPosition = soul.Node.Position;
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse() * _arena.Interior.GetGlobalTransform();
        soul.ReparentTo(_hoverLayer);
        soul.Node.Position = toHover * fieldPosition;
        var frame = new DanmakuSplitSoulFrame(_hoverLayer, isLeft);
        frame.Node.Visible = soul.Node.Visible;
        if (SharedFrame != null)
            frame.Node.Modulate = Colors.Transparent;
        var packed = PackedAt(soul, soul.Node.Position);
        _parked.Add(new ParkedHalf(soul, frame, fieldPosition, toHover * bounds, packed, isLeft));
    }

    private void MoveParkedHalves(float t, float hoverDelta = 0f)
    {
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse();
        foreach (var half in _parked)
        {
            var rect = half.PackedRect;
            UpdateHoverAnchor(half, toHover);

            var rotation = 0f;
            if (half.HoverAnchor is Vector2 anchor)
            {
                var hover = half.AdvanceHover(hoverDelta);
                rect.Position = rect.Position.Lerp(anchor - rect.Size * 0.5f, t) + hover.Offset;
                rotation = hover.Rotation;
            }

            PositionPackedHalf(half, rect, rotation);
        }
    }

    private static void UpdateHoverAnchor(ParkedHalf half, Transform2D toHover)
    {
        if (half.Soul.BoundPlayerNetId is ulong netId
            && DanmakuPlayerAnchor.TryGetHeadGlobalForNetId(netId) is Vector2 head)
        {
            var clearance = HoverClearance + half.PackedRect.Size.Y * 0.5f;
            half.HoverAnchor = toHover * head + new Vector2(half.IsLeft ? -HoverX : HoverX, -clearance);
        }
    }

    internal async Task EnterAsync(float frameWidth, float shiftLeftPx, (Rect2 Top, Rect2 Bottom)? stacked = null)
    {
        StopHoverTracking();
        ReleaseSharedFrame();
        var previousLeftCenter = LeftBounds.GetCenter();
        var previousRightCenter = RightBounds.GetCenter();
        if (stacked is { } frames)
        {
            (LeftBounds, RightBounds) = frames;
            _arena.SetDefaultChromeVisible(false);
        }
        else
            SetFieldBounds(frameWidth, shiftLeftPx);
        var leftDelta = LeftBounds.GetCenter() - previousLeftCenter;
        var rightDelta = RightBounds.GetCenter() - previousRightCenter;
        SetFieldFrames();

        _arena.BindSoulsToPlayers();
        foreach (var soul in _arena.Souls)
        {
            if (soul.RightHalf != null && soul.Node.GetParent() == _arena.Interior)
                soul.Node.Position += leftDelta;
            if (soul.RightHalf is { } right && right.Node.GetParent() == _arena.Interior)
                right.Node.Position += rightDelta;
            AttachPlayer(soul);
            soul.SetMovingSplitNetworkSpace(stacked.HasValue);
        }

        var border = DanmakuArena.FrameBorderWidth;
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse() * _arena.Interior.GetGlobalTransform();
        var flights = _parked.Select(half => (
            Half: half,
            Start: new Rect2(half.Frame.Node.Position, half.Frame.Node.Size),
            StartRotation: half.Frame.Node.Rotation,
            Packed: PackedAt(half.Soul, toHover * EntryPosition(half)),
            Field: toHover * (half.IsLeft ? LeftBounds : RightBounds).Grow(border))).ToArray();

        if (_parked.Count > 0)
        {
            if (!await AnimateAsync(FlySeconds, t =>
                {
                    foreach (var flight in flights)
                        if (IsAttached(flight.Half.Frame.Node))
                            PositionPackedHalf(flight.Half, LerpRect(flight.Start, flight.Packed, t),
                                Mathf.Lerp(flight.StartRotation, 0f, t));
                }))
                return;

            if (!await AnimateAsync(WrapSeconds, t =>
                {
                    foreach (var flight in flights)
                        if (IsAttached(flight.Half.Frame.Node))
                            flight.Half.Frame.SetRect(
                                LerpRect(flight.Packed, flight.Field, t), Mathf.Lerp(PackedBorder, border, t));
                }))
                return;
        }

        foreach (var half in _parked)
        {
            if (IsAttached(half.Soul.Node))
            {
                half.Soul.ReparentTo(_arena.Interior);
                half.Soul.Node.Position = EntryPosition(half);
                half.Soul.Node.PivotOffset = Vector2.Zero;
            }
            Free(half.Frame.Node);
        }
        _parked.Clear();
        _firstCutPacked = false;
        _firstCutReachedHover = false;
        _hoverLayer.Hide();
        ApplyMovementBounds();
        _fieldFrames.Show();

        Vector2 EntryPosition(ParkedHalf half)
        {
            var bounds = half.IsLeft ? LeftBounds : RightBounds;
            var visual = half.Soul.GetPlayableClampBoundsInNode();
            var shifted = stacked.HasValue ? bounds.GetCenter() - visual.GetCenter()
                : half.FieldPosition + (half.IsLeft ? leftDelta : rightDelta);
            return shifted.Clamp(bounds.Position - visual.Position, bounds.End - visual.End);
        }
    }

    internal void MoveFrames(Rect2 top, Rect2 bottom)
    {
        if (_disposed || DeathPlayback != null)
            return;

        var topDelta = top.Position - LeftBounds.Position;
        var bottomDelta = bottom.Position - RightBounds.Position;
        (LeftBounds, RightBounds) = (top, bottom);
        SetFieldFrames();
        foreach (var (left, right) in _pairs)
        {
            Carry(left, top, topDelta);
            Carry(right, bottom, bottomDelta);
        }

        static void Carry(DanmakuSoul half, Rect2 bounds, Vector2 delta)
        {
            if (!IsAttached(half.Node) || !half.ParticipatesInDanmaku)
                return;
            half.Node.Position += delta;
            half.ConfigurePlayableBounds(bounds);
            half.ClampIntoPlayable();
        }
    }

    internal async Task EnterSharedAsync()
    {
        StopHoverTracking();
        _fieldFrames.Hide();
        _arena.SetDefaultChromeVisible(false);
        _arena.BindSoulsToPlayers();
        foreach (var soul in _arena.Souls)
        {
            AttachPlayer(soul);
            soul.SetMovingSplitNetworkSpace(false);
        }

        LeftBounds = RightBounds = _arena.BulletCoordinateBounds;
        var center = LeftBounds.GetCenter();
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse() * _arena.Interior.GetGlobalTransform();
        var flights = _parked.Select(half =>
        {
            var start = new Rect2(half.Frame.Node.Position, half.Frame.Node.Size);
            var packed = start;
            packed.Position = toHover * center - new Vector2(half.IsLeft ? packed.Size.X : 0f, packed.Size.Y * 0.5f);
            return (Half: half, Start: start, Packed: packed, Rotation: half.Frame.Node.Rotation);
        }).ToArray();

        if (flights.Length > 0 && !await AnimateEntryAsync(FlySeconds, t =>
            {
                foreach (var flight in flights)
                    if (IsAttached(flight.Half.Frame.Node))
                        PositionPackedHalf(flight.Half, LerpRect(flight.Start, flight.Packed, t),
                            Mathf.Lerp(flight.Rotation, 0f, t));
            }))
            return;

        if (flights.Length > 0 && !await AnimateEntryAsync(0.12f, t =>
            {
                foreach (var flight in flights)
                    if (IsAttached(flight.Half.Frame.InnerEdge))
                        flight.Half.Frame.InnerEdge.Modulate = Colors.White with { A = 1f - t };
            }))
            return;

        var frame = SharedFrame = new DanmakuVantomSpinFrame(_arena);
        var packedSize = flights.Length == 0 ? new Vector2(62f, 39f) : new Vector2(
            flights.Max(flight => flight.Packed.Size.X) * 2f,
            flights.Max(flight => flight.Packed.Size.Y));
        frame.ExpandFrom(packedSize, 0f);
        foreach (var half in _parked)
        {
            if (IsAttached(half.Soul.Node))
            {
                half.Soul.ReparentTo(_arena.Interior);
                half.Soul.Node.Rotation = 0f;
                half.Soul.Node.PivotOffset = Vector2.Zero;
            }
            Free(half.Frame.Node);
        }
        _parked.Clear();
        _firstCutPacked = false;
        _firstCutReachedHover = false;
        _hoverLayer.Hide();

        if (!await AnimateEntryAsync(WrapSeconds, t =>
        {
            frame.ExpandFrom(packedSize, t);
            foreach (var (left, right) in _pairs)
            {
                Place(left, -1f, t);
                Place(right, 1f, t);
            }
        }))
            return;

        foreach (var (left, right) in _pairs)
        {
            left.SpinFrame = right.SpinFrame = frame;
            left.LatchSplitSwitchKey();
        }
        _arena.ConstrainVantomSpinSouls();

        Task<bool> AnimateEntryAsync(float seconds, Action<float> draw) => AnimateAsync(seconds, t =>
        {
            draw(t);
            if (_arena.LocalSoul is { ParticipatesInDanmaku: true } local
                && local.PollSplitSwitch(_arena.Node.IsVisibleInTree()))
                DanmakuSoulPositionSync.BroadcastParkedSwitch(local.ControlsRightHalf);
        });

        void Place(DanmakuSoul soul, float side, float t)
        {
            if (!IsAttached(soul.Node) || !soul.ParticipatesInDanmaku)
                return;
            var visual = soul.GetPlayableClampBoundsInNode();
            var offset = Mathf.Lerp(packedSize.X * 0.25f, 54f, t);
            soul.Node.Position = center + Vector2.Right * side * offset - visual.GetCenter();
        }
    }

    private void ReleaseSharedFrame()
    {
        if (SharedFrame is not { } frame)
            return;
        SharedFrame = null;
        foreach (var (left, right) in _pairs)
            left.SpinFrame = right.SpinFrame = null;
        if (GodotObject.IsInstanceValid(frame.Node))
            frame.Node.QueueFree();
    }

    private void SetFieldBounds(float frameWidth, float shiftLeftPx) =>
        (LeftBounds, RightBounds) = FieldBounds(frameWidth, shiftLeftPx);

    private static (Rect2 Left, Rect2 Right) FieldBounds(float frameWidth, float shiftLeftPx)
    {
        var size = new Vector2(frameWidth, DefaultFrameWidth);
        return (new Rect2(Vector2.Left * shiftLeftPx, size),
            new Rect2(Vector2.Right * (frameWidth + DanmakuArena.FrameBorderWidth * 2f + BattleGap), size));
    }

    private static Rect2 PackedAt(DanmakuSoul soul, Vector2 position)
    {
        var rect = soul.GetVisibleHeartBoundsInNode();
        rect.Position += position;
        return rect.Grow(PackedPadding);
    }

    private static void PositionPackedHalf(ParkedHalf half, Rect2 rect, float rotation)
    {
        var heartCenter = half.Soul.GetVisibleHeartBoundsInNode().GetCenter();
        half.Frame.SetRect(rect, PackedBorder, rotation);
        half.Soul.Node.PivotOffset = heartCenter;
        half.Soul.Node.Position = rect.GetCenter() - heartCenter;
        half.Soul.Node.Rotation = rotation;
    }

    private void SetFieldFrames()
    {
        var border = DanmakuArena.FrameBorderWidth;
        _leftFrame.SetRect(LeftBounds.Grow(border), border);
        _rightFrame.SetRect(RightBounds.Grow(border), border);
    }

    private void ApplyMovementBounds()
    {
        foreach (var (left, right) in _pairs)
        {
            left.ConfigurePlayableBounds(LeftBounds);
            right.ConfigurePlayableBounds(RightBounds);
            left.ClampIntoPlayable();
            right.ClampIntoPlayable();
        }
    }

    internal bool TryGetPlayerHalves(ulong netId, out DanmakuSoul left, out DanmakuSoul right)
    {
        foreach (var pair in _pairs)
        {
            if (pair.Left.BoundPlayerNetId != netId || !IsAttached(pair.Left.Node) || !IsAttached(pair.Right.Node))
                continue;
            (left, right) = pair;
            return true;
        }
        left = right = null!;
        return false;
    }

    internal void HidePlayerFrames(ulong netId)
    {
        foreach (var half in _parked)
            if (half.Soul.BoundPlayerNetId == netId && IsAttached(half.Frame.Node))
                half.Frame.Node.Hide();
    }

    internal Task MergeOnBossDeathAsync() => DeathPlayback ??= PlayDeathAsync();

    private async Task PlayDeathAsync()
    {
        StopHoverTracking();
        var plays = new List<Task>();
        if (_parked.Count > 0)
        {
            foreach (var pair in _pairs)
            {
                var left = _parked.Find(half => half.Soul == pair.Left);
                var right = _parked.Find(half => half.Soul == pair.Right);
                if (left != null && right != null)
                    plays.Add(new DanmakuVantomDeathMerge(_transitionLayer, left.Frame, right.Frame, [pair]).PlayAsync());
            }
        }
        else
        {
            if (SharedFrame is { } frame)
            {
                var box = frame.Bounds;
                var size = new Vector2(box.Size.X * 0.5f, box.Size.Y);
                _leftFrame.SetRect(new Rect2(box.Position, size), DanmakuArena.FrameBorderWidth);
                _rightFrame.SetRect(new Rect2(box.Position + Vector2.Right * size.X, size), DanmakuArena.FrameBorderWidth);
                _fieldFrames.Show();
            }
            plays.Add(new DanmakuVantomDeathMerge(_transitionLayer, _leftFrame, _rightFrame, _pairs).PlayAsync());
        }

        // 合魂演出已取好位置快照，立即停止原场的控制与判定。
        DanmakuArenaHost.Hide();
        _hoverLayer.Hide();
        _arena.BulletField.ForceEndSimulation();
        try
        {
            await Task.WhenAll(plays);
        }
        finally
        {
            Dispose();
        }
    }

    internal void RemovePlayer(DanmakuSoul left)
    {
        if (left.RightHalf is not { } right)
            return;

        _pairs.Remove((left, right));
        left.SpinFrame = right.SpinFrame = null;
        left.SetRightHalf(null);
        for (var i = _parked.Count - 1; i >= 0; i--)
        {
            var half = _parked[i];
            if (half.Soul != left && half.Soul != right)
                continue;
            Free(half.Frame.Node);
            _parked.RemoveAt(i);
        }
        Free(right.Node);
    }

    private async Task<bool> AnimateAsync(float seconds, Action<float> draw)
    {
        var elapsed = 0f;
        while (!_disposed && DeathPlayback == null && IsAttached(_arena.Node)
               && !DanmakuDeathPresentationGate.IsBlocking)
        {
            var t = Mathf.Min(elapsed / seconds, 1f);
            draw(1f - (1f - t) * (1f - t) * (1f - t));
            if (t >= 1f)
                return true;
            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }
        return false;
    }

    private void StartHoverTracking()
    {
        if (_parked.Count == 0)
            return;

        _arena.LocalSoul?.LatchSplitSwitchKey();
        _hoverTree = _hoverLayer.GetTree();
        _hoverTree.Connect(SceneTree.SignalName.ProcessFrame, _followHover);
    }

    private void StopHoverTracking()
    {
        if (_hoverTree != null && GodotObject.IsInstanceValid(_hoverTree)
            && _hoverTree.IsConnected(SceneTree.SignalName.ProcessFrame, _followHover))
            _hoverTree.Disconnect(SceneTree.SignalName.ProcessFrame, _followHover);
        _hoverTree = null;
    }

    private void FollowPlayerAnchors()
    {
        var delta = DanmakuTimingLock.ToUnscaledDelta((float)_hoverLayer.GetProcessDeltaTime());
        MoveParkedHalves(1f, Mathf.Min(delta, DanmakuFrameWait.MaxDeltaSeconds));

        if (_arena.LocalSoul is { ParticipatesInDanmaku: true } soul
            && IsAttached(soul.Node) && soul.Node.GetParent() == _hoverLayer
            && soul.PollSplitSwitch(_hoverLayer.IsVisibleInTree() && !DanmakuDeathPresentationGate.IsBlocking))
            DanmakuSoulPositionSync.BroadcastParkedSwitch(soul.ControlsRightHalf);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopHoverTracking();
        ReleaseSharedFrame();
        if (_arena.SplitSouls == this)
            _arena.SplitSouls = null;

        var arenaAlive = IsAttached(_arena.Node);
        if (arenaAlive)
        {
            _arena.ResetOuterSize();
            _arena.ResetLayoutOffset();
            _arena.SetDefaultChromeVisible(true);
        }

        foreach (var (left, right) in _pairs)
        {
            left.SetMovingSplitNetworkSpace(false);
            left.SetRightHalf(null);
            Free(right.Node);
            if (!arenaAlive || !IsAttached(left.Node))
                continue;
            left.ReparentTo(_arena.Interior);
            left.Node.Rotation = 0f;
            left.Node.PivotOffset = Vector2.Zero;
            left.SetHorizontalHalf(null);
            left.ConfigurePlayableBounds(_arena.BulletCoordinateBounds);
            left.SnapToPlayableCenter();
        }
        _pairs.Clear();
        _parked.Clear();
        Free(_fieldFrames);
        Free(_transitionLayer);
    }

    private static bool IsAttached(Control node) =>
        GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion();

    private static void Free(Control node)
    {
        if (!GodotObject.IsInstanceValid(node) || node.IsQueuedForDeletion())
            return;
        node.Hide();
        node.QueueFree();
    }

    private static Rect2 LerpRect(Rect2 from, Rect2 to, float t) =>
        new(from.Position.Lerp(to.Position, t), from.Size.Lerp(to.Size, t));

    private sealed record ParkedHalf(
        DanmakuSoul Soul, DanmakuSplitSoulFrame Frame, Vector2 FieldPosition,
        Rect2 StartRect, Rect2 PackedRect, bool IsLeft)
    {
        private Vector2 _hoverFrom;
        private Vector2 _hoverTo;
        private float _hoverElapsed;
        private float _hoverDuration;
        private float _hoverTilt;

        internal Vector2? HoverAnchor { get; set; }

        internal (Vector2 Offset, float Rotation) AdvanceHover(float delta)
        {
            _hoverElapsed += delta;
            if (_hoverElapsed >= _hoverDuration)
            {
                _hoverElapsed -= _hoverDuration;
                _hoverFrom = _hoverTo;
                var random = Random.Shared;
                var rises = _hoverFrom.Y == 0f ? random.Next(2) == 0 : _hoverFrom.Y > 0f;
                var height = Mathf.Lerp(11f, 22f, random.NextSingle());
                _hoverTo = new Vector2(Mathf.Lerp(-8f, 8f, random.NextSingle()), rises ? -height : height);
                _hoverDuration = rises
                    ? Mathf.Lerp(0.24f, 0.67f, random.NextSingle())
                    : Mathf.Lerp(0.38f, 0.95f, random.NextSingle());
                _hoverTilt = 0f;
                if (random.NextSingle() < 0.33f)
                {
                    var direction = random.Next(2) == 0 ? -1f : 1f;
                    _hoverTilt = direction * Mathf.DegToRad(Mathf.Lerp(7f, 13f, random.NextSingle()));
                }
            }

            var t = _hoverElapsed / _hoverDuration;
            var tiltWeight = Mathf.Sin(Mathf.Pi * t);
            return (_hoverFrom.Lerp(_hoverTo, Mathf.SmoothStep(0f, 1f, t)), _hoverTilt * tiltWeight * tiltWeight);
        }
    }
}
