using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat.Patterns;

/// <summary>搬运甲虫脊柱的副本，让血条、意图和受击盒留在原位。</summary>
internal sealed class DanmakuSlumberingBeetleBall : IDisposable
{
    private const float FoldAt = 0.70f;
    private const float FoldedFrame = 1.25f;
    private readonly Node2D _original;
    private readonly Node2D _actor;
    private readonly MegaSprite _spine;
    private readonly Vector2 _fullScale;
    private readonly Vector2 _curledScale;
    private readonly Vector2 _homePivot;
    private readonly float _homeRotation;
    private readonly bool _wasVisible;
    private MegaTrackEntry? _track;
    private Vector2 _pivot;
    private bool _folded;
    private bool _restored;

    internal Vector2 HomeCenter { get; }

    internal static DanmakuSlumberingBeetleBall? TryCreate(Control interior, MonsterModel enemy)
    {
        if (enemy is not SlumberingBeetle ||
            NCombatRoom.Instance?.GetCreatureNode(enemy.Creature)?.Visuals is not { } visuals ||
            visuals.GetCurrentBody() is not { } body || !body.IsClass(MegaSprite.spineClassName) ||
            ClassDB.Instantiate(MegaSprite.spineClassName).AsGodotObject() is not Node2D actor)
            return null;

        actor.Name = "SlumberingBeetleBall";
        actor.ZIndex = 1;
        // Share only skeleton data. Duplicating and freeing Spine's generated mesh children
        // leaves stale native pointers when the sprite rebuilds its skeleton.
        interior.AddChild(actor);
        try
        {
            using var resource = body.Call("get_skeleton_data_res");
            actor.Call("set_skeleton_data_res", resource).Dispose();
            actor.Call("set_update_mode", 2).Dispose(); // SpineSprite.UpdateMode.Manual
            var center = visuals.Bounds.GetGlobalTransformWithCanvas() * (visuals.Bounds.Size * 0.5f);
            var centerLocal = body.GetGlobalTransformWithCanvas().AffineInverse() * center;
            return new DanmakuSlumberingBeetleBall(interior, body, actor, centerLocal);
        }
        catch
        {
            actor.QueueFree();
            return null;
        }
    }

    private DanmakuSlumberingBeetleBall(Control interior, Node2D original, Node2D actor, Vector2 centerLocal)
    {
        _original = original;
        _actor = actor;
        _spine = new MegaSprite(actor);
        _wasVisible = original.Visible;
        var into = interior.GetGlobalTransformWithCanvas().AffineInverse() * original.GetGlobalTransformWithCanvas();
        HomeCenter = into * centerLocal;
        _homeRotation = into.Rotation;
        _fullScale = into.Scale;
        _curledScale = new Vector2(Mathf.Sign(_fullScale.X), Mathf.Sign(_fullScale.Y)) * DanmakuSlumberingBeetlePlan.CurledVisualScale;
        _homePivot = centerLocal;
        actor.Visible = false;
    }

    internal bool Place(Vector2 center, float curled, float spin, float flash)
    {
        if (!GodotObject.IsInstanceValid(_actor))
            return false;
        if (_track == null)
        {
            using var state = _spine.TryGetAnimationState();
            if (state == null)
                return false;
            state.SetAnimation("roll", loop: false);
            _track = state.GetCurrent(0);
            if (_track == null)
                return false;
            _track.SetMixDuration(0f);
            _track.SetTimeScale(0f);
            _actor.Show();
            if (GodotObject.IsInstanceValid(_original))
                _original.Hide();
        }

        // Vanilla roll crosses the entire combat scene and uncurls mid-attack.
        // Sample its wind-up and lock the clean, debris-free shell pose for the ride.
        if (curled < FoldAt)
        {
            _folded = false;
            _track.SetTrackTime(0.27f * curled / FoldAt);
            _actor.Call("update_skeleton", 0f).Dispose();
            _pivot = _homePivot;
        }
        else if (!_folded)
        {
            _track.SetTrackTime(FoldedFrame);
            using var skeleton = _spine.GetSkeleton();
            if (skeleton == null)
                return false;

            // The roll bone adds 20% magnification and the ground shadow rotates
            // with the sprite. Strip both before measuring the actual shell pivot.
            using var axis = skeleton.FindBone("roll_axis");
            using var shadow = skeleton.FindSlot("roll_shadow");
            var normalize = Callable.From<GodotObject>(_ =>
            {
                axis?.SetScaleX(1f);
                axis?.SetScaleY(1f);
                shadow?.BoundObject.Call("set_attachment", default(Variant)).Dispose();
            });
            var hooked = _spine.ConnectBeforeWorldTransformsChange(normalize) == Error.Ok;
            try
            {
                _actor.Call("update_skeleton", 0f).Dispose();
                _pivot = skeleton.GetBounds().GetCenter();
            }
            finally
            {
                if (hooked)
                    _spine.DisconnectBeforeWorldTransformsChange(normalize);
            }
            _folded = true;
        }

        var scale = _fullScale.Lerp(_curledScale, curled);
        // Compress the 2350-unit standing silhouette to the ~1100-unit shell
        // width before Spine swaps its attachments at the end of the wind-up.
        if (!_folded)
            scale.X *= 1f - 0.50f * DanmakuSlumberingBeetlePlan.Smooth((curled - 0.37f) / (FoldAt - 0.37f));
        var rotation = _homeRotation + (_folded ? spin : 0f);
        _actor.Rotation = rotation;
        _actor.Scale = scale;
        _actor.Position = center - (_pivot * scale).Rotated(rotation);
        _actor.Modulate = new Color(1f + curled * 0.38f + flash * 0.92f, 1f + curled * 0.27f + flash * 0.25f, 1f + curled * 0.48f);
        return true;
    }

    public void Dispose()
    {
        if (_restored)
            return;
        _restored = true;
        _track?.Dispose();
        if (GodotObject.IsInstanceValid(_actor))
        {
            _actor.Hide();
            _actor.QueueFree();
        }

        if (_wasVisible && GodotObject.IsInstanceValid(_original))
            _original.Visible = true;
    }
}

/// <summary>预览带、泥点、犁地滚迹、碎土和残影。只为弹场中仍存活的碎土绘制实体。</summary>
internal sealed class DanmakuSlumberingBeetleFx : IDisposable
{
    private const float StampLife = 0.36f;
    private const float BurstLife = 0.26f;
    private readonly List<(DanmakuBullet Bullet, float Age)> _chunks;
    private readonly List<Speck> _specks = [];
    private readonly List<Trail> _stamps = [];
    private readonly List<Ghost> _ghosts = [];
    private float _clock;
    private Vector2 _ball;
    private float _spin;
    private float _charge;
    private bool _rolled;
    private bool _fallback;
    private Vector2 _previewA;
    private Vector2 _previewB;
    private float _preview = -1f;
    private Vector2 _impact;
    private float _impactAngle;
    private float _impactAge = BurstLife;

    internal Node2D Node { get; } = new() { Name = "SlumberRollFx" };
    internal DanmakuSlumberingBeetleArt.Surface Surface { get; } = new();

    internal DanmakuSlumberingBeetleFx(List<(DanmakuBullet Bullet, float Age)> chunks)
    {
        _chunks = chunks;
        Surface.Mask.ShowBehindParent = true;
        Node.AddChild(Surface.Mask);
        Surface.Paint.Draw += DrawGround;
        Node.Draw += Draw;
    }

    public void Dispose()
    {
        if (!GodotObject.IsInstanceValid(Node))
            return;
        Surface.Paint.Draw -= DrawGround;
        Node.Draw -= Draw;
        Node.QueueFree();
    }

    internal void Tick(float dt)
    {
        _clock += dt;
        _impactAge += dt;
        for (var i = _specks.Count - 1; i >= 0; i--)
        {
            var speck = _specks[i];
            speck.Age += dt;
            speck.Position += speck.Velocity * dt;
            speck.Velocity += Vector2.Down * (380f * dt);
            if (speck.Age >= speck.Life)
                _specks.RemoveAt(i);
            else
                _specks[i] = speck;
        }

        while (_stamps.Count > 0 && _clock - _stamps[0].Time >= StampLife)
            _stamps.RemoveAt(0);
        while (_ghosts.Count > 0 && _clock - _ghosts[0].Time >= 0.12f)
            _ghosts.RemoveAt(0);
        Surface.Paint.QueueRedraw();
        Node.QueueRedraw();
    }

    internal void Preview(Vector2 start, Vector2 end, float progress)
    {
        _previewA = start;
        _previewB = end;
        _preview = progress;
    }

    internal void ClearPreview() => _preview = -1f;

    internal void Spew(Vector2 origin, Vector2 inward)
    {
        for (var i = 0; i < 5; i++)
        {
            var angle = (i - 2) * 0.49f + 0.18f * Mathf.Sin(_clock * 55f + i);
            var speed = 96f + (i * 71 % 94);
            _specks.Add(new Speck(origin, inward.Rotated(angle) * speed, 0.24f + i * 0.01f, 1.9f + i % 3));
        }
    }

    internal void Impact(Vector2 position, Vector2 inward)
    {
        _impact = position;
        _impactAge = 0f;
        _impactAngle = inward.Angle();
        for (var i = 0; i < 14; i++)
        {
            var ray = inward.Rotated((i - 6.5f) * 0.22f);
            var speed = 150f + (i * 53 % 193);
            _specks.Add(new Speck(position, ray * speed, 0.24f + i % 4 * 0.035f, 2.5f + i % 4));
        }
    }

    internal void Stamp(Vector2 from, Vector2 to, float distance)
    {
        var delta = to - from;
        _stamps.Add(new Trail(from, delta.Angle(), delta.Length(), distance, _clock));
    }

    internal void NoteBall(Vector2 center, float spin, float curled, float flash, bool fallback)
    {
        _ball = center;
        _spin = spin;
        _charge = flash;
        _rolled = curled >= 0.9f;
        _fallback = fallback;
        if (_rolled && (_ghosts.Count == 0 || _clock - _ghosts[^1].Time >= 0.025f))
            _ghosts.Add(new Ghost(center, spin, _clock));
    }

    internal void HideBall() => _rolled = _fallback = false;

    private void DrawGround()
    {
        foreach (var stamp in _stamps)
            DrawStamp(stamp);
        if (_preview >= 0f)
            DrawPreview();
    }

    private void Draw()
    {
        if (_impactAge < BurstLife)
            DrawImpact();

        foreach (var ghost in _ghosts)
        {
            var age = (_clock - ghost.Time) / 0.12f;
            if (ghost.Position.DistanceSquaredTo(_ball) < 24f)
                continue;
            var frame = Mathf.Min(2, (int)(age * 3f));
            if (DanmakuSlumberingBeetleArt.Smear(frame) is not { } texture)
                continue;

            Node.DrawSetTransform(ghost.Position, ghost.Angle);
            Node.DrawTextureRect(texture, new Rect2(-60f, -60f, 120f, 120f), false,
                new Color(2.3f, 1.9f, 2.4f, 0.72f * (1f - age)));
        }
        Node.DrawSetTransform(Vector2.Zero, 0f);
        foreach (var speck in _specks)
        {
            var alpha = 1f - speck.Age / speck.Life;
            var tail = speck.Position - speck.Velocity * 0.022f;
            Node.DrawLine(tail, speck.Position, new Color(0.95f, 0.62f, 0.27f, alpha * 0.85f), speck.Size * alpha + 0.5f);
        }

        if (_rolled || _fallback)
            DrawShell();
        foreach (var (bullet, age) in _chunks)
        {
            if (!bullet.Consumed)
                DrawChunk(bullet, age);
        }
        Node.DrawSetTransform(Vector2.Zero, 0f);
    }

    private void DrawShell()
    {
        Node.DrawSetTransform(_ball, _spin);
        var glint = new Color(0.77f + _charge * 0.23f, 0.47f, 1f - _charge * 0.58f);
        Node.DrawCircle(Vector2.Zero, 61f, new Color(glint, 0.14f));
        for (var i = 0; i < 3; i++)
        {
            var angle = i * Mathf.Tau / 3f;
            Node.DrawArc(Vector2.Zero, 60f + 2f * i, angle, angle + 1.35f, 20, new Color(glint, 0.63f), 3f, true);
        }

        if (!_fallback)
            return;
        // A debug override can run on another monster with no beetle skeleton.
        Node.DrawCircle(Vector2.Zero, 54f, new Color("442349"));
        Node.DrawArc(Vector2.Zero, 53f, 0f, Mathf.Tau, 44, glint, 2f, true);
        for (var i = 0; i < 5; i++)
        {
            Node.DrawSetTransform(_ball, _spin + Mathf.Tau * i / 5f);
            Node.DrawArc(new Vector2(25f, 0f), 25f, -1.7f, 1.5f, 16, new Color("9957a4"), 7f, true);
            Node.DrawCircle(new Vector2(36f, 0f), 5f, new Color("49b6a5"));
        }
        Node.DrawCircle(Vector2.Zero, 14f, new Color("24152c"));
    }

    private void DrawPreview()
    {
        var ground = Surface.Paint;
        var delta = _previewB - _previewA;
        var length = delta.Length();
        if (length < 1f)
            return;

        ground.DrawSetTransform(_previewA, delta.Angle());
        const float half = DanmakuSlumberingBeetlePlan.CollisionRadius;
        var charge = DanmakuSlumberingBeetlePlan.Smooth(_preview);
        var tint = new Color(1f, 0.35f + 0.17f * charge, 0.41f);
        ground.DrawRect(new Rect2(0f, -half, length, half * 2f), new Color(tint, 0.12f + charge * 0.12f));
        for (var edge = -1; edge <= 1; edge += 2)
        {
            var a = new Vector2(0f, edge * (half - 1f));
            var b = new Vector2(length, a.Y);
            for (var i = 1; i <= 3; i++)
            {
                var inset = Vector2.Up * (edge * (i * 4f - 1f));
                ground.DrawLine(a + inset, b + inset, new Color(tint, (4 - i) * 0.042f), 4f);
            }
            ground.DrawLine(a, b, new Color(tint, 0.52f + charge * 0.36f), 2f);
            ground.DrawLine(a, a + (b - a) * charge, new Color(1f, 0.85f, 0.65f, 0.83f), 2f);
        }
        var shift = 64f * (_preview + _preview * _preview);
        for (var x = shift % 64f; x < length; x += 64f)
        {
            var fade = Mathf.Clamp(Mathf.Min(x, length - x) / 24f, 0f, 1f);
            if (x < 10f)
                continue;
            var tip = new Vector2(x, 0f);
            var ink = new Color(tint, fade * (0.45f + charge * 0.40f));
            ground.DrawLine(tip - new Vector2(9f, 10f), tip, ink, 3f, true);
            ground.DrawLine(tip + new Vector2(-9f, 10f), tip, ink, 3f, true);
        }
        ground.DrawSetTransform(Vector2.Zero, 0f);
    }

    private void DrawImpact()
    {
        var t = _impactAge / BurstLife;
        var radius = 15f + 62f * (1f - (1f - t) * (1f - t));
        var light = new Color(1f, 0.83f, 0.53f, 1f - t);
        Node.DrawSetTransform(_impact, _impactAngle);
        Node.DrawArc(Vector2.Zero, radius, -1.44f, -0.25f, 20, light, 1f + 3f * (1f - t), true);
        Node.DrawArc(Vector2.Zero, radius, 0.17f, 1.34f, 20, light, 1f + 3f * (1f - t), true);
        for (var i = -3; i <= 3; i++)
        {
            var ray = Vector2.Right.Rotated(i * 0.44f + 0.08f * Mathf.Sin(i * 2f));
            var side = ray.Orthogonal() * (4f * (1f - t));
            var basePoint = ray * (radius * 0.53f);
            var tip = ray * (radius + (i % 2 == 0 ? 34f : 10f) * (1f - t));
            Node.DrawColoredPolygon([basePoint - side, tip, basePoint + side], light);
        }
        Node.DrawSetTransform(Vector2.Zero, 0f);
    }

    private void DrawStamp(Trail stamp)
    {
        var ground = Surface.Paint;
        var alpha = 1f - (_clock - stamp.Time) / StampLife;
        ground.DrawSetTransform(stamp.Position, stamp.Rotation);
        var span = new Rect2(0f, -11f, stamp.Length + 0.5f, 22f);
        // Sample consecutive slices from the original long furrow instead of
        // compressing its entire 737 px texture into every 24 px stamp.
        if (DanmakuSlumberingBeetleArt.Streak is { } texture)
        {
            var source = new Rect2(stamp.Distance, 0f, stamp.Length, texture.GetHeight());
            ground.DrawTextureRectRegion(texture, span, source, new Color(2.5f, 2.1f, 1.9f, alpha));
        }
        ground.DrawLine(new Vector2(0f, 9f), new Vector2(stamp.Length, 9f), new Color(1f, 0.62f, 0.27f, alpha * 0.56f), 1.6f);
        ground.DrawSetTransform(Vector2.Zero, 0f);
    }

    private void DrawChunk(DanmakuBullet bullet, float age)
    {
        var center = bullet.Position + bullet.HitboxSize * 0.5f;
        Node.DrawSetTransform(center, bullet.Velocity.Angle() + age * 5.5f);
        var rim = new Color(1f, 0.79f, 0.46f);
        Node.DrawCircle(Vector2.Zero, 15.5f, new Color(rim, 0.23f));
        Node.DrawCircle(Vector2.Zero, 13f, rim);
        if (DanmakuSlumberingBeetleArt.Chunk is { } texture)
            Node.DrawTextureRect(texture, new Rect2(-12f, -12f, 24f, 24f), false, new Color(4.4f, 3.6f, 3.2f));
        else
            Node.DrawCircle(Vector2.Zero, 10f, new Color("814328"));
        Node.DrawArc(Vector2.Zero, 11f, 3.55f, 4.58f, 12, new Color("fff3c6"), 2f, true);
    }

    private struct Speck(Vector2 position, Vector2 velocity, float life, float size)
    {
        internal Vector2 Position = position;
        internal Vector2 Velocity = velocity;
        internal float Age;
        internal float Life = life;
        internal float Size = size;
    }

    private readonly record struct Trail(Vector2 Position, float Rotation, float Length, float Distance, float Time);
    private readonly record struct Ghost(Vector2 Position, float Angle, float Time);
}
