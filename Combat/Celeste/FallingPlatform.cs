using Godot;

namespace BBT_STR.Combat.Celeste;

/// <summary>Ordinary falling blocks, in map pixels. Shared with Room Lab.</summary>
internal struct FallingPlatform
{
    private enum Stage { Waiting, Warning, Moving, Landed }
    private Stage _stage;
    private float _time;
    internal float Speed { get; private set; }
    internal readonly bool Safe => _stage == Stage.Landed && _time >= 0.2f;
    internal readonly bool Shaking => _stage == Stage.Warning || (_stage == Stage.Landed && !Safe);

    internal float Advance(int id, Rect2 box, bool climbFall, DanmakuSoul? soul, float scale, float dt)
    {
        var body = soul?.GetMovementWorldRect() ?? default;
        bool top = soul != null && body.End.Y <= box.Position.Y + 0.001f * scale
            && box.Intersects(new Rect2(body.Position + Vector2.Down * scale, body.Size));
        bool OnSide(int dir) => soul != null && box.Intersects(new Rect2(
            body.Position + Vector2.Right * (dir * scale), body.Size));
        bool grip = DanmakuBlueSoulGameplay.IsClimbing && OnSide(DanmakuBlueSoulGameplay.Facing);
        bool riding = top || grip;
        if (_stage == Stage.Waiting)
        {
            if (top || (climbFall && grip)) _stage = Stage.Warning;
            return 0f;
        }

        _time += dt;
        if (_stage == Stage.Landed)
        {
            if (_time < 0.2f || DanmakuParkourSolids.DropDistance(id, box, scale) < scale)
                return 0f;
            _stage = Stage.Warning;
            _time = 0f;
            return 0f;
        }
        if (_stage == Stage.Warning)
        {
            if (_time < 0.2f - 0.00001f) return 0f;
            if (_time < 0.6f - 0.00001f && (top || (climbFall && (OnSide(-1) || OnSide(1)))))
                return 0f;
            _stage = Stage.Moving;
        }
        Speed = Math.Min(160f, Speed + 500f * dt);
        float requested = Speed * scale * dt;
        float delta = DanmakuParkourSolids.DropDistance(id, box, requested);
        if (delta < requested)
        {
            _stage = Stage.Landed;
            Speed = _time = 0f;
        }
        if (soul != null && delta > 0f)
        {
            float push = riding ? delta : body.Position.Y >= box.End.Y - 0.001f
                && body.Position.X < box.End.X && body.End.X > box.Position.X
                ? Math.Max(0f, box.End.Y + delta - body.Position.Y) : 0f;
            if (push > 0f)
                soul.Node.Position += Vector2.Down * DanmakuParkourSolids.DropDistance(id, body, push);
        }
        return delta;
    }
}
