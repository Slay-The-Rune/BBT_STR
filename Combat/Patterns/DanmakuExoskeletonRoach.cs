using Godot;
using Score = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore;
using Beat = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Beat;
using Move = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Move;
using Gait = BBT_STR.Combat.Patterns.DanmakuExoskeletonScore.Gait;

namespace BBT_STR.Combat.Patterns;

internal static partial class DanmakuExoskeletonPattern
{
    private static void PlaceActors(Node2D stage, Layout layout, Rig?[] rigs, Score score, float frame)
    {
        var blend = Smooth(frame, -Score.Arrival, 0) * (1 - Smooth(frame, score.Duration, score.Duration + Score.Retreat));
        var view = stage.GetGlobalTransformWithCanvas().AffineInverse() * stage.GetViewportRect();
        var clock = Mathf.Clamp(frame, 0, score.Duration);
        var carrier = PropMotion(view, layout, score, clock);
        for (var i = 0; i < rigs.Length; i++)
        {
            var pose = i == score.Carrier ? carrier : null;
            foreach (var b in score.Beats)
            {
                if (pose.HasValue || b.Actor != i || !b.OnStage(clock)) continue;
                pose = TrackPose(view, layout, b, clock - b.Fire);
            }
            rigs[i]?.Place(pose, frame, blend, i, view.Position.Y - 120);
        }
    }

    private static Pose TrackPose(Rect2 view, Layout layout, Beat b, float t)
    {
        if (t < 0)
        {
            var lip = layout.Map(b.At(0));
            var far = b.Mirror ? view.End.X + 90 : view.Position.X - 90;
            // Brake at the lip, rock back under load, then push off. No idle perch.
            var u = 1 + t / b.Warning;
            var load = Smooth(u, .25f, .77f) * (1 - Smooth(u, .77f, 1));
            var x = Mathf.Lerp(far, lip.X, 1 - Mathf.Pow(1 - u, 6)) - b.Facing * 30 * load;
            var cue = Smooth(u, .12f, .62f);
            var pose = new Pose(new(x, lip.Y), b.Facing, Brace: load, Reach: cue * (1 - load));
            return b.Action switch
            {
                Move.Drop => pose with { Tilt = .87f * cue, Look = cue, Reach = cue, Brace = load * .35f },
                Move.Fly => pose with { Tilt = -.63f * cue, Look = -cue, Wings = cue, Reach = .65f * cue },
                Move.Snag => pose with { Tilt = -.32f * cue, Look = -cue, Wings = .82f * cue,
                    Hook = cue, Scramble = load },
                _ => pose with { Tilt = .2f * load, Twist = b.RunStyle == Gait.Reverse ? load : 0 }
            };
        }
        if (t < b.Active) return AttackPose(layout, b, t);

        var exit = layout.Map(b.At(b.Active));
        var side = b.At(b.Active).X < 0 ? -1 : 1;
        var distance = side < 0 ? view.Position.X - 90 - exit.X : view.End.X + 90 - exit.X;
        var progress = (t - b.Active) / Score.ExitFrames;
        var end = AttackPose(layout, b, b.Active);
        var departing = exit + new Vector2(distance, b.Action == Move.Sling ? -300 : 0) * progress * progress;
        return end with { Center = departing, Reach = 1 - progress };
    }

    private static Pose AttackPose(Layout layout, Beat b, float t)
    {
        var pose = new Pose(layout.Map(b.At(t)), b.Facing);
        var push = 1 - Smooth(t, 0, 5);
        var local = t - b.Shift;
        switch (b.Action)
        {
            case Move.Run:
                if (b.RunStyle == Gait.Dash) return pose with { Reach = push };
                var brake = Smooth(t, Beat.BrakeAt - 3, Beat.BrakeAt) * (1 - Smooth(t, Beat.Restart, Beat.Restart + 2));
                var reverse = b.RunStyle == Gait.Reverse;
                var flip = reverse && t >= Beat.Restart - 1;
                var twist = reverse ? Smooth(t, Beat.BrakeAt - 1, Beat.Restart - 2) * (1 - Smooth(t, Beat.Restart - 1, Beat.Restart + 2)) : 0;
                return pose with { Tilt = brake * .32f, Scramble = brake, Facing = flip ? -b.Facing : b.Facing,
                    Twist = twist, Brace = brake, Reach = push + Smooth(t, 16, 18) * (1 - Smooth(t, 18, 22)) };
            case Move.Drop:
                var swing = Beat.Swing(local) * (1 - Smooth(local, Beat.LetGo, Beat.Land));
                var hold = local is >= Beat.Catch and < Beat.LetGo;
                var pin = layout.Map(new(b.GripX, b.Lane)) + Vector2.Down * HangBend(local);
                return pose with { Tilt = swing + .87f * push, Feet = hold ? 2 : 0, Grip = pin,
                    Look = 1 - Smooth(local, Beat.LetGo, Beat.Land), Reach = Mathf.Max(push, Mathf.Min(swing, 1)),
                    Brace = Smooth(local, 18, 21) * (1 - Smooth(local, 21, 25)) };
            case Move.Fly:
                var flying = 1 - Smooth(local, Beat.Land, Beat.Land + 4);
                return pose with { Wings = flying, Look = -flying, Reach = Mathf.Max(push, Smooth(local, 14, 19) * flying),
                    Tilt = -.63f * (1 - Smooth(local, 15, Beat.Land)), Brace = .6f * Smooth(local, 18, 21) * flying };
            case Move.Snag:
                var wings = 1 - Smooth(t, b.Landing, b.Active);
                var stuck = local is >= Beat.Hook and < Beat.Escape;
                return pose with
                {
                    Wings = wings * (.82f + .18f * Smooth(local, 3, 8)), Scramble = stuck ? 1 : 0, Feet = stuck ? 1 : 0,
                    Tilt = wings * (-.32f + (stuck ? Mathf.Sin(2.4f * local) * .27f : 0)),
                    Hook = 1 - Smooth(local, Beat.Escape, Beat.Escape + 2), Look = stuck ? .75f : -wings,
                    Reach = Smooth(local, 14, 17) * (1 - Smooth(local, 17, 23)),
                    Grip = layout.Map(new(b.GripX, b.Lane)) + Vector2.Down * HookBend(b, t)
                };
            default:
                return SlingPose(layout, b, t, pose);
        }
    }

    // Turn the head and feelers first. The shell follows through the impact,
    // then both pairs of limbs kick out in the new direction.
    private static Pose SlingPose(Layout layout, Beat b, float t, Pose pose)
    {
        var heading = layout.Map(b.At(t + 4)) - layout.Map(b.At(t - 1));
        var turn = layout.Map(b.At(t + 8)) - layout.Map(b.At(t + 2));
        var aim = Mathf.Atan2(heading.Y, b.Facing * heading.X);
        var look = turn.IsZeroApprox() ? 0 : Mathf.Clamp(heading.AngleTo(turn) * b.Facing, -1, 1);
        var impact = Score.FirstBounce + Score.BounceInterval * Mathf.Round((t - Score.FirstBounce) / Score.BounceInterval);
        var age = t - impact;
        var brace = Smooth(age, -6, 0) * (1 - Smooth(age, 0, 3));
        var kick = Smooth(age, 0, 3) * (1 - Smooth(age, 3, 8));
        return pose with { Tilt = aim, Look = look, Brace = brace, Curl = .7f * (1 - kick), Reach = kick };
    }

    private static Pose? PropMotion(Rect2 view, Layout layout, Score score, float frame)
    {
        if (!score.HasRig) return null;
        var rig = layout.Map(new(.5f, Score.RigY));
        var first = score.Beats[0];
        var launch = first.Action == Move.Sling;
        var full = score.CarryFrames == Score.FullCarry;
        var perch = new Vector2(-first.Facing * 85, -8);
        if (frame < score.CarryFrames)
        {
            var edge = view.End.X - rig.X + 100;
            if (full && frame < Score.Fetch)
                return new Pose(rig + new Vector2(Mathf.Lerp(-104, edge, Smooth(frame, 0, Score.Fetch)), 52), 1);

            var placed = full ? Score.SetDown : Score.QuickCarry - 8;
            var travel = Smooth(frame, full ? Score.Fetch : 0, placed);
            var bob = Mathf.Sin(frame * .74f);
            rig += new Vector2(edge * (1 - travel), (bob * 5 - 8) * (1 - travel));
            var foot = rig + new Vector2(0, 52);
            var handle = rig + Vector2.Down * RigHalfHeight;
            layout.Launcher = new(rig);
            if (frame < placed) return new Pose(foot, -1, -.1f + .09f * bob, Carry: 1, Grip: handle, Brace: .3f * (1 + bob));
            if (!full)
            {
                var climb = Smooth(frame, placed, score.CarryFrames);
                return new Pose(foot.Lerp(rig + perch, climb), first.Facing, -.3f, 1 - climb, Carry: 1 - climb, Grip: handle);
            }
            var reach = Smooth(frame, placed, Score.Pluck);
            var leave = Smooth(frame, Score.Pluck + 1, Score.FullCarry);
            var bend = 8 * (frame < Score.Pluck ? Smooth(frame, Score.Pluck - 3, Score.Pluck) : Recoil(frame - Score.Pluck));
            layout.Launcher = new(rig, Vector2.Down * bend);
            var at = foot + new Vector2(-56 * reach, -29 * reach);
            at.X = Mathf.Lerp(at.X, view.Position.X - 100, leave);
            return new Pose(at, leave > 0 ? -1 : 1, -.38f * (1 - leave), Wings: Mathf.Sin(leave * Mathf.Pi),
                Carry: 1 - leave, Grip: handle.Lerp(rig + Vector2.Down * bend, reach), Pluck: true);
        }

        var charge = frame - first.Start;
        // Pull against the launch direction and straighten in the final snap.
        var loaded = new Vector2(-first.Facing * 17, layout.Map(first.At(0)).Y - rig.Y);
        var pull = Vector2.Zero;
        if (launch && charge >= 0)
        {
            if (frame < first.Fire)
            {
                pull = loaded * Smooth(charge, 6, 21);
                pull.X *= 1 - Smooth(charge, 21, Score.ChargeFrames);
            }
            else if (frame < first.Fire + 10)
                pull = Vector2.Down * loaded.Y * Recoil(frame - first.Fire);
        }
        else if (full && frame < Score.Pluck + 10)
            pull.Y = 8 * Recoil(frame - Score.Pluck);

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
        var point = Smooth(charge, 14, Score.ChargeFrames);
        var center = rig + perch * step + pull - Vector2.Down * (10 * Mathf.Sin(Mathf.Pi * roll));
        var aim = AttackPose(layout, first, 0).Tilt;
        return new Pose(center, first.Facing, -Mathf.Pi * roll + (aim - Mathf.Pi) * point,
            Scramble: roll * (1 - point), Curl: .7f * point, Brace: roll * (1 - point), Reach: Mathf.Sin(point * Mathf.Pi));
    }
}
