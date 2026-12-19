using BBT_STR.Combat.Celeste;
using BBT_STR.Combat.Patterns;
using Godot;

static void Check(bool success, string scenario)
{
    if (!success) throw new InvalidOperationException(scenario);
    Console.WriteLine("PASS " + scenario);
}

static HunterSeat Seat(ulong player, Vector2 center)
{
    var room = (byte)HunterKillerMaze.Room(center);
    return new HunterSeat(player, 0, 0, room, center - HunterKillerMaze.Origin(room));
}

var map = HunterKillerMaze.Map;
var tiles = map.World.Solids;
Check(map.Doors.Count == 7 && map.World.Triggers.Count == 0 && map.World.Entities.Count(e => e.Name == "seeker") == 1
    && Enumerable.Range(0, 120).All(x => tiles[x, 0] && tiles[x, 47])
    && Enumerable.Range(0, 48).All(y => tiles[0, y] && tiles[119, y]),
    "sealed six-room hunt, seven open seams, one pursuer and no completion triggers");
Traversal.Run(map);
Traversal.WallContacts(map);

var b = Seat(1, new Vector2(335, 120));
var a = b.At(new Vector2(309, 120));
var back = a.At(b.Center);
Check(!b.Accepts(a, false) && b.Accepts(a, true) && a.Accepts(back, true)
    && !back.Accepts(b with { Sequence = 99 }, false) && !back.Accepts(a, true)
    && !b.Accepts(b.At(new Vector2(668, 244)), true)
    && !b.Accepts(b with { Sequence = 1, Local = new Vector2(float.NaN, 0) }, false),
    "B to A to B rejects stale display, duplicate entrances, non-neighbors and nonfinite positions");

var mouth = new Vector2(map.Membrane.Position.X - HunterNavigation.Radius - 0.01f, map.Membrane.End.Y - 6);
var closing = HunterFrame.Start(mouth) with { Stage = HunterStage.Strike };
var shielded = new Rect2(map.Membrane.End.X + 0.5f, mouth.Y - 5, 8, 9);
Check(!HunterKillerChase.Hit(closing, HunterKillerChase.Bite, closing.Room, shielded)
    && HunterKillerChase.Hit(closing, HunterKillerChase.Bite, closing.Room, new Rect2(shielded.Position - new Vector2(6, 0), shielded.Size)),
    "a complete membrane crossing protects the heart while its exposed side remains vulnerable");
var feet = new Rect2(mouth.X - 4, mouth.Y - 17, 8, 11);
var falling = new Rect2(feet.Position - new Vector2(0, 4), feet.Size);
Check(HunterKillerChase.CanStomp(closing, closing.Room, falling, feet)
    && !HunterKillerChase.CanStomp(closing, closing.Room, feet, falling)
    && !HunterKillerChase.CanStomp(closing, 0, falling, feet), "only downward same-room contact stomps the back");

var first = HunterFrame.Start(map.Hunter);
var target = Seat(1, map.Spawn);
var visitor = Seat(2, map.Spawn + Vector2.Right * 320);
var chase = new HunterKillerChase(map, HunterKillerChase.Bite, first);
var selected = chase.Advance([visitor, target], false, false);
Check(selected.Target == 1, "one hunter chooses the visible player and ignores the other room's matching coordinates");
var switched = chase.Advance([visitor], false, false);
Check(switched.Target == 2, "dead target releases its pursuit without waiting for a return");
var stunned = chase.Advance([visitor], true, true);
Check(stunned.Stage == HunterStage.Stunned && stunned.BridgeAge == 0, "stomp and bridge touch can occur on the same tick");
for (int i = 0; i < HunterFrame.Shake; i++) chase.Advance([visitor], false, false);
var resumed = chase.Frame.NextTurn();
Check(!resumed.HasBridge && resumed.BridgeAge == HunterFrame.Shake && resumed.Position == stunned.Position
    && resumed.Tick == 0, "a broken bridge retains its age and pursuer position across card turns");
for (int i = 0; i < HunterFrame.Restore; i++) chase.Advance([visitor], false, false);
Check(chase.Frame.HasBridge && chase.Frame.Stage != HunterStage.Stunned, "the hunt resumes and the bridge restores off camera");

foreach (var move in new[] { HunterKillerChase.Goop, HunterKillerChase.Bite, HunterKillerChase.Puncture })
{
    var run = new HunterKillerChase(map, move, first);
    var warnings = new HashSet<int>();
    var contacts = new HashSet<int>();
    var prior = first;
    var strikes = 0;
    for (var t = 1; t <= run.Duration; t++)
    {
        var state = run.Advance([target], false, false);
        if (state.Tick != t || !map.Clear(state.Position, HunterNavigation.Radius, state.HasBridge))
            throw new Exception($"Embedded or stalled hunter at {t}");
        if (state.Stage == HunterStage.Locked)
        {
            warnings.Add(state.Wave);
            if (prior.Stage == HunterStage.Locked && state.Aim != prior.Aim) throw new Exception("aim drift");
        }
        if (state.Stage == HunterStage.Strike)
        {
            if (!warnings.Contains(state.Wave)) throw new Exception("unwarned attack");
            if (state.Age == 0) strikes++;
            if (HunterKillerChase.Hit(state, move, visitor.Room, target.Body)) throw new Exception("cross-room hit");
            if (HunterKillerChase.Hit(state, move, target.Room, target.Body))
                contacts.Add(move == HunterKillerChase.Goop ? 0 : state.Wave);
        }
        prior = state;
    }
    Check(strikes == run.Attacks && contacts.Count >= 1 && contacts.Count <= (move == 116 ? 3 : 1),
        $"move {move} telegraphs before every attack, with a finite clock and room-local contact");
}

foreach (var side in new[] { -1, 1 })
{
    var start = HunterFrame.Start(new Vector2(156 + side * 55, 350));
    var other = Seat(2, new Vector2(156 - side * 55, 350));
    var pursuit = new HunterKillerChase(map, 116, start);
    var above = false;
    for (int i = 0; i < pursuit.Duration; i++)
    {
        var f = pursuit.Advance([other], false, false);
        if (f.Position.Y < 265) above = true;
        if (!map.Clear(f.Position, HunterNavigation.Radius, f.HasBridge)) throw new Exception("Crossed the curtain");
        if (!above && f.Warning) throw new Exception("Aimed through the curtain");
    }
    Check(above, "the hunter must go over the membrane from side " + side);
}

var timings = 0;
foreach (var move in new[] { 114, 116 })
    for (int age = 16; age <= 34; age++)
    {
        var run = new HunterKillerChase(map, move, HunterFrame.Start(new Vector2(488, 32)) with { BridgeAge = age });
        var below = Seat(1, new Vector2(488, 122.5f));
        timings++;
        for (int i = 0; i < run.Duration; i++)
        {
            var f = run.Advance([below], false, false);
            if (f.HasBridge && (!map.Clear(f.Position, HunterNavigation.Radius, true) ||
                (f.Stage == HunterStage.Strike && !map.Clear(HunterKillerChase.Tip(f, move), HunterNavigation.Radius, true))))
                throw new Exception("Bridge restored through an attack");
        }
    }
Check(timings == 38, "38 bridge restoration timings clear every locked trajectory");
