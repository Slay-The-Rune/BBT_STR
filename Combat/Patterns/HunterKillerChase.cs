using BBT_STR.Combat.Celeste;
using Godot;

namespace BBT_STR.Combat.Patterns;

// Positions are standing collider centers, in Lönn pixels relative to the current room.
// A reliable entrance starts a new visit, even for B -> A -> B.
internal readonly record struct HunterSeat(ulong Player, uint Visit, uint Sequence, byte Room, Vector2 Local)
{
    internal Vector2 Center => HunterKillerMaze.Origin(Room) + Local;
    internal Rect2 Body => new(Center - new Vector2(4, 5.5f), new Vector2(8, 11));
    internal bool Valid => Room < HunterKillerMaze.Count && Local.IsFinite()
        && new Rect2(Vector2.Zero, HunterKillerMaze.RoomSize).HasPoint(Local);

    internal HunterSeat At(Vector2 center)
    {
        var room = (byte)HunterKillerMaze.Room(center);
        return new(Player, Visit + (room == Room ? 0u : 1u), Sequence + 1, room, center - HunterKillerMaze.Origin(room));
    }

    internal bool Accepts(HunterSeat next, bool reliable) =>
        next.Valid && Player == next.Player && next.Sequence > Sequence &&
        (next.Visit == Visit ? next.Room == Room :
            reliable && next.Visit == Visit + 1 && HunterKillerMaze.Neighbors(Room, next.Room));
}

internal enum HunterStage : byte { Pursue, Track, Locked, Strike, Recover, Stunned }

internal readonly record struct HunterFrame(int Tick, HunterStage Stage, int Age, int Wave,
    ulong Target, Vector2 Position, Vector2 From, Vector2 Aim, int BridgeAge, int Entered, int PreviousRoom)
{
    internal const ulong Nobody = ulong.MaxValue;
    internal const int Shake = 12, Restore = 70, EntryWarning = 16;
    internal bool HasBridge => BridgeAge < Shake;
    internal int Room => HunterKillerMaze.Room(Position);
    internal bool Arriving => PreviousRoom >= 0 && Tick - Entered < EntryWarning;
    internal bool Warning => Stage is HunterStage.Track or HunterStage.Locked;

    internal static HunterFrame Start(Vector2 hunter) =>
        new(0, HunterStage.Pursue, 0, 0, Nobody, hunter, hunter, hunter, -1, 0, -1);

    internal HunterFrame NextTurn() => Start(Position) with { BridgeAge = BridgeAge };
}

/// <summary>One host advances the hunt at 30 Hz. No camera, local collision or render time drives target selection.</summary>
internal sealed class HunterKillerChase
{
    internal const int Goop = 114, Bite = 115, Puncture = 116;
    internal const int StunFrames = 39;
    private readonly HunterKillerMaze _map;
    private readonly HunterNavigation _navigation;
    private Vector2 _waypoint;
    private int _unseen;
    private int _nextAttempt;
    private int _used;

    internal int Move { get; }
    internal HunterFrame Frame { get; private set; }
    internal int Duration => Length(Move);
    internal int Attacks => Move == Bite ? 1 : 3;
    internal static int Length(int move) => move switch { Goop => 240, Bite => 210, Puncture => 270, _ => 0 };
    internal static int Tracking(int move) => move == Bite ? 12 : 8;
    internal static int LockTime(int move) => move == Bite ? 14 : 11;
    internal static float Speed(int move) => move switch { Goop => 6f, Bite => 9f, _ => 12f };

    internal HunterKillerChase(HunterKillerMaze map, int move, HunterFrame start)
    {
        _map = map;
        _navigation = new(map);
        Frame = start.NextTurn();
        _waypoint = Frame.Position;
        Move = move;
        _nextAttempt = move == Bite ? 70 : 27;
    }

    internal HunterFrame Advance(IReadOnlyList<HunterSeat> living, bool stomp, bool bridgeTouched)
    {
        var f = Frame with { Tick = Frame.Tick + 1, Age = Frame.Age + 1 };
        var bridge = f.BridgeAge;
        if (bridge < 0 && bridgeTouched) bridge = 0;
        else if (bridge >= 0 && bridge < HunterFrame.Restore) bridge++;
        if (bridge >= HunterFrame.Restore && !_map.Bridge.Grow(HunterNavigation.Radius).HasPoint(f.Position)
            && (!f.Warning && f.Stage != HunterStage.Strike
                || _map.Clip(f.From, f.Aim, HunterNavigation.Radius, true).IsEqualApprox(f.Aim))
            && !living.Any(s => s.Body.Intersects(_map.Bridge)))
            bridge = -1;
        f = f with { BridgeAge = bridge };
        if (stomp && f.Stage != HunterStage.Stunned)
            return Frame = f with { Stage = HunterStage.Stunned, Age = 0, Target = HunterFrame.Nobody };

        var target = Find(living, f.Target);
        if (f.Stage is HunterStage.Pursue or HunterStage.Track or HunterStage.Locked && target == null)
            f = f with { Stage = HunterStage.Pursue, Target = HunterFrame.Nobody, Age = 0 };

        switch (f.Stage)
        {
            case HunterStage.Pursue:
                f = Pursue(f, living, target);
                break;
            case HunterStage.Track:
                if (target is not { } seat || seat.Room != f.Room || !Visible(f, seat))
                {
                    f = f with { Stage = HunterStage.Pursue, Age = 0 };
                    break;
                }
                f = f with { Aim = Aim(f, seat.Center) };
                if (f.Age >= Tracking(Move))
                {
                    _used++;
                    f = f with { Stage = HunterStage.Locked, Age = 0 };
                }
                break;
            case HunterStage.Locked:
                // Lock is final. Walking behind the attacker no longer rotates its telegraph.
                if (f.Age >= LockTime(Move))
                    f = f with { Stage = HunterStage.Strike, Age = 0 };
                break;
            case HunterStage.Strike:
                var tip = Tip(f, Move);
                if (Move != Goop)
                    f = f with { Position = tip };
                if (f.Age > 2 && tip.IsEqualApprox(f.Aim))
                {
                    // Leave the terminal hitbox active for one full tick.
                    var previous = Tip(f with { Age = f.Age - 1 }, Move);
                    if (previous.IsEqualApprox(tip))
                        f = f with { Stage = HunterStage.Recover, Age = 0, Target = HunterFrame.Nobody };
                }
                break;
            case HunterStage.Stunned:
            case HunterStage.Recover:
                var pause = f.Stage == HunterStage.Stunned ? StunFrames : Move switch { Bite => 38, Goop => 12, _ => 18 };
                if (f.Age >= pause)
                {
                    f = f with { Stage = HunterStage.Pursue, Age = 0, Target = HunterFrame.Nobody };
                    _nextAttempt = f.Tick + (Move == Goop ? 14 : 18);
                }
                break;
        }
        return Frame = f;
    }

    private HunterFrame Pursue(HunterFrame f, IReadOnlyList<HunterSeat> living, HunterSeat? current)
    {
        var old = current;
        if (current is { } existing && !Visible(f, existing)) _unseen++;
        else _unseen = 0;
        if (current == null || _unseen >= 25)
        {
            var score = float.MaxValue;
            foreach (var seat in living)
            {
                var cost = f.Position.DistanceTo(seat.Center) + (Visible(f, seat) ? 0f : 1000f);
                if (cost >= score) continue;
                score = cost;
                current = seat;
            }
            _unseen = 0;
        }
        if (current is not { } prey) return f;
        var switched = old?.Player != prey.Player;
        if (switched)
            f = f with { Target = prey.Player, Age = 0 };

        var sight = Visible(f, prey);
        var distance = f.Position.DistanceTo(prey.Center);
        if (_used < Attacks && f.Tick >= _nextAttempt && f.Age >= 10 && !f.Arriving
            && distance <= (Move == Goop ? 146 : 126) && sight
            && f.Tick + Tracking(Move) + LockTime(Move) + 6 < Duration)
        {
            f = f with { Stage = HunterStage.Track, Age = 0, Wave = _used, From = f.Position };
            return f with { Aim = Aim(f, prey.Center) };
        }

        // Take the long way around the curtain, even if the heart is inches away.
        // Hold a readable run-up in clear sight instead of hovering inside the heart.
        var spacing = Move == Goop ? 90f : 64f;
        if (sight && distance <= spacing)
        {
            if (distance < 38)
            {
                var side = f.Position.X < prey.Center.X ? -1 : 1;
                var back = f.Position + new Vector2(side * 2.4f, -0.4f);
                f = f with { Position = _map.Clip(f.Position, back, HunterNavigation.Radius, f.HasBridge, f.Room) };
            }
            return f;
        }

        if (switched || f.Tick % 4 == 0 || f.Position.DistanceSquaredTo(_waypoint) < 4f
            || f.HasBridge != Frame.HasBridge)
            _waypoint = _navigation.Next(f.Position, prey.Center, f.HasBridge);

        var speed = sight ? 3.2f : Mathf.Min(5.5f, 3.8f + distance / 300f);
        var next = _map.Clip(f.Position, f.Position.MoveToward(_waypoint, speed), HunterNavigation.Radius, f.HasBridge);
        if (HunterKillerMaze.Room(next) != f.Room)
            f = f with { PreviousRoom = f.Room, Entered = f.Tick };
        return f with { Position = next };
    }

    private bool Visible(HunterFrame f, HunterSeat seat)
    {
        if (f.Room != seat.Room) return false;
        var end = _map.Clip(f.Position, seat.Center, HunterNavigation.Radius, f.HasBridge);
        if (end.DistanceSquaredTo(seat.Center) < 9f) return true;
        if (!seat.Body.Intersects(_map.Membrane)) return false;
        var mid = _map.Membrane.GetCenter().X;
        return (Math.Abs(seat.Center.X - mid) < 4f || Math.Sign(f.Position.X - mid) == Math.Sign(seat.Center.X - mid))
            && end.DistanceSquaredTo(seat.Center) <= 10f * 10f;
    }

    private Vector2 Aim(HunterFrame f, Vector2 center)
    {
        // The two outside feints precede a straight final puncture. The middle glob aims directly.
        var offset = Move switch
        {
            Goop => (f.Wave - 1) * 9,
            Puncture => f.Wave switch { 0 => -6, 1 => 5, _ => 0 },
            _ => 0,
        };
        var delta = center + Vector2.Down * offset - f.From;
        if (Mathf.Abs(delta.Y) < 4f) delta.Y = 0;
        if (delta.LengthSquared() < 1f) delta.X = 1;
        var distance = Move switch { Goop => 188f, Puncture => 152f, _ => delta.Length() + 14f };
        var intended = f.From + delta.Normalized() * distance;
        return _map.Clip(f.From, intended, HunterNavigation.Radius, f.HasBridge, f.Room);
    }

    private static HunterSeat? Find(IReadOnlyList<HunterSeat> seats, ulong id)
    {
        foreach (var seat in seats)
            if (seat.Player == id) return seat;
        return null;
    }

    internal static Vector2 Tip(HunterFrame f, int move) => f.From.MoveToward(f.Aim, f.Age * Speed(move));

    internal static bool CanStomp(HunterFrame f, int room, Rect2 previous, Rect2 body)
    {
        if (room != f.Room || f.Stage == HunterStage.Stunned || body.End.Y <= previous.End.Y) return false;
        var top = f.Position.Y - 6f;
        var contact = new Vector2(Math.Clamp(f.Position.X, body.Position.X, body.End.X), top);
        return previous.End.Y <= top + 2 && body.End.Y >= top - 1
            && body.End.X > f.Position.X - 10 && body.Position.X < f.Position.X + 10
            && HunterKillerMaze.Map.Clip(f.Position, contact, 0f, f.HasBridge).IsEqualApprox(contact);
    }

    internal static bool Hit(HunterFrame f, int move, int room, Rect2 hurt)
    {
        if (f.Stage != HunterStage.Strike || f.Room != room || f.Arriving) return false;
        var radius = move switch { Goop => 6f, Bite => 10f, _ => 4f };
        var to = Tip(f, move);
        var from = Tip(f with { Age = Math.Max(0, f.Age - 1) }, move);
        // Sample the complete segment to catch a fast narrow sting between display frames.
        for (int i = 0; i <= 4; i++)
        {
            var p = from.Lerp(to, 0.25f * i);
            var contact = p.Clamp(hurt.Position, hurt.End);
            // A jaw is wider than the navigation hull. A complete crossing of the
            // thin membrane must protect the heart even during an already locked bite.
            if (p.DistanceSquaredTo(contact) <= radius * radius
                && HunterKillerMaze.Map.Clip(p, contact, 0f, f.HasBridge).IsEqualApprox(contact)) return true;
        }
        return false;
    }
}
