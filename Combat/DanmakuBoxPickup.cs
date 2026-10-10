using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 框内可拾取物。劫掠者用来掉 TP；之后的黄魂敌人可以复用。
/// 灵魂判定盒重叠即收走，并走 <see cref="DanmakuTpCardSupport.GainTpPercent"/>。
/// </summary>
internal sealed class DanmakuBoxPickup : IDisposable
{
    internal const float ShieldBreakTpPercent = 4f;

    internal const float ArrowShotTpPercent = 3f;

    internal const float ArrowDropTpPercent = 2f;

    internal const float CancelTpPercent = 3f;

    private readonly float _tpPercent;

    private readonly float _lifetime;

    private readonly Vector2 _size;

    private float _age;

    private bool _disposed;

    private bool _collected;

    internal Control Node { get; }

    internal Vector2 Center { get; private set; }

    internal bool Finished => _disposed;

    internal bool Collected => _collected;

    private DanmakuBoxPickup(Control node, Vector2 center, Vector2 size, float tpPercent, float lifetime)
    {
        Node = node;
        Center = center;
        _size = size;
        _tpPercent = tpPercent;
        _lifetime = lifetime;
    }

    internal static DanmakuBoxPickup Spawn(
        Control parent,
        Vector2 center,
        float tpPercent,
        float lifetimeSeconds)
    {
        var size = new Vector2(16f, 16f);
        var node = new Control
        {
            Name = "TpPickup",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = size,
            PivotOffset = size * 0.5f,
            ZIndex = 4,
        };

        var glow = new ColorRect
        {
            Name = "Glow",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.55f, 1f, 0.45f, 0.35f),
            Size = new Vector2(18f, 18f),
            Position = new Vector2(-1f, -1f),
            PivotOffset = new Vector2(9f, 9f),
            Rotation = Mathf.Pi * 0.25f,
        };
        var gem = new ColorRect
        {
            Name = "Gem",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = new Color(0.35f, 1f, 0.55f, 0.95f),
            Size = new Vector2(12f, 12f),
            Position = new Vector2(2f, 2f),
            PivotOffset = new Vector2(6f, 6f),
            Rotation = Mathf.Pi * 0.25f,
        };
        node.AddChildSafely(glow);
        node.AddChildSafely(gem);

        var pickup = new DanmakuBoxPickup(node, center, size, tpPercent, lifetimeSeconds);
        parent.AddChildSafely(node);
        pickup.Place(center);
        return pickup;
    }

    internal void Place(Vector2 center)
    {
        Center = center;
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        Node.Position = center - _size * 0.5f;
    }

    /// <summary>返回 true 表示已经收走或超时，调用方可以丢掉引用。</summary>
    internal bool Tick(Rect2? soulHitbox, float dt)
    {
        if (_disposed)
            return true;

        _age += dt;
        if (GodotObject.IsInstanceValid(Node))
        {
            var bob = Mathf.Sin(_age * 5.5f) * 2.5f;
            Node.Position = Center - _size * 0.5f + new Vector2(0f, bob);
            var pulse = 0.75f + 0.25f * (0.5f + 0.5f * Mathf.Sin(_age * 8f));
            Node.Modulate = new Color(1f, 1f, 1f, pulse);
        }

        if (soulHitbox.HasValue && DanmakuBulletCollision.Intersects(Hitbox(), soulHitbox.Value))
        {
            _collected = true;
            if (_tpPercent > 0f)
                DanmakuTpCardSupport.GainTpPercent(_tpPercent);
            Dispose();
            return true;
        }

        if (_lifetime > 0f && _age >= _lifetime)
        {
            Dispose();
            return true;
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (GodotObject.IsInstanceValid(Node))
            Node.QueueFree();
    }

    private Rect2 Hitbox() => new(Center - _size * 0.45f, _size * 0.9f);
}
