using Godot;

namespace BBT_STR.Combat;

/// <summary>墨影幻灵死亡后的专用退场，从当前的两框与两半魂接手演出。</summary>
internal sealed class DanmakuVantomDeathMerge(
    Control parent,
    DanmakuSplitSoulFrame leftSource,
    DanmakuSplitSoulFrame rightSource,
    IReadOnlyList<(DanmakuSoul Left, DanmakuSoul Right)> sourceSouls)
{
    internal const float ApproachSeconds = 0.24f;
    internal const float DissolveSeconds = 0.14f;
    internal const float ReturnSeconds = 0.36f;

    private const string MergeEdgeShader = """
        shader_type canvas_item;
        uniform vec2 cells;
        uniform float progress = -0.1;
        void fragment() {
            vec2 cell = floor(UV * cells);
            float threshold = fract(sin(dot(cell, vec2(12.9898, 78.233))) * 43758.5453);
            COLOR.a *= smoothstep(progress - 0.08, progress + 0.08, threshold);
        }
        """;

    internal async Task PlayAsync()
    {
        if (!IsVisible(parent) || !IsVisible(leftSource.Node) || !IsVisible(rightSource.Node))
            return;

        var visibleSouls = sourceSouls
            .Where(pair => pair.Left.ParticipatesInDanmaku && IsVisible(pair.Left.Node) && IsVisible(pair.Right.Node))
            .ToArray();
        if (visibleSouls.Length == 0)
            return;

        var layer = new Control
        {
            Name = "VantomDeathMerge",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = DanmakuSoul.TransitionZIndex,
        };
        try
        {
            parent.AddChild(layer);
            var toLayer = layer.GetGlobalTransform().AffineInverse();
            var (leftStart, leftRotation) = ToLayerPose(leftSource.Node, new Rect2(Vector2.Zero, leftSource.Node.Size), toLayer);
            var (rightStart, rightRotation) = ToLayerPose(rightSource.Node, new Rect2(Vector2.Zero, rightSource.Node.Size), toLayer);
            var seam = new Vector2(
                (leftStart.End.X + rightStart.Position.X) * 0.5f,
                (leftStart.GetCenter().Y + rightStart.GetCenter().Y) * 0.5f);
            var contactHeight = (leftStart.Size.Y + rightStart.Size.Y) * 0.5f;
            var contactY = seam.Y - contactHeight * 0.5f;
            var leftEnd = new Rect2(seam.X - leftStart.Size.X, contactY, leftStart.Size.X, contactHeight);
            var rightEnd = new Rect2(seam.X, contactY, rightStart.Size.X, contactHeight);
            var leftBorder = leftSource.BorderWidth * leftStart.Size.Y / leftSource.Node.Size.Y;
            var rightBorder = rightSource.BorderWidth * rightStart.Size.Y / rightSource.Node.Size.Y;
            var contactBorder = (leftBorder + rightBorder) * 0.5f;

            var frames = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, PivotOffset = seam };
            layer.AddChild(frames);
            var leftFrame = new DanmakuSplitSoulFrame(frames, isLeft: true);
            var rightFrame = new DanmakuSplitSoulFrame(frames, isLeft: false);
            var souls = visibleSouls.Select(pair => new RejoiningSoul(
                layer, pair.Left, pair.Right, toLayer, leftEnd, rightEnd, contactBorder)).ToArray();

            if (!await AnimateAsync(layer, ApproachSeconds, t =>
                {
                    var step = t * t * (3f - 2f * t);
                    leftFrame.SetRect(LerpRect(leftStart, leftEnd, step), Mathf.Lerp(leftBorder, contactBorder, step),
                        Mathf.Lerp(leftRotation, 0f, step));
                    rightFrame.SetRect(LerpRect(rightStart, rightEnd, step), Mathf.Lerp(rightBorder, contactBorder, step),
                        Mathf.Lerp(rightRotation, 0f, step));
                    foreach (var soul in souls)
                        soul.Approach(step);
                }))
                return;

            var dissolve = new ShaderMaterial { Shader = new Shader { Code = MergeEdgeShader } };
            dissolve.SetShaderParameter("cells", (leftFrame.InnerEdge.Size / 3f).Ceil());
            leftFrame.InnerEdge.Material = rightFrame.InnerEdge.Material = dissolve;
            if (!await AnimateAsync(layer, DissolveSeconds, t =>
                    dissolve.SetShaderParameter("progress", Mathf.Lerp(-0.1f, 1.1f, t))))
                return;

            foreach (var soul in souls)
                soul.Join();

            await AnimateAsync(layer, ReturnSeconds, t =>
            {
                frames.Scale = Vector2.One * Mathf.Lerp(1f, 0.86f, t);
                frames.Modulate = Colors.White with { A = 1f - Mathf.SmoothStep(0f, 0.75f, t) };
                foreach (var soul in souls)
                    soul.ReturnToPlayer(t);
            });
        }
        catch (Exception exception)
        {
            MainFile.Logger.Warn($"Vantom death merge interrupted: {exception}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(layer))
            {
                layer.Hide();
                layer.QueueFree();
            }
        }
    }

    private static bool IsVisible(Control node) =>
        IsAttached(node) && node.IsVisibleInTree();

    private static bool IsAttached(Control node) =>
        GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion();

    private static async Task<bool> AnimateAsync(Control layer, float seconds, Action<float> draw)
    {
        var elapsed = 0f;
        while (IsAttached(layer))
        {
            draw(Mathf.Min(elapsed / seconds, 1f));
            if (elapsed >= seconds)
                return true;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        return false;
    }

    private static (Rect2 Rect, float Rotation) ToLayerPose(Control node, Rect2 rect, Transform2D toLayer)
    {
        var transform = toLayer * node.GetGlobalTransform();
        var center = transform * rect.GetCenter();
        var size = rect.Size * transform.Scale.Abs();
        return (new Rect2(center - size * 0.5f, size), transform.Rotation);
    }

    private static Rect2 LerpRect(Rect2 from, Rect2 to, float t) =>
        new(from.Position.Lerp(to.Position, t), from.Size.Lerp(to.Size, t));

    private sealed class RejoiningSoul
    {
        private readonly DanmakuSoul _left;
        private readonly DanmakuSoul _right;
        private readonly Rect2 _leftStart;
        private readonly Rect2 _rightStart;
        private readonly float _leftStartRotation;
        private readonly float _rightStartRotation;
        private readonly Rect2 _leftEnd;
        private readonly Rect2 _rightEnd;
        private readonly Rect2 _joined;
        private readonly Control _layer;
        private readonly ulong? _playerNetId;
        private readonly Color _tint;

        internal RejoiningSoul(
            Control layer, DanmakuSoul leftSource, DanmakuSoul rightSource, Transform2D toLayer,
            Rect2 leftFrame, Rect2 rightFrame, float border)
        {
            _layer = layer;
            _playerNetId = leftSource.BoundPlayerNetId;
            _tint = leftSource.Node.Modulate;
            (_leftStart, _leftStartRotation) = ToLayerPose(leftSource.Node, leftSource.GetVisibleHeartBoundsInNode(), toLayer);
            (_rightStart, _rightStartRotation) = ToLayerPose(rightSource.Node, rightSource.GetVisibleHeartBoundsInNode(), toLayer);

            var size = (_leftStart.Size + _rightStart.Size) * 0.5f;
            // 合魂时平齐切面。若原本是头顶小框，仍让半魂贴合框的剩余可用空间。
            var availableWidth = Mathf.Min(leftFrame.Size.X, rightFrame.Size.X) - border;
            var availableHeight = leftFrame.Size.Y - border * 2f;
            size *= Mathf.Clamp(Mathf.Min(availableWidth / size.X, availableHeight / size.Y), 0.01f, 1f);
            var centerY = (_leftStart.GetCenter().Y + _rightStart.GetCenter().Y) * 0.5f;
            var minY = leftFrame.Position.Y + border;
            var y = Mathf.Clamp(centerY - size.Y * 0.5f, minY, Mathf.Max(minY, leftFrame.End.Y - border - size.Y));
            _leftEnd = new Rect2(new Vector2(leftFrame.End.X - size.X, y), size);
            _rightEnd = new Rect2(new Vector2(rightFrame.Position.X, y), size);
            _joined = _leftEnd.Merge(_rightEnd);

            _left = CreateHalf(layer, leftSource.WholeSpriteTexture, DanmakuSoulHalf.Left, _tint);
            _right = CreateHalf(layer, leftSource.WholeSpriteTexture, DanmakuSoulHalf.Right, _tint);
        }

        internal void Approach(float t)
        {
            PlaceVisual(_left, LerpRect(_leftStart, _leftEnd, t), Mathf.Lerp(_leftStartRotation, 0f, t));
            PlaceVisual(_right, LerpRect(_rightStart, _rightEnd, t), Mathf.Lerp(_rightStartRotation, 0f, t));
        }

        internal void Join()
        {
            _right.Node.Hide();
            _left.SetHorizontalHalf(null);
            _left.Node.Name = "RejoinedSoul";
            PlaceVisual(_left, _joined);
        }

        internal void ReturnToPlayer(float t)
        {
            var start = _joined.GetCenter();
            var targetGlobal = _playerNetId is ulong netId
                ? DanmakuPlayerAnchor.TryGetCenterGlobalForNetId(netId)
                : DanmakuPlayerAnchor.TryGetLocalPlayerCenterGlobal();
            var target = targetGlobal is Vector2 anchor ? _layer.GetGlobalTransform().AffineInverse() * anchor : start;
            var eased = 1f - (1f - t) * (1f - t) * (1f - t);
            var arc = Mathf.Min(36f, start.DistanceTo(target) * 0.12f);
            var center = start.Lerp(target, eased) + Vector2.Up * (Mathf.Sin(Mathf.Pi * eased) * arc);
            var size = _joined.Size * Mathf.Lerp(1f, 0.8f, eased);
            PlaceVisual(_left, new Rect2(center - size * 0.5f, size));
            _left.Node.Modulate = _tint with { A = _tint.A * (1f - Mathf.SmoothStep(0.76f, 1f, t)) };
        }

        private static DanmakuSoul CreateHalf(Control layer, Texture2D? texture, DanmakuSoulHalf half, Color tint)
        {
            var soul = DanmakuSoul.Create();
            soul.Node.Name = half == DanmakuSoulHalf.Left ? "LeftHalf" : "RightHalf";
            soul.Node.ZIndex = 1;
            soul.Node.Modulate = tint;
            soul.ScriptedMotion = true;
            if (texture != null)
                soul.ApplyExternalSoulTexture(texture);
            soul.SetHorizontalHalf(half);
            layer.AddChild(soul.Node);
            return soul;
        }

        private static void PlaceVisual(DanmakuSoul soul, Rect2 target, float rotation = 0f)
        {
            var local = soul.GetVisibleHeartBoundsInNode();
            soul.Node.PivotOffset = local.GetCenter();
            soul.Node.Scale = target.Size / local.Size;
            soul.Node.Position = target.GetCenter() - local.GetCenter();
            soul.Node.Rotation = rotation;
        }
    }
}
