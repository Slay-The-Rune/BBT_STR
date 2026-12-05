using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 玩家 <c>CenterPos</c> 处的心形描边脉冲：主图 + 3 层逐渐扩大、0.3s 内淡出的残影。
/// </summary>
internal static partial class DanmakuHeartOutlineBurst
{
    internal const string TexturePath = "res://BBT_STR/images/danmaku/soul/red/heartoutline.png";

    internal const float DurationSeconds = 0.3f;

    internal const int AfterimageLayerCount = 3;

    internal const float LayerStaggerSeconds = 0.04f;

    internal const float MaxScale = 1.8f;

    internal static async Task PlayAsync(
        Control parent, Vector2 centerGlobal, int aboveSoulZIndex, Texture2D? texture = null, float rotation = 0f)
    {
        if (!GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
            return;

        if (texture == null)
        {
            if (!ResourceLoader.Exists(TexturePath))
                return;
            texture = GD.Load<Texture2D>(TexturePath);
        }

        var textureSize = texture.GetSize();
        var baseZ = aboveSoulZIndex + 1;

        var host = new Control
        {
            Name = "HeartOutlineBurst",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = baseZ,
        };
        parent.AddChildSafely(host);

        var main = CreateSprite(texture, textureSize, baseZ);
        main.PivotOffset = textureSize * 0.5f;
        main.Rotation = rotation;
        host.AddChildSafely(main);
        PositionSpriteAtCenter(main, centerGlobal, textureSize);

        var layers = new LayerRingEffect[AfterimageLayerCount];
        for (var i = 0; i < AfterimageLayerCount; i++)
        {
            var layer = new LayerRingEffect(texture, textureSize, i * LayerStaggerSeconds, baseZ + 1 + i);
            layer.Node.Rotation = rotation;
            host.AddChildSafely(layer.Node);
            layer.SetCenterGlobal(centerGlobal);
            layers[i] = layer;
        }

        var totalDuration = DurationSeconds + LayerStaggerSeconds * (AfterimageLayerCount - 1);
        var elapsed = 0f;
        while (elapsed < totalDuration)
        {
            var delta = await parent.AwaitProcessFrame();
            if (!GodotObject.IsInstanceValid(host) || host.IsQueuedForDeletion())
                return;

            elapsed += delta;

            var mainT = Mathf.Clamp(elapsed / DurationSeconds, 0f, 1f);
            main.Modulate = Colors.White with { A = 1f - mainT };

            var allLayersDone = true;
            foreach (var layer in layers)
            {
                if (!layer.Tick(elapsed))
                    allLayersDone = false;
            }

            if (mainT >= 1f && allLayersDone)
                break;
        }

        if (GodotObject.IsInstanceValid(host))
            host.QueueFree();
    }

    private static TextureRect CreateSprite(Texture2D texture, Vector2 textureSize, int zIndex) =>
        new()
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = textureSize,
            ZIndex = zIndex,
        };

    private static void PositionSpriteAtCenter(Control sprite, Vector2 centerGlobal, Vector2 textureSize) =>
        sprite.GlobalPosition = centerGlobal - textureSize * 0.5f;

    private sealed class LayerRingEffect
    {
        internal readonly Control Node;

        private readonly float _startDelay;

        private readonly Vector2 _textureSize;

        internal LayerRingEffect(Texture2D texture, Vector2 textureSize, float startDelay, int zIndex)
        {
            _startDelay = startDelay;
            _textureSize = textureSize;
            Node = new Control
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = zIndex,
                CustomMinimumSize = textureSize,
                Size = textureSize,
                PivotOffset = textureSize * 0.5f,
                Visible = false,
            };

            Node.AddChildSafely(new TextureRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                Size = textureSize,
            });
        }

        internal void SetCenterGlobal(Vector2 centerGlobal) =>
            Node.GlobalPosition = centerGlobal - _textureSize * 0.5f;

        internal bool Tick(float elapsed)
        {
            var local = elapsed - _startDelay;
            if (local < 0f)
            {
                Node.Visible = false;
                return false;
            }

            Node.Visible = true;
            var t = Mathf.Clamp(local / DurationSeconds, 0f, 1f);
            var eased = 1f - Mathf.Pow(1f - t, 2f);
            Node.Scale = Vector2.One * Mathf.Lerp(1f, MaxScale, eased);
            Node.Modulate = Colors.White with { A = (1f - t) * 0.75f };
            return t >= 1f;
        }
    }
}
