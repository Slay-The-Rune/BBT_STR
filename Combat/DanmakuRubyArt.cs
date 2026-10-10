using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 劫掠者弹幕贴图。已有素材直接复用；弩身与猎犬没有专属图，见各工厂上的占位说明。
/// </summary>
internal static class DanmakuRubyArt
{
    internal const string ShieldPath = "res://BBT_STR/images/danmaku/bullet/cubex/shield.png";

    private static readonly Dictionary<string, Texture2D?> Cache = new();

    internal static Texture2D? Shield => Load(ShieldPath);

    internal static Texture2D? Quickslash(int frame) => DanmakuBoxSplitterAssets.Quickslash(frame);

    internal static Texture2D? SlashMark => DanmakuBoxSplitterAssets.SlashMark;

    internal static Texture2D? Marker => Load(DanmakuRotatingSlashAssets.Marker);

    internal static Texture2D? MarkerGradient => Load(DanmakuRotatingSlashAssets.MarkerGradient);

    internal static Texture2D? MawlerStrike(int frame) =>
        Load(DanmakuBulletAssets.MawlerStrike(frame));

    internal static Texture2D? NibbitStrike =>
        Load(DanmakuBulletAssets.NibbitStrikeHorizontal(0));

    internal static Texture2D? Load(string path)
    {
        if (Cache.TryGetValue(path, out var cached))
            return cached != null && GodotObject.IsInstanceValid(cached) ? cached : null;

        Texture2D? texture = null;
        if (ResourceLoader.Exists(path))
            texture = GD.Load<Texture2D>(path);

        Cache[path] = texture;
        return texture;
    }

    internal static DanmakuRubySprite Sprite(
        Control parent,
        Texture2D? texture,
        Vector2 size,
        Color modulate,
        string name)
    {
        var root = new Control
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            CustomMinimumSize = size,
            PivotOffset = size * 0.5f,
            ZIndex = 2,
        };

        if (texture != null)
        {
            var sprite = new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = size,
                Modulate = modulate,
            };
            DanmakuBoxSplitterAssets.ApplyNearest(sprite);
            root.AddChildSafely(sprite);
        }
        else
        {
            root.AddChildSafely(new ColorRect
            {
                Name = "Fallback",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = modulate,
                Size = size,
            });
        }

        parent.AddChildSafely(root);
        return new DanmakuRubySprite(root, size);
    }

    /// <summary>弩身没有专属图：色块拼的弩（弓臂 + 枪托 + 弩箭）再加一圈呼吸描边。</summary>
    internal static DanmakuRubySprite CrossbowBody(Control parent, out Control glow)
    {
        var size = new Vector2(46f, 64f);
        var root = new Control
        {
            Name = "CrossbowBody",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
            ZIndex = 3,
        };

        glow = new ColorRect
        {
            Name = "Outline",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(1f, 0.95f, 0.72f, 0.9f),
            Size = size + new Vector2(10f, 10f),
            Position = new Vector2(-5f, -5f),
        };
        root.AddChildSafely(glow);
        root.AddChildSafely(new ColorRect
        {
            Name = "Limb",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.55f, 0.16f, 0.18f),
            Position = new Vector2(6f, 4f),
            Size = new Vector2(8f, 56f),
        });
        root.AddChildSafely(new ColorRect
        {
            Name = "Stock",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.32f, 0.12f, 0.14f),
            Position = new Vector2(14f, 26f),
            Size = new Vector2(28f, 12f),
        });
        root.AddChildSafely(new ColorRect
        {
            Name = "Bolt",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.95f, 0.86f, 0.55f),
            Position = new Vector2(10f, 30f),
            Size = new Vector2(26f, 3f),
        });

        parent.AddChildSafely(root);
        return new DanmakuRubySprite(root, size);
    }

    /// <summary>猎犬没有专属图：小啃兽横向斩击帧缩小后染成棕红；贴图缺失时用色块狗形。</summary>
    internal static DanmakuRubySprite Hound(Control parent, bool fromLeft)
    {
        var size = new Vector2(46f, 22f);
        var texture = NibbitStrike;
        var tint = new Color(0.72f, 0.28f, 0.2f);
        if (texture != null)
        {
            var sprite = Sprite(parent, texture, size, tint, fromLeft ? "LeftHound" : "Hound");
            sprite.SetFlipH(fromLeft);
            return sprite;
        }

        var root = new Control
        {
            Name = fromLeft ? "LeftHound" : "Hound",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
            ZIndex = 2,
        };
        root.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = tint,
            Position = new Vector2(8f, 8f),
            Size = new Vector2(30f, 12f),
        });
        root.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.4f, 0.12f, 0.1f),
            Position = fromLeft ? new Vector2(4f, 4f) : new Vector2(32f, 4f),
            Size = new Vector2(8f, 8f),
        });
        parent.AddChildSafely(root);
        return new DanmakuRubySprite(root, size);
    }

    internal static DanmakuRubySprite Arrow(Control parent)
    {
        var size = new Vector2(28f, 6f);
        var root = new Control
        {
            Name = "Arrow",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
            ZIndex = 2,
        };
        root.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.93f, 0.9f, 0.72f),
            Position = new Vector2(6f, 2f),
            Size = new Vector2(20f, 2f),
        });
        root.AddChildSafely(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.75f, 0.22f, 0.18f),
            Position = new Vector2(0f, 0f),
            Size = new Vector2(8f, 6f),
        });
        parent.AddChildSafely(root);
        return new DanmakuRubySprite(root, size);
    }
}

internal sealed class DanmakuRubySprite : IDisposable
{
    private readonly Vector2 _size;

    private bool _disposed;

    internal Control Node { get; }

    internal DanmakuRubySprite(Control node, Vector2 size)
    {
        Node = node;
        _size = size;
    }

    internal void Place(Vector2 center, float rotationRadians = 0f)
    {
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        Node.PivotOffset = _size * 0.5f;
        Node.Size = _size;
        Node.Position = center - _size * 0.5f;
        Node.Rotation = rotationRadians;
    }

    internal void SetTexture(Texture2D? texture)
    {
        if (_disposed || texture == null || !GodotObject.IsInstanceValid(Node))
            return;

        if (Node.GetNodeOrNull("Sprite") is TextureRect sprite)
            sprite.Texture = texture;
    }

    internal void SetModulate(Color color)
    {
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        Node.Modulate = color;
    }

    internal void SetFlipH(bool flip)
    {
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        if (Node.GetNodeOrNull("Sprite") is TextureRect sprite)
            sprite.FlipH = flip;
    }

    internal void SetVisible(bool visible)
    {
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        Node.Visible = visible;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (GodotObject.IsInstanceValid(Node))
            Node.QueueFree();
    }
}
