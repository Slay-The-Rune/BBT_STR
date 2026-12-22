using Godot;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Beat = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Beat;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;
using Gait = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Gait;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    // One pose per survivor. Carrying and winding up take precedence over waiting
    // at the edge, and never spawn an extra actor or a second damage source.
    private static void PlaceActors(Node2D stage, Layout layout, Rig?[] rigs, Score score, float frame)
    {
        var blend = Smooth(frame, -Score.Arrival, 0) * (1 - Smooth(frame, score.Duration, score.Duration + Score.Retreat));
        frame = Mathf.Clamp(frame, 0, score.Duration);
        var propPose = PropMotion(stage, layout, score, frame);
        for (var i = 0; i < rigs.Length; i++)
        {
            var pose = i == score.Carrier && propPose.HasValue
                ? propPose.Value : TrackPose(layout, score, i, frame);
            rigs[i]?.Place(pose, frame, blend, i);
        }
    }

    private static Pose TrackPose(Layout layout, Score score, int actor, float frame)
    {
        Beat? last = null, next = null;
        foreach (var b in score.Beats)
        {
            if (b.Actor != actor) continue;
            if (frame < b.Fire) { next = b; break; }
            if (frame < b.End) return AttackPose(layout, b, frame - b.Fire);
            last = b;
        }

        // Each actor waits at a different height outside the wall. Approach the
        // assigned lane only on the cue, without changing size or crossing the box.
        var exit = last?.At(last.Value.Active);
        var side = next?.Facing ?? (exit!.Value.X < .5f ? 1 : -1);
        var lane = next?.Lane ?? last!.Value.Destination;
        var cue = next is { } upcoming ? Smooth(frame, upcoming.Start, upcoming.Fire) : 0;
        var waiting = (actor + .5f) * (2.5f / score.ActorCount) - .25f;
        var perch = layout.Map(new(side > 0 ? -.08f : 1.08f, Mathf.Lerp(waiting, lane, cue)));
        perch.X -= side * 31 * (1 - cue);
        if (last is { } previous)
        {
            var duration = Mathf.Min(11, next?.Fire - previous.End ?? 11);
            var travel = Smooth(frame, previous.End, previous.End + duration);
            perch = layout.Map(exit!.Value).Lerp(perch, travel);
            perch.X -= side * 22 * Mathf.Sin(Mathf.Pi * travel);
        }
        return new(perch, side, Wings: .55f * Mathf.Sin(Mathf.Pi * cue), Light: 1.15f + .7f * cue);
    }

    private static Pose AttackPose(Layout layout, Beat b, float t)
    {
        var pose = new Pose(layout.Map(b.At(t)), b.Facing);
        switch (b.Action)
        {
            case Move.Run when b.RunStyle != Gait.Dash:
                var brake = Smooth(t, Beat.BrakeAt - 2, Beat.BrakeAt) * (1 - Smooth(t, Beat.Restart, Beat.Restart + 2));
                var flip = b.RunStyle == Gait.Reverse && t >= Beat.Restart - 1;
                return pose with { Tilt = brake * .25f, Scramble = brake, Facing = flip ? -b.Facing : b.Facing };
            case Move.Drop:
                var swing = Smooth(t, Beat.Hang - 2, Beat.Hang + 2) * (1 - Smooth(t, Beat.LetGo, Beat.Land));
                var hold = t is >= Beat.Hang and < Beat.LetGo;
                var pin = layout.Map(new(b.GripX, b.Lane)) + Vector2.Down * 5 * Smooth(t, Beat.Hang, Beat.Hang + 2);
                return pose with { Tilt = 1.57f * swing, Feet = hold ? 2 : 0, Grip = pin };
            case Move.Fly:
                return pose with
                {
                    Wings = Smooth(t, 3, 7) * (1 - Smooth(t, Beat.Land, Beat.Land + 4)),
                    Tilt = -.55f * Smooth(t, 4, 9) * (1 - Smooth(t, 15, Beat.Land))
                };
            case Move.Snag:
                var wings = Smooth(t, 5, Beat.Hook) * (1 - Smooth(t, Beat.Settle, b.Active));
                var stuck = t is >= Beat.Hook and < Beat.Escape;
                return pose with
                {
                    Wings = wings, Scramble = stuck ? 1 : 0, Feet = stuck ? 1 : 0,
                    Tilt = wings * (-.42f + (stuck ? Mathf.Sin(2.4f * t) * .19f : 0)),
                    Grip = layout.Map(new(b.GripX, b.Lane)) + Vector2.Down * HookBend(b, t)
                };
            case Move.Sling:
                return pose with
                {
                    Tilt = -Mathf.Pi - Smooth(t, 0, 5) * (Mathf.Pi / 2 + .13f) + Mathf.Max(t - 8, 0) * .19f,
                    Curl = 1, Scramble = .6f, Light = 2.05f
                };
            default:
                return pose;
        }
    }

    private static Pose? PropMotion(Node2D stage, Layout layout, Score score, float frame)
    {
        if (!score.HasRig) return null;
        var rig = layout.Map(new(.5f, Score.RigY));
        var first = score.Beats[0];
        var launch = first.Action == Move.Sling;
        var full = score.CarryFrames == Score.FullCarry;
        var perch = new Vector2(-first.Facing * 85, -8);
        if (frame < score.CarryFrames)
        {
            var edge = (stage.GetGlobalTransformWithCanvas().AffineInverse() * stage.GetViewportRect().End).X - rig.X + 85;
            if (full && frame < 18)
                return new Pose(rig + new Vector2(Mathf.Lerp(-104, edge, Smooth(frame, 0, 18)), 48), 1);

            var placed = full ? 38 : 15;
            var travel = Smooth(frame, full ? 18 : 0, placed);
            var bob = Mathf.Sin(frame * 1.36f);
            rig += new Vector2(edge * (1 - travel), (bob * 4 - 6) * (1 - travel));
            var foot = rig + new Vector2(0, 50);
            var handle = rig + Vector2.Down * RigHalfHeight;
            layout.Launcher = new(rig, 0);
            if (frame < placed) return new Pose(foot, -1, -.08f + .05f * bob, Carry: 1, Grip: handle);
            if (!full)
            {
                var climb = Smooth(frame, placed, score.CarryFrames);
                return new Pose(foot.Lerp(rig + perch, climb), first.Facing, -.3f, 1 - climb, Carry: 1 - climb, Grip: handle);
            }
            var reach = Smooth(frame, placed, PluckFrame);
            var leave = Smooth(frame, PluckFrame + 1, Score.FullCarry);
            var bend = 6 * (frame < PluckFrame ? Smooth(frame, PluckFrame - 2, PluckFrame) : Recoil(frame - PluckFrame));
            layout.Launcher = new(rig, bend, frame is >= PluckFrame - 2 and <= PluckFrame + 1);
            var at = foot + new Vector2(-56 * reach, -29 * reach);
            var target = TrackPose(layout, score, score.Carrier, Score.FullCarry);
            // Follow the top edge, then drop outside the lip where this actor enters.
            var corner = new Vector2(target.Center.X, at.Y);
            var point = at.Lerp(corner, Smooth(leave, 0, .5f)).Lerp(target.Center, Smooth(leave, .5f, 1));
            return new Pose(point, leave > 0 ? target.Facing : 1, -.38f * (1 - leave), Wings: Mathf.Sin(leave * Mathf.Pi),
                Carry: 1 - leave, Grip: handle.Lerp(rig + Vector2.Down * bend, reach), Pluck: true,
                Light: Mathf.Lerp(1.85f, target.Light, leave));
        }

        var charge = frame - first.Start;
        var pull = launch && charge >= 0
            ? frame < first.Fire
                ? (layout.Map(first.At(0)).Y - rig.Y) * Smooth(charge, 7, Score.ChargeFrames)
                : frame < first.Fire + 10 ? -24 * Recoil(frame - first.Fire) : 0
            : full && frame < PluckFrame + 10 ? 6 * Recoil(frame - PluckFrame) : 0;
        layout.Launcher = new(rig, pull);
        if (!launch || frame >= first.Fire) return null;
        if (charge < 0)
        {
            var approach = score.CarryFrames == 0 ? Smooth(frame, 0, first.Start) : 1;
            var from = layout.Map(new(first.Mirror ? 1 : 0, -.43f));
            var at = from.Lerp(rig + perch, approach) - Vector2.Down * (32 * Mathf.Sin(Mathf.Pi * approach));
            return new Pose(at, first.Facing, -.3f * (1 - approach), 1 - approach);
        }
        var step = 1 - Smooth(charge, 0, 9);
        var roll = Smooth(charge, 3, 11);
        var center = rig + perch * step + Vector2.Down * (pull - 10 * Mathf.Sin(Mathf.Pi * roll));
        return new Pose(center, first.Facing, -Mathf.Pi * roll, Scramble: roll, Curl: Smooth(charge, 14, 24));
    }
}
