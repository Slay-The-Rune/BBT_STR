using BBT_STR.Combat;
using Godot;

internal static class PurpleSoulScenarios
{
    private const float Dt = 1f / 60f;

    private static readonly Rect2 Travel = new(0f, 0f, 300f, 300f);

    internal static void Run(Action<bool, string> check)
    {
        foreach (var hz in new[] { 30, 60, 100, 144 })
        {
            var down = new DanmakuPurpleSoulInput { Down = true };
            foreach (var motion in new[] { RailsAt(0), GridAt(0, 0) })
            {
                for (var i = 0; i < hz; i++)
                    motion.Tick(Travel, 1f / hz, i < hz * 0.30f ? down : default, 300f);
                check(motion.LaneY == 1, $"{motion.Mode} at {hz} Hz consumes a 300ms press only once");
                motion.Tick(Travel, 1f / hz, down, 300f);
                check(motion.LaneY == 2, $"{motion.Mode} at {hz} Hz responds to a new press immediately");
            }
        }
        RailsStayPut(check);
        RailsTapClimbsOneLane(check);
        RailsHoldClimbsToTheTop(check);
        RailsSlideDoesNotChangeLane(check);
        RailsLeftWinsWhenBothHorizontalKeysAreHeld(check);
        RailsLongFrameTapStillHops(check);
        GridOpensOnAnInnerNode(check);
        GridTapMovesOneCell(check);
        GridHoldCrossesTheRow(check);
        GridEdgeIgnoresFurtherLeft(check);
        GridDiagonalStartsOnOneAxis(check);
    }

    private static void RailsStayPut(Action<bool, string> check)
    {
        var motion = RailsAt(1);
        var before = (motion.X, motion.Y, motion.LaneY);
        Frames(motion, default, 60);
        check(Near(motion.X, before.X) && Near(motion.Y, before.Y) && motion.LaneY == before.LaneY,
            "紫魂横轨没有输入时停在中轨。");
    }

    private static void RailsTapClimbsOneLane(Action<bool, string> check)
    {
        var motion = RailsAt(2);
        motion.Tick(Travel, Dt, Up, 300f);
        Frames(motion, default, 60);
        check(motion.LaneY == 1 && Near(motion.Y, 150f),
            "紫魂横轨点按上只换一条轨。");
    }

    private static void RailsHoldClimbsToTheTop(Action<bool, string> check)
    {
        var motion = RailsAt(2);
        Frames(motion, Up, 60);
        check(motion.LaneY == 0 && Near(motion.Y, 0f),
            "紫魂横轨按住上会连续换到顶轨并停住。");
    }

    private static void RailsSlideDoesNotChangeLane(Action<bool, string> check)
    {
        var motion = RailsAt(1);
        Frames(motion, Left, 12);
        check(motion.LaneY == 1 && Near(motion.X, 90f) && Near(motion.Y, 150f),
            "紫魂横轨按住左只沿当前轨滑动。");
    }

    private static void RailsLeftWinsWhenBothHorizontalKeysAreHeld(Action<bool, string> check)
    {
        var motion = RailsAt(1);
        Frames(motion, new DanmakuPurpleSoulInput { Left = true, Right = true }, 12);
        check(Near(motion.X, 90f),
            "紫魂横轨左右同时按时向左滑。");
    }

    private static void RailsLongFrameTapStillHops(Action<bool, string> check)
    {
        var motion = RailsAt(2);
        motion.Tick(Travel, 0.1f, Up, 300f);
        check(motion.LaneY == 1 && motion.Y < 300f,
            "紫魂横轨长帧上的点按仍会换轨。");
    }

    private static void GridOpensOnAnInnerNode(Action<bool, string> check)
    {
        var motion = new DanmakuPurpleSoulMotion();
        motion.Reset(DanmakuPurpleSoulMode.Grid, Travel, new Vector2(150f, 150f));
        check(motion.LaneX == 1 && motion.LaneY == 1 && Near(motion.X, 100f) && Near(motion.Y, 100f),
            "紫魂格子从框心吸附到内圈交点。");
    }

    private static void GridTapMovesOneCell(Action<bool, string> check)
    {
        var motion = GridAt(0, 0);
        motion.Tick(Travel, Dt, Right, 300f);
        Frames(motion, default, 60);
        check(motion.LaneX == 1 && motion.LaneY == 0 && Near(motion.X, 100f) && Near(motion.Y, 0f),
            "紫魂格子点按右只跳一格。");
    }

    private static void GridHoldCrossesTheRow(Action<bool, string> check)
    {
        var motion = GridAt(0, 0);
        Frames(motion, Right, 60);
        check(motion.LaneX == 3 && motion.LaneY == 0 && Near(motion.X, 300f) && Near(motion.Y, 0f),
            "紫魂格子按住右会一路跳到这一行的尽头。");
    }

    private static void GridEdgeIgnoresFurtherLeft(Action<bool, string> check)
    {
        var motion = GridAt(0, 0);
        Frames(motion, Left, 30);
        check(motion.LaneX == 0 && motion.LaneY == 0 && Near(motion.X, 0f) && Near(motion.Y, 0f),
            "紫魂格子在左缘再按左不会离开交点。");
    }

    private static void GridDiagonalStartsOnOneAxis(Action<bool, string> check)
    {
        var motion = GridAt(0, 2);
        Frames(motion, new DanmakuPurpleSoulInput { Right = true, Up = true }, 5);
        check(motion.LaneX == 1 && motion.LaneY == 2 && motion.X > 0f && Near(motion.Y, 200f),
            "紫魂格子斜向按键先沿一条轴跳，另一轴先不动。");
    }

    private static DanmakuPurpleSoulMotion RailsAt(int lane)
    {
        var motion = new DanmakuPurpleSoulMotion();
        motion.Reset(DanmakuPurpleSoulMode.Rails, Travel, new Vector2(150f, 150f));
        motion.SnapToLane(Travel, 0, lane);
        return motion;
    }

    private static DanmakuPurpleSoulMotion GridAt(int column, int row)
    {
        var motion = new DanmakuPurpleSoulMotion();
        motion.Reset(DanmakuPurpleSoulMode.Grid, Travel, Vector2.Zero);
        motion.SnapToLane(Travel, column, row);
        return motion;
    }

    private static void Frames(DanmakuPurpleSoulMotion motion, DanmakuPurpleSoulInput input, int frames)
    {
        for (var i = 0; i < frames; i++)
            motion.Tick(Travel, Dt, input, 300f);
    }

    private static bool Near(float value, float expected) => Mathf.Abs(value - expected) < 0.05f;

    private static DanmakuPurpleSoulInput Left => new() { Left = true };

    private static DanmakuPurpleSoulInput Right => new() { Right = true };

    private static DanmakuPurpleSoulInput Up => new() { Up = true };
}
