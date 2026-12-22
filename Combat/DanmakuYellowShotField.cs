using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>黄魂玩家子弹场（点射 / 蓄力大招）。</summary>
internal static class DanmakuYellowShotField
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal readonly List<Shot> Shots = [];
        internal Control? Root;
        internal Control? ExternalParent;
        internal int NextId = 1;
    }

    internal readonly struct ShotView
    {
        internal int Id { get; init; }

        internal Vector2 GlobalCenter { get; init; }

        internal Vector2 Velocity { get; init; }

        internal bool Big { get; init; }
    }

    internal static int ActiveCount
    {
        get
        {
            var count = 0;
            foreach (var shot in Data.Shots)
            {
                if (shot.Alive)
                    count++;
            }

            return count;
        }
    }

    internal static void Spawn(Vector2 center, Vector2 velocity, bool big, float accelX = 0f)
    {
        EnsureRoot();
        if (Data.Root == null)
            return;

        var texture = big
            ? DanmakuYellowSoulAssets.BigShot
            : DanmakuYellowSoulAssets.Shot;
        if (texture == null)
            return;

        var texSize = texture.GetSize();
        // 大招初始 image_xscale=0.1 / image_yscale=2：用 Scale 绕中心变形。
        // 禁止只改 Size + StretchMode.Keep（贴图仍按原尺寸画在左上角，发射瞬间会偏）。
        var startScale = big ? new Vector2(0.1f, 2f) : Vector2.One;

        var node = new TextureRect
        {
            Name = big ? "YellowBigShot" : "YellowShot",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = texSize,
            PivotOffset = texSize * 0.5f,
            Scale = startScale,
            Position = center - texSize * 0.5f,
            Modulate = big ? new Color(1f, 1f, 1f, 0.5f) : Colors.White,
            ZIndex = 1,
        };
        Data.Root.AddChildSafely(node);

        if (velocity.LengthSquared() > 1f)
            node.Rotation = velocity.Angle();

        Data.Shots.Add(new Shot
        {
            Id = Data.NextId++,
            Node = node,
            Velocity = velocity,
            AccelAlong = accelX,
            Big = big,
            BaseTextureSize = texSize,
        });
    }

    internal static void CopyActive(List<ShotView> into)
    {
        into.Clear();
        foreach (var shot in Data.Shots)
        {
            if (!shot.Alive)
                continue;

            into.Add(new ShotView
            {
                Id = shot.Id,
                GlobalCenter = GlobalCenter(shot),
                Velocity = shot.Velocity,
                Big = shot.Big,
            });
        }
    }

    internal static void Remove(int id)
    {
        for (var i = Data.Shots.Count - 1; i >= 0; i--)
        {
            if (Data.Shots[i].Id != id)
                continue;

            Data.Shots[i].Dispose();
            Data.Shots.RemoveAt(i);
            return;
        }
    }

    internal static void Redirect(int id, Vector2 velocity)
    {
        foreach (var shot in Data.Shots)
        {
            if (shot.Id != id || !shot.Alive)
                continue;

            shot.Velocity = velocity;
            shot.AccelAlong = 0f;
            if (velocity.LengthSquared() > 1f)
                shot.Node.Rotation = velocity.Angle();
            return;
        }
    }

    /// <summary>没有弹幕场地时，子弹挂到这个控件上（建筑师过场）。</summary>
    internal static void SetExternalParent(Control? parent) => Data.ExternalParent = parent;

    internal static void Tick(double delta)
    {
        EnsureRoot();
        var field = SoulSimulation.CurrentArena?.BulletField;
        var bounds = Data.ExternalParent != null
            ? new Rect2(-2000f, -2000f, 4000f, 4000f)
            : field?.PlayableBounds
                ?? SoulSimulation.CurrentArena?.BulletCoordinateBounds
                ?? new Rect2(0, 0, 400, 400);

        var deltaF = (float)delta;
        for (var i = Data.Shots.Count - 1; i >= 0; i--)
        {
            var shot = Data.Shots[i];
            if (!shot.Alive)
            {
                Data.Shots.RemoveAt(i);
                continue;
            }

            if (shot.AccelAlong != 0f && shot.Velocity.LengthSquared() > 1f)
                shot.Velocity += shot.Velocity.Normalized() * shot.AccelAlong * deltaF;

            shot.Node.Position += shot.Velocity * deltaF;
            if (shot.Velocity.LengthSquared() > 1f)
                shot.Node.Rotation = shot.Velocity.Angle();

            if (shot.Big)
                TickBigScale(shot, deltaF);

            var hitbox = GetHitbox(shot);
            field?.DestroyBulletsIntersecting(hitbox, allowIndestructible: false);

            var center = hitbox.GetCenter();
            if (center.X > bounds.End.X + 80f
                || center.Y > bounds.End.Y + 80f
                || center.Y < bounds.Position.Y - 80f
                || center.X < bounds.Position.X - 120f)
            {
                shot.Dispose();
                Data.Shots.RemoveAt(i);
            }
        }
    }

    internal static void Clear()
    {
        foreach (var shot in Data.Shots)
            shot.Dispose();
        Data.Shots.Clear();

        if (Data.Root != null && GodotObject.IsInstanceValid(Data.Root))
            Data.Root.QueueFree();
        Data.Root = null;
    }

    private static void EnsureRoot()
    {
        if (Data.Root != null && GodotObject.IsInstanceValid(Data.Root))
            return;

        if (Data.ExternalParent != null && GodotObject.IsInstanceValid(Data.ExternalParent))
        {
            var external = new Control
            {
                Name = "YellowShotField",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 22,
            };
            Data.ExternalParent.AddChildSafely(external);
            Data.Root = external;
            return;
        }

        var arena = SoulSimulation.CurrentArena;
        if (arena == null)
            return;

        var root = new Control
        {
            Name = "YellowShotField",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 1,
        };
        arena.BulletField?.Node.AddChildSafely(root);
        if (root.GetParent() == null)
            arena.Node.AddChildSafely(root);
        Data.Root = root;
    }

    private static void TickBigScale(Shot shot, float deltaF)
    {
        var frame = deltaF * 60f;
        var scale = shot.Node.Scale;
        var sx = Mathf.MoveToward(scale.X, 1f, 0.1f * frame);
        var sy = Mathf.MoveToward(scale.Y, 1f, 0.1f * frame);
        shot.Node.Scale = new Vector2(sx, sy);

        var alpha = Mathf.Min(1f, shot.Node.Modulate.A + 0.1f * frame);
        shot.Node.Modulate = new Color(1f, 1f, 1f, alpha);
    }

    private static Rect2 GetHitbox(Shot shot)
    {
        var center = shot.Node.Position + shot.BaseTextureSize * 0.5f;
        var visual = shot.BaseTextureSize * shot.Node.Scale;
        var size = shot.Big
            ? visual * new Vector2(0.7f, 0.55f)
            : visual * 0.85f;
        return new Rect2(center - size * 0.5f, size);
    }

    private static Vector2 GlobalCenter(Shot shot)
    {
        var localCenter = shot.Node.Position + shot.Node.PivotOffset;
        if (shot.Node.GetParent() is CanvasItem parent && GodotObject.IsInstanceValid(parent))
            return parent.GetGlobalTransform() * localCenter;

        return localCenter;
    }

    private sealed class Shot
    {
        internal int Id { get; init; }

        internal required TextureRect Node { get; init; }

        internal Vector2 Velocity { get; set; }

        internal float AccelAlong { get; set; }

        internal bool Big { get; init; }

        internal Vector2 BaseTextureSize { get; init; }

        internal bool Alive => GodotObject.IsInstanceValid(Node);

        internal void Dispose()
        {
            if (GodotObject.IsInstanceValid(Node))
                Node.QueueFree();
        }
    }
}
