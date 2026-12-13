using Godot;

namespace BBT_STR.Combat;

/// <summary>紫魂轨道形态。横轨对应 <c>obj_purplecontrols</c> mode 1，格子对应 mode 2。</summary>
internal enum DanmakuPurpleSoulMode
{
    Rails,
    Grid,
}

/// <summary>本帧按住的方向。左右同时按时，横轨滑动让左键生效。</summary>
internal readonly struct DanmakuPurpleSoulInput
{
    internal bool Left { get; init; }

    internal bool Right { get; init; }

    internal bool Up { get; init; }

    internal bool Down { get; init; }
}

/// <summary>
/// 紫魂移动。原作战斗 30 帧，换轨 20 / 22 像素一帧，点按缓冲 2 帧。
/// 横轨可以边滑边换轨；格子必须落到交点才接受下一格，一次只走一格。
/// </summary>
internal sealed class DanmakuPurpleSoulMotion
{
    internal const int RailCount = 3;

    internal const int GridCount = 4;

    internal const float RailsSwapPxPerSec = 20f * 30f;

    internal const float GridSwapPxPerSec = 22f * 30f;

    internal const float BufferSeconds = 2f / 30f;

    internal const float HoldRepeatSeconds = 11f / 30f;

    private float _bufL;
    private float _bufR;
    private float _bufU;
    private float _bufD;
    private bool _wasL;
    private bool _wasR;
    private bool _wasU;
    private bool _wasD;
    private float _holdSeconds;

    internal DanmakuPurpleSoulMode Mode { get; private set; }

    internal int LaneX { get; private set; }

    internal int LaneY { get; private set; }

    internal float X { get; private set; }

    internal float Y { get; private set; }

    internal static Vector2 Point(DanmakuPurpleSoulMode mode, Rect2 travel, int column, int row)
    {
        if (mode == DanmakuPurpleSoulMode.Rails)
        {
            row = Mathf.Clamp(row, 0, RailCount - 1);
            return new Vector2(travel.Position.X, Coord(travel.Position.Y, travel.End.Y, row, RailCount));
        }

        column = Mathf.Clamp(column, 0, GridCount - 1);
        row = Mathf.Clamp(row, 0, GridCount - 1);
        return new Vector2(
            Coord(travel.Position.X, travel.End.X, column, GridCount),
            Coord(travel.Position.Y, travel.End.Y, row, GridCount));
    }

    internal void Reset(DanmakuPurpleSoulMode mode, Rect2 travel, Vector2 from)
    {
        Mode = mode;
        ClearInput();
        if (mode == DanmakuPurpleSoulMode.Rails)
        {
            LaneX = 0;
            LaneY = 1;
            X = ClampToSpan(from.X, travel.Position.X, travel.End.X);
            Y = Point(DanmakuPurpleSoulMode.Rails, travel, 0, LaneY).Y;
            return;
        }

        SnapNearest(travel, from);
    }

    /// <summary>把心放到指定轨或交点，并清掉还没用掉的方向。</summary>
    internal void SnapToLane(Rect2 travel, int column, int row)
    {
        ClearInput();
        if (Mode == DanmakuPurpleSoulMode.Rails)
        {
            LaneY = Mathf.Clamp(row, 0, RailCount - 1);
            X = ClampToSpan(X, travel.Position.X, travel.End.X);
            Y = Point(DanmakuPurpleSoulMode.Rails, travel, 0, LaneY).Y;
            return;
        }

        LaneX = Mathf.Clamp(column, 0, GridCount - 1);
        LaneY = Mathf.Clamp(row, 0, GridCount - 1);
        var point = Point(DanmakuPurpleSoulMode.Grid, travel, LaneX, LaneY);
        X = point.X;
        Y = point.Y;
    }

    /// <summary>框缩放后留在同一格，进行中的换轨直接落到目标格。</summary>
    internal void Conform(Rect2 travel)
    {
        if (Mode == DanmakuPurpleSoulMode.Rails)
        {
            LaneY = Mathf.Clamp(LaneY, 0, RailCount - 1);
            X = ClampToSpan(X, travel.Position.X, travel.End.X);
            Y = Point(DanmakuPurpleSoulMode.Rails, travel, 0, LaneY).Y;
            return;
        }

        LaneX = Mathf.Clamp(LaneX, 0, GridCount - 1);
        LaneY = Mathf.Clamp(LaneY, 0, GridCount - 1);
        var point = Point(DanmakuPurpleSoulMode.Grid, travel, LaneX, LaneY);
        X = point.X;
        Y = point.Y;
    }

    /// <returns>这一帧是否开始了一次新的换轨。</returns>
    internal bool Tick(
        Rect2 travel,
        float dt,
        DanmakuPurpleSoulInput input,
        float slidePxPerSec,
        float swapScaleX = 1f,
        float swapScaleY = 1f)
    {
        if (dt < 0f)
            dt = 0f;

        Poll(input, dt);
        var hopped = Mode == DanmakuPurpleSoulMode.Rails
            ? MoveRails(travel, dt, input, slidePxPerSec, Mathf.Max(0f, swapScaleY))
            : MoveGrid(travel, dt, Mathf.Max(0f, swapScaleX), Mathf.Max(0f, swapScaleY));
        // A buffered press can start exactly one hop. Holding gets its own repeat clock.
        if (hopped)
        {
            _bufL = _bufR = _bufU = _bufD = 0f;
            _holdSeconds = 0f;
        }
        return hopped;
    }

    private void MoveHorizontal(Rect2 travel, float dt, DanmakuPurpleSoulInput input, float slidePxPerSec)
    {
        var slide = Mathf.Max(0f, slidePxPerSec);
        if (input.Left)
            X -= slide * dt;
        else if (input.Right)
            X += slide * dt;

        X = ClampToSpan(X, travel.Position.X, travel.End.X);
    }

    private bool MoveRails(Rect2 travel, float dt, DanmakuPurpleSoulInput input, float slidePxPerSec, float swapScaleY)
    {
        var hopped = false;
        var targetY = Point(DanmakuPurpleSoulMode.Rails, travel, 0, LaneY).Y;
        if (Mathf.IsEqualApprox(Y, targetY))
        {
            var next = LaneY;
            if (_bufU > 0f && LaneY > 0)
                next = LaneY - 1;
            else if (_bufD > 0f && LaneY < RailCount - 1)
                next = LaneY + 1;

            if (next != LaneY)
            {
                var nextY = Point(DanmakuPurpleSoulMode.Rails, travel, 0, next).Y;
                hopped = !Mathf.IsEqualApprox(Y, nextY);
                LaneY = next;
                targetY = nextY;
            }
        }

        Y = Approach(Y, targetY, RailsSwapPxPerSec * swapScaleY * dt);
        MoveHorizontal(travel, dt, input, slidePxPerSec);
        return hopped;
    }

    private bool MoveGrid(Rect2 travel, float dt, float swapScaleX, float swapScaleY)
    {
        var hopped = false;
        var target = Point(DanmakuPurpleSoulMode.Grid, travel, LaneX, LaneY);
        if (Mathf.IsEqualApprox(X, target.X) && Mathf.IsEqualApprox(Y, target.Y))
        {
            var nextX = LaneX;
            var nextY = LaneY;
            if (_bufL > 0f && LaneX > 0)
                nextX = LaneX - 1;
            else if (_bufR > 0f && LaneX < GridCount - 1)
                nextX = LaneX + 1;
            else if (_bufU > 0f && LaneY > 0)
                nextY = LaneY - 1;
            else if (_bufD > 0f && LaneY < GridCount - 1)
                nextY = LaneY + 1;

            if (nextX != LaneX || nextY != LaneY)
            {
                var next = Point(DanmakuPurpleSoulMode.Grid, travel, nextX, nextY);
                hopped = !Mathf.IsEqualApprox(X, next.X) || !Mathf.IsEqualApprox(Y, next.Y);
                LaneX = nextX;
                LaneY = nextY;
                target = next;
            }
        }

        X = Approach(X, target.X, GridSwapPxPerSec * swapScaleX * dt);
        Y = Approach(Y, target.Y, GridSwapPxPerSec * swapScaleY * dt);
        return hopped;
    }

    private void Poll(DanmakuPurpleSoulInput input, float dt)
    {
        var freshL = Mode == DanmakuPurpleSoulMode.Grid && input.Left && !_wasL;
        var freshR = Mode == DanmakuPurpleSoulMode.Grid && input.Right && !_wasR;
        var freshU = input.Up && !_wasU;
        var freshD = input.Down && !_wasD;

        // 先消耗旧缓冲，再记下这一帧的新按键。点按即使这一帧很长也能换轨。
        _bufL = Mathf.Max(0f, _bufL - dt);
        _bufR = Mathf.Max(0f, _bufR - dt);
        _bufU = Mathf.Max(0f, _bufU - dt);
        _bufD = Mathf.Max(0f, _bufD - dt);

        if (freshL)
            _bufL = BufferSeconds;
        if (freshR)
            _bufR = BufferSeconds;
        if (freshU)
            _bufU = BufferSeconds;
        if (freshD)
            _bufD = BufferSeconds;

        if (freshL || freshR || freshU || freshD)
        {
            if (!freshL)
                _bufL = 0f;
            if (!freshR)
                _bufR = 0f;
            if (!freshU)
                _bufU = 0f;
            if (!freshD)
                _bufD = 0f;
            _holdSeconds = 0f;
        }
        else
        {
            _holdSeconds = input.Up || input.Down || input.Left || input.Right ? _holdSeconds + dt : 0f;
            if (_holdSeconds >= HoldRepeatSeconds)
            {
                if (input.Left && _bufL <= 0f)
                    _bufL = 0.0001f;
                if (input.Right && _bufR <= 0f)
                    _bufR = 0.0001f;
                if (input.Up && _bufU <= 0f)
                    _bufU = 0.0001f;
                if (input.Down && _bufD <= 0f)
                    _bufD = 0.0001f;
            }
        }

        _wasL = input.Left;
        _wasR = input.Right;
        _wasU = input.Up;
        _wasD = input.Down;
    }

    private void SnapNearest(Rect2 travel, Vector2 from)
    {
        var bestX = 0;
        var bestY = 0;
        var best = float.MaxValue;
        for (var y = 0; y < GridCount; y++)
        {
            for (var x = 0; x < GridCount; x++)
            {
                var point = Point(DanmakuPurpleSoulMode.Grid, travel, x, y);
                var distance = from.DistanceSquaredTo(point);
                if (distance >= best)
                    continue;

                best = distance;
                bestX = x;
                bestY = y;
            }
        }

        LaneX = bestX;
        LaneY = bestY;
        var snapped = Point(DanmakuPurpleSoulMode.Grid, travel, LaneX, LaneY);
        X = snapped.X;
        Y = snapped.Y;
    }

    private void ClearInput()
    {
        _bufL = _bufR = _bufU = _bufD = 0f;
        _wasL = _wasR = _wasU = _wasD = false;
        _holdSeconds = 0f;
    }

    private static float Approach(float current, float target, float maxDelta)
    {
        var delta = target - current;
        if (Mathf.Abs(delta) <= Mathf.Max(0f, maxDelta))
            return target;

        return current + Mathf.Sign(delta) * maxDelta;
    }

    private static float Coord(float min, float max, int index, int count)
    {
        if (count <= 1)
            return (min + max) * 0.5f;

        return Mathf.Lerp(min, max, index / (float)(count - 1));
    }

    private static float ClampToSpan(float value, float a, float b)
    {
        var min = Mathf.Min(a, b);
        var max = Mathf.Max(a, b);
        return Mathf.Clamp(value, min, max);
    }
}
