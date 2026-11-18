using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace BBT_STR.Combat;

/// <summary>战斗中的双半魂。输入、弹伤和联机位置仍以原玩家为单位。</summary>
internal sealed class DanmakuSplitSoulSession : IDisposable
{
    internal const float BattleGap = 160f;
    internal const float TestGap = 48f;

    private const float OpenSeconds = 0.45f;
    private const float WrapSeconds = 0.22f;
    private const float FlySeconds = 0.26f;
    private const float PackedBorder = 4f;
    private const float PackedPadding = 6f;
    private const float HoverX = 26f;
    private const float HoverY = 124f;

    private readonly DanmakuArena _arena;
    private readonly Control _fieldFrames;
    private readonly Control _hoverLayer;
    private readonly DanmakuSplitSoulFrame _leftFrame;
    private readonly DanmakuSplitSoulFrame _rightFrame;
    private readonly Vector2 _savedSize;
    private readonly Vector2 _savedOffset;
    private readonly List<(DanmakuSoul Left, DanmakuSoul Right)> _pairs = [];
    private readonly List<ParkedHalf> _parked = [];
    private readonly Callable _followHover;
    private SceneTree? _hoverTree;
    private bool _disposed;

    internal Creature? Boss { get; }
    internal bool PersistsBetweenRounds { get; }
    internal Rect2 LeftBounds { get; }
    internal Rect2 RightBounds { get; }
    internal Task? DeathPlayback { get; private set; }

    internal static Vector2 OuterSize(float gap) => new(DanmakuArena.ArenaSize * 2f + gap, DanmakuArena.ArenaSize);

    // 复用纵向预警与弹幕数据，把右框的纵切和长枪转为横向，给纵移的半魂留躲避空间。
    internal static Transform2D TurnAcross(Rect2 bounds)
    {
        var center = bounds.GetCenter();
        return new Transform2D(Vector2.Down, Vector2.Left, center - new Vector2(-center.Y, center.X));
    }

    internal DanmakuSplitSoulSession(DanmakuArena arena, Creature? boss, bool persistent)
    {
        _arena = arena;
        Boss = boss;
        PersistsBetweenRounds = persistent;
        _savedSize = arena.OuterSize;
        _savedOffset = arena.LayoutOffset;

        var gap = persistent ? BattleGap : TestGap;
        arena.SetOuterSize(OuterSize(gap));
        arena.ResetLayoutOffset();
        arena.SetDefaultChromeVisible(false);
        var size = Vector2.One * (DanmakuArena.ArenaSize - DanmakuArena.FrameBorderWidth * 2f);
        LeftBounds = new Rect2(Vector2.Zero, size);
        RightBounds = new Rect2(new Vector2(DanmakuArena.ArenaSize + gap, 0f), size);

        _fieldFrames = new Control { Name = "SplitSoulFrames", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = -1 };
        arena.Interior.AddChild(_fieldFrames);
        _leftFrame = new DanmakuSplitSoulFrame(_fieldFrames, isLeft: true);
        _rightFrame = new DanmakuSplitSoulFrame(_fieldFrames, isLeft: false);
        SetFieldFrames();

        _hoverLayer = new Control { Name = "SplitSoulHover", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        arena.GetSoulTransitionParent().AddChild(_hoverLayer);
        _followHover = Callable.From(FollowPlayerAnchors);
        _hoverLayer.TreeExiting += StopHoverTracking;

        arena.SplitSouls = this;
        foreach (var soul in arena.Souls)
            AttachPlayer(soul);
    }

    private void AttachPlayer(DanmakuSoul left)
    {
        if (!IsAttached(left.Node) || left.RightHalf != null)
            return;

        var right = DanmakuSoul.Create();
        right.Node.Name = $"RightHalf_{left.BoundPlayerNetId}";
        right.Node.ZIndex = left.Node.ZIndex;
        _arena.Interior.AddChild(right.Node);
        if (left.WholeSpriteTexture is { } texture)
            right.ApplyExternalSoulTexture(texture);
        left.ConfigurePlayableBounds(LeftBounds);
        right.ConfigurePlayableBounds(RightBounds);
        left.SetHorizontalHalf(DanmakuSoulHalf.Left);
        right.SetHorizontalHalf(DanmakuSoulHalf.Right);
        left.SnapToPlayableCenter();
        right.SnapToPlayableCenter();
        left.SetRightHalf(right);
        _pairs.Add((left, right));
    }

    internal async Task OpenFromCutAsync(Rect2 packedBox)
    {
        var halfSize = new Vector2(packedBox.Size.X * 0.5f, packedBox.Size.Y);
        var leftStart = new Rect2(packedBox.Position, halfSize);
        var rightStart = new Rect2(packedBox.Position + Vector2.Right * halfSize.X, halfSize);
        await AnimateAsync(OpenSeconds, t =>
        {
            var border = DanmakuArena.FrameBorderWidth;
            _leftFrame.SetRect(LerpRect(leftStart, LeftBounds.Grow(border), t), border);
            _rightFrame.SetRect(LerpRect(rightStart, RightBounds.Grow(border), t), border);
            _leftFrame.InnerEdge.Modulate = _rightFrame.InnerEdge.Modulate = Colors.White with { A = t };
            foreach (var (left, right) in _pairs)
            {
                PlaceOpeningHalf(left, leftStart.End.X, packedBox.GetCenter().Y, LeftBounds, t, isLeft: true);
                PlaceOpeningHalf(right, rightStart.Position.X, packedBox.GetCenter().Y, RightBounds, t, isLeft: false);
            }
        });
    }

    private static void PlaceOpeningHalf(DanmakuSoul soul, float seamX, float y, Rect2 bounds, float t, bool isLeft)
    {
        var visual = soul.GetVisibleHeartBoundsInNode();
        var x = isLeft ? seamX - visual.End.X : seamX - visual.Position.X;
        var start = new Vector2(x, y - visual.GetCenter().Y);
        var end = bounds.GetCenter() - visual.GetCenter();
        soul.Node.Position = start.Lerp(end, t);
    }

    internal async Task ParkAsync()
    {
        if (DeathPlayback != null || _disposed)
            return;

        var border = DanmakuArena.FrameBorderWidth;
        foreach (var (left, right) in _pairs)
        {
            ParkHalf(left, LeftBounds.Grow(border), isLeft: true);
            ParkHalf(right, RightBounds.Grow(border), isLeft: false);
        }

        _fieldFrames.Hide();
        _arena.Node.Hide();
        _hoverLayer.Show();
        if (!await AnimateAsync(WrapSeconds, t =>
            {
                foreach (var half in _parked)
                    half.Frame.SetRect(LerpRect(half.FullRect, half.PackedRect, t), Mathf.Lerp(border, PackedBorder, t));
            }))
            return;

        if (await AnimateAsync(FlySeconds, FlyToPlayerAnchors))
            StartHoverTracking();
    }

    private void ParkHalf(DanmakuSoul soul, Rect2 bounds, bool isLeft)
    {
        if (!IsAttached(soul.Node) || !soul.ParticipatesInDanmaku)
            return;

        var fieldPosition = soul.Node.Position;
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse() * _arena.Interior.GetGlobalTransform();
        soul.ReparentTo(_hoverLayer);
        soul.Node.Position = toHover * fieldPosition;
        var frame = new DanmakuSplitSoulFrame(_hoverLayer, isLeft);
        frame.Node.ZIndex = -1;
        frame.Node.Visible = soul.Node.Visible;
        var packed = soul.GetVisibleHeartBoundsInNode();
        packed.Position += soul.Node.Position;
        _parked.Add(new ParkedHalf(soul, frame, fieldPosition, toHover * bounds, packed.Grow(PackedPadding), isLeft));
    }

    private void FlyToPlayerAnchors(float t)
    {
        foreach (var half in _parked)
        {
            var rect = half.PackedRect;
            if (half.Soul.BoundPlayerNetId is ulong netId
                && DanmakuPlayerAnchor.TryGetCenterGlobalForNetId(netId) is Vector2 position)
            {
                var local = _hoverLayer.GetGlobalTransform().AffineInverse() * position;
                var center = local + new Vector2(half.IsLeft ? -HoverX : HoverX, -HoverY);
                rect.Position = rect.Position.Lerp(center - rect.Size * 0.5f, t);
            }
            PositionPackedHalf(half, rect);
        }
    }

    internal async Task EnterAsync()
    {
        StopHoverTracking();
        _arena.BindSoulsToPlayers();
        foreach (var soul in _arena.Souls)
            AttachPlayer(soul);

        var border = DanmakuArena.FrameBorderWidth;
        var toHover = _hoverLayer.GetGlobalTransform().AffineInverse() * _arena.Interior.GetGlobalTransform();
        var flights = _parked.Select(half => (
            Half: half,
            Start: half.Frame.Node.GetRect(),
            Packed: PackedAt(half.Soul, toHover * half.FieldPosition),
            Field: toHover * (half.IsLeft ? LeftBounds : RightBounds).Grow(border))).ToArray();

        if (_parked.Count > 0)
        {
            if (!await AnimateAsync(FlySeconds, t =>
                {
                    foreach (var flight in flights)
                        if (IsAttached(flight.Half.Frame.Node))
                            PositionPackedHalf(flight.Half, LerpRect(flight.Start, flight.Packed, t));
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
                half.Soul.Node.Position = half.FieldPosition;
            }
            Free(half.Frame.Node);
        }
        _parked.Clear();
        _hoverLayer.Hide();
        ApplyMovementBounds();
        _fieldFrames.Show();
    }

    private static Rect2 PackedAt(DanmakuSoul soul, Vector2 position)
    {
        var rect = soul.GetVisibleHeartBoundsInNode();
        rect.Position += position;
        return rect.Grow(PackedPadding);
    }

    private static void PositionPackedHalf(ParkedHalf half, Rect2 rect)
    {
        half.Frame.SetRect(rect, PackedBorder);
        half.Soul.Node.Position = rect.GetCenter() - half.Soul.GetVisibleHeartBoundsInNode().GetCenter();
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
        var parent = _arena.GetSoulTransitionParent();
        var plays = new List<Task>();
        if (_parked.Count > 0)
        {
            foreach (var pair in _pairs)
            {
                var left = _parked.Find(half => half.Soul == pair.Left);
                var right = _parked.Find(half => half.Soul == pair.Right);
                if (left != null && right != null)
                    plays.Add(new DanmakuVantomDeathMerge(parent, left.Frame, right.Frame, [pair]).PlayAsync());
            }
        }
        else
        {
            plays.Add(new DanmakuVantomDeathMerge(parent, _leftFrame, _rightFrame, _pairs).PlayAsync());
        }

        // 合魂演出已取好位置快照，立即停止原场的控制与判定。
        DanmakuArenaHost.Hide();
        _hoverLayer.Hide();
        _arena.BulletField.ForceEndSimulation();
        await Task.WhenAll(plays);
        Dispose();
    }

    internal void RemovePlayer(DanmakuSoul left)
    {
        if (left.RightHalf is not { } right)
            return;

        _pairs.Remove((left, right));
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

    private void FollowPlayerAnchors() => FlyToPlayerAnchors(1f);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopHoverTracking();
        if (_arena.SplitSouls == this)
            _arena.SplitSouls = null;

        var arenaAlive = IsAttached(_arena.Node);
        if (arenaAlive)
        {
            _arena.SetOuterSize(_savedSize);
            _arena.ApplyLayoutOffset(_savedOffset);
            _arena.SetDefaultChromeVisible(true);
        }

        foreach (var (left, right) in _pairs)
        {
            left.SetRightHalf(null);
            Free(right.Node);
            if (!arenaAlive || !IsAttached(left.Node))
                continue;
            left.ReparentTo(_arena.Interior);
            left.SetHorizontalHalf(null);
            left.SnapToPlayableCenter();
        }
        _pairs.Clear();
        _parked.Clear();
        Free(_fieldFrames);
        Free(_hoverLayer);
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
        Rect2 FullRect, Rect2 PackedRect, bool IsLeft);
}
