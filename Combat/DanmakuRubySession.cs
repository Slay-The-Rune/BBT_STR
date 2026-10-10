using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat;

/// <summary>三条横带与右缘定点。各 pattern 只在自己的带子里放威胁。</summary>
internal static class DanmakuRubyLanes
{
    internal static Rect2 Third(Rect2 bounds, int index)
    {
        var height = bounds.Size.Y / 3f;
        var clamped = Math.Clamp(index, 0, 2);
        return new Rect2(bounds.Position.X, bounds.Position.Y + height * clamped, bounds.Size.X, height);
    }

    internal static Rect2 Top(Rect2 bounds) => Third(bounds, 0);

    internal static Rect2 Mid(Rect2 bounds) => Third(bounds, 1);

    internal static Rect2 Bottom(Rect2 bounds) => Third(bounds, 2);

    internal static float SpreadY(Rect2 band, int index, int count, float pad)
    {
        var top = band.Position.Y + pad;
        var bottom = band.End.Y - pad;
        if (bottom <= top)
            return band.GetCenter().Y;

        if (count <= 1)
            return (top + bottom) * 0.5f;

        return Mathf.Lerp(top, bottom, (index + 0.5f) / count);
    }

    internal static Vector2 RightCenter(Rect2 bounds) =>
        new(bounds.End.X - 40f, bounds.GetCenter().Y);

    internal static Vector2 RightUpper(Rect2 bounds) =>
        new(bounds.End.X - 32f, bounds.Position.Y + bounds.Size.Y * 0.16f);

    internal static Vector2 RightLower(Rect2 bounds) =>
        new(bounds.End.X - 32f, bounds.End.Y - bounds.Size.Y * 0.16f);
}

/// <summary>一场劫掠者 pattern 的框、密度、黄魂命中扫描和清场。</summary>
internal sealed class DanmakuRubySession : IDisposable
{
    internal const string HitTypePrefix = "ruby_hit_";

    private static int _nextId = 1;

    private readonly List<IDisposable> _owned = [];

    private readonly List<DanmakuYellowTarget> _targets = [];

    private readonly List<DanmakuBoxPickup> _pickups = [];

    private readonly List<Debris> _debris = [];

    private readonly List<DanmakuYellowShotField.ShotView> _shots = [];

    private readonly HashSet<int> _consumedShots = [];

    private bool _disposed;

    private DanmakuRubySession(MonsterModel enemy, DanmakuBulletField field, Rect2 bounds, string hitName)
    {
        Enemy = enemy;
        Field = field;
        Bounds = bounds;
        HitType = HitTypePrefix + hitName + "_" + _nextId++;
        AliveRaiders = DanmakuRubyRaiderCount.CountAlive();
        Density = DanmakuRubyRaiderCount.DensityFor(AliveRaiders);
    }

    internal MonsterModel Enemy { get; }

    internal DanmakuBulletField Field { get; }

    internal Rect2 Bounds { get; }

    internal string HitType { get; }

    internal int AliveRaiders { get; }

    internal float Density { get; }

    internal Rng Rng => Enemy.Rng;

    internal bool Active
    {
        get
        {
            if (_disposed || DanmakuArenaHost.Arena?.BulletField != Field)
                return false;

            var node = Field.Node;
            return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
        }
    }

    internal static async Task Run(MonsterModel enemy, string hitName, Func<DanmakuRubySession, Task> body)
    {
        if (!TryBegin(enemy, hitName, out var session))
            return;

        try
        {
            await body(session);
        }
        finally
        {
            session.Dispose();
        }
    }

    internal float ScaleInterval(float baseSeconds) =>
        DanmakuRubyRaiderCount.ScaleInterval(baseSeconds, Density);

    internal int ScaleCount(int baseCount, int min) =>
        DanmakuRubyRaiderCount.ScaleCount(baseCount, Density, min);

    internal Vector2 SoulCenter
    {
        get
        {
            var soul = DanmakuArenaHost.Arena?.LocalSoul;
            if (soul == null || !soul.ParticipatesInDanmaku || !GodotObject.IsInstanceValid(soul.Node))
                return Bounds.GetCenter();

            return soul.GetHitbox().GetCenter();
        }
    }

    internal Rect2? SoulHitbox
    {
        get
        {
            var soul = DanmakuArenaHost.Arena?.LocalSoul;
            if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
                return null;

            return soul.GetHitbox();
        }
    }

    internal async Task<float?> NextFrameAsync()
    {
        await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
        if (!Active || Enemy.Creature.IsDead)
            return null;

        var dt = await DanmakuFrameWait.NextClampedDeltaAsync();
        if (!Active || Enemy.Creature.IsDead)
            return null;

        TickPassive(dt);
        return dt;
    }

    internal async Task<bool> WaitAsync(float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            var dt = await NextFrameAsync();
            if (dt == null)
                return false;

            elapsed += dt.Value;
        }

        return Active;
    }

    internal DanmakuBullet? SpawnHit(Vector2 center, Vector2 hitSize, Vector2 velocity, int damage)
    {
        if (!Active)
            return null;

        var bullet = new DanmakuBullet
        {
            TypeId = HitType,
            Position = center - hitSize * 0.5f,
            Velocity = velocity,
            VisualSize = hitSize,
            HitboxSize = hitSize,
            TexturePath = string.Empty,
            GrazePoints = 2f,
            Indestructible = true,
            Damage = damage,
        };
        return Field.Spawn(bullet, Enemy);
    }

    internal void RemoveBullet(DanmakuBullet? bullet)
    {
        if (bullet == null || !Active)
            return;

        Field.DestroyBulletsWhere(data => ReferenceEquals(data, bullet));
    }

    internal DanmakuRubySprite Sprite(Texture2D? texture, Vector2 size, Color modulate, string name)
    {
        var sprite = DanmakuRubyArt.Sprite(Field.Node, texture, size, modulate, name);
        _owned.Add(sprite);
        return sprite;
    }

    internal T Own<T>(T item) where T : IDisposable
    {
        _owned.Add(item);
        return item;
    }

    internal DanmakuYellowTarget Target(Control visual, Vector2 center, Vector2 hitSize, int hp)
    {
        var target = DanmakuYellowTarget.Create(Field.Node, visual, center, hitSize, hp);
        _owned.Add(target);
        _targets.Add(target);
        return target;
    }

    internal DanmakuBoxPickup Pickup(Vector2 center, float tpPercent, float lifetimeSeconds = 5.5f)
    {
        var pickup = DanmakuBoxPickup.Spawn(Field.Node, center, tpPercent, lifetimeSeconds);
        _owned.Add(pickup);
        _pickups.Add(pickup);
        return pickup;
    }

    internal Vector2 RightHalfPoint(float pad = 28f)
    {
        var x = Mathf.Lerp(Bounds.GetCenter().X + 16f, Bounds.End.X - pad, Rng.NextFloat());
        var y = Mathf.Lerp(Bounds.Position.Y + pad, Bounds.End.Y - pad, Rng.NextFloat());
        return new Vector2(x, y);
    }

    internal void Burst(Vector2 center, Color color, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = Rng.NextFloat() * Mathf.Tau;
            var speed = 50f + Rng.NextFloat() * 110f;
            var size = 3f + Rng.NextFloat() * 4f;
            var node = new ColorRect
            {
                Name = "Debris",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = color,
                Size = new Vector2(size, size),
                Position = center,
                ZIndex = 3,
            };
            Field.Node.AddChildSafely(node);
            var debris = new Debris(node, center, Vector2.FromAngle(angle) * speed, 0.28f + Rng.NextFloat() * 0.2f);
            _owned.Add(debris);
            _debris.Add(debris);
        }
    }

    internal void BeginShotScan()
    {
        DanmakuYellowShotField.CopyActive(_shots);
        _consumedShots.Clear();
    }

    internal bool Offer(DanmakuYellowTarget target)
    {
        if (!target.Alive)
            return false;

        foreach (var shot in _shots)
        {
            if (!_consumedShots.Add(shot.Id))
                continue;

            var point = GlobalToField(shot.GlobalCenter);
            if (target.TryApply(shot, point))
                return true;

            _consumedShots.Remove(shot.Id);
        }

        return false;
    }

    internal Vector2 GlobalToField(Vector2 global)
    {
        var node = Field.Node;
        if (!GodotObject.IsInstanceValid(node))
            return global;

        return node.GetGlobalTransformWithCanvas().AffineInverse() * global;
    }

    internal Vector2 BulletCenter(DanmakuBullet bullet) =>
        bullet.Position + bullet.HitboxSize * 0.5f;

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        foreach (var item in _owned)
            item.Dispose();
        _owned.Clear();
        _targets.Clear();
        _pickups.Clear();
        _debris.Clear();

        if (DanmakuArenaHost.Arena?.BulletField != Field)
            return;

        Field.RemoveByTypeId(HitType);
        Field.EndSimulation();
    }

    private void TickPassive(float dt)
    {
        for (var i = _targets.Count - 1; i >= 0; i--)
        {
            if (_targets[i].Disposed)
                _targets.RemoveAt(i);
            else
                _targets[i].Tick(dt);
        }

        var soul = SoulHitbox;
        for (var i = _pickups.Count - 1; i >= 0; i--)
        {
            if (_pickups[i].Tick(soul, dt))
                _pickups.RemoveAt(i);
        }

        for (var i = _debris.Count - 1; i >= 0; i--)
        {
            if (_debris[i].Tick(dt))
                _debris.RemoveAt(i);
        }
    }

    private static bool TryBegin(MonsterModel enemy, string hitName, out DanmakuRubySession session)
    {
        session = null!;
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return false;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        session = new DanmakuRubySession(enemy, field, bounds, hitName);
        return true;
    }

    private sealed class Debris : IDisposable
    {
        private readonly ColorRect _node;

        private readonly float _life;

        private Vector2 _position;

        private Vector2 _velocity;

        private float _age;

        private bool _disposed;

        internal Debris(ColorRect node, Vector2 position, Vector2 velocity, float life)
        {
            _node = node;
            _position = position;
            _velocity = velocity;
            _life = life;
        }

        internal bool Tick(float dt)
        {
            if (_disposed)
                return true;

            _age += dt;
            _velocity.Y += 280f * dt;
            _position += _velocity * dt;
            if (GodotObject.IsInstanceValid(_node))
            {
                _node.Position = _position;
                var fade = 1f - Mathf.Clamp(_age / _life, 0f, 1f);
                _node.Modulate = new Color(1f, 1f, 1f, fade);
            }

            if (_age >= _life)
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
            if (GodotObject.IsInstanceValid(_node))
                _node.QueueFree();
        }
    }
}
