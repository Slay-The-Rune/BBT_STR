using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 可被黄魂子弹命中的框内目标。血量、小弹与 Big Shot 的伤害由调用方配置；
/// 命中测试读 <see cref="DanmakuYellowShotField.CopyActive"/>，不依赖子弹自动消敌弹。
/// 敌弹本身请标成不可消，否则黄魂射击会先于本判定把它们清掉。
/// </summary>
internal class DanmakuYellowTarget : IDisposable
{
    internal const float SmallShotRadius = 7f;

    internal const float BigShotRadius = 14f;

    private bool _disposed;

    private float _flash;

    internal int Hp { get; private set; }

    internal int MaxHp { get; private set; }

    internal Vector2 Center { get; set; }

    internal Vector2 HitSize { get; set; }

    /// <summary>盾：小弹被吃掉，不掉血。Big Shot 仍按 <see cref="BigDamage"/> 结算。</summary>
    internal bool AbsorbSmallShots { get; set; }

    /// <summary>巨斧一类：小弹穿过，只有 Big Shot 会命中。</summary>
    internal bool IgnoreSmallShots { get; set; }

    internal int SmallDamage { get; set; } = 1;

    internal int BigDamage { get; set; } = 1;

    internal int SmallHits { get; private set; }

    internal int BigHits { get; private set; }

    internal bool BrokenByBigShot { get; private set; }

    internal Control Node { get; }

    internal bool Disposed => _disposed;

    internal bool Alive => !_disposed && Hp > 0;

    internal float FlashRemaining => _flash;

    internal Rect2 Hitbox => new(Center - HitSize * 0.5f, HitSize);

    protected DanmakuYellowTarget(Control node, Vector2 center, Vector2 hitSize, int hp)
    {
        Node = node;
        Center = center;
        HitSize = hitSize;
        Hp = hp < 1 ? 1 : hp;
        MaxHp = Hp;
    }

    internal static DanmakuYellowTarget Create(
        Control parent,
        Control visual,
        Vector2 center,
        Vector2 hitSize,
        int hp)
    {
        var target = new DanmakuYellowTarget(visual, center, hitSize, hp);
        parent.AddChildSafely(visual);
        target.Place();
        return target;
    }

    /// <summary>子弹打中则移除该弹并返回 true。未命中或小弹被忽略时返回 false，调用方不要吃掉这发。</summary>
    internal bool TryApply(DanmakuYellowShotField.ShotView shot, Vector2 fieldPoint)
    {
        if (!Alive)
            return false;

        if (!shot.Big && IgnoreSmallShots)
            return false;

        var radius = shot.Big ? BigShotRadius : SmallShotRadius;
        var expanded = new Rect2(Hitbox.Position - Vector2.One * radius, Hitbox.Size + Vector2.One * (radius * 2f));
        if (!expanded.HasPoint(fieldPoint))
            return false;

        DanmakuYellowShotField.Remove(shot.Id);

        if (!shot.Big && AbsorbSmallShots)
        {
            _flash = 0.08f;
            OnSmallAbsorbed();
            return true;
        }

        var damage = shot.Big ? BigDamage : SmallDamage;
        if (damage < 1)
            damage = 1;

        Hp -= damage;
        if (shot.Big)
            BigHits++;
        else
            SmallHits++;

        _flash = 0.1f;
        if (Hp <= 0)
        {
            Hp = 0;
            if (shot.Big)
                BrokenByBigShot = true;
            OnBroken(shot.Big);
        }
        else
        {
            OnDamaged(shot.Big, damage);
        }

        return true;
    }

    internal void Revive()
    {
        if (_disposed)
            return;

        Hp = MaxHp;
        BrokenByBigShot = false;
    }

    internal void Place()
    {
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        var size = Node.Size;
        if (size.X < 1f || size.Y < 1f)
            size = HitSize;

        Node.PivotOffset = size * 0.5f;
        Node.Position = Center - size * 0.5f;
    }

    internal void SetModulate(Color color)
    {
        if (_disposed || !GodotObject.IsInstanceValid(Node))
            return;

        Node.Modulate = color;
    }

    internal void Tick(float dt)
    {
        if (_disposed || _flash <= 0f || !GodotObject.IsInstanceValid(Node))
            return;

        _flash -= dt;
        var punch = _flash > 0f ? 1f : 0f;
        Node.Modulate = new Color(1f, 1f, 1f, 1f).Lerp(new Color(1f, 0.92f, 0.55f), punch);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Hp = 0;
        if (GodotObject.IsInstanceValid(Node))
            Node.QueueFree();
    }

    protected virtual void OnSmallAbsorbed()
    {
    }

    protected virtual void OnDamaged(bool big, int damage)
    {
        _ = big;
        _ = damage;
    }

    protected virtual void OnBroken(bool big)
    {
        _ = big;
    }
}
