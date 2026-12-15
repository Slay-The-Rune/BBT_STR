using System.Numerics;
using BBT_STR.Combat.Patterns;

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

// Verify the production timeline, including mirrored and rotated versions.
for (var seed = 0; seed < 4; seed++)
{
    var edges = 0;
    var changes = 0;
    var fast = 0;
    var folds = 0;
    var span = 0;
    var duration = 0;
    var red = false;
    int[] counts = [9, 12, 0, 10, 14, 13, 16, 13, 16, 14, 0, 15];
    for (var id = 81; id <= 92; id++)
    {
        var score = KinScore.Create(KinCast.Preview(id), (id - 81) / 4, red, id == 81, seed);
        Check(score.Id == id, $"Misrouted scene {id} to {score.Id}");
        if (score.ChooseAt >= 0) score.Lock(KinSide.Right);
        if (id == 88) score.Catch(true);
        var beats = score.Beats;
        if (id is 89 or 92)
        {
            var hand = score.GiantHand ?? throw new InvalidOperationException("Lost the returning hook");
            Check(hand.Outgoing == beats.Last(b => b.Group.Part == KinPart.Out)
                && hand.Incoming == beats.First(b => b.Group.Part == KinPart.Back)
                && hand.Incoming.Side == KinScore.Opposite(hand.Outgoing.Side),
                $"Hand points at the wrong return edge {id} seed {seed}");
            Check(hand.Grab == hand.Outgoing.At + 7 && hand.Release - hand.Grab >= 12
                && hand.Edge == hand.Incoming.At - 14 && hand.Edge - hand.Release >= 6,
                $"No readable grip or throw {id} seed {seed}");
        }
        else Check(score.GiantHand == null, $"Hand without a hook in {id}");
        if (id == 92)
            Check(score.Clap == beats[^1].At + 24 && score.End - score.Clap == 38,
                "The overhead high five lost its windup or landing");
        Check(beats.Count == counts[id - 81], $"Scene {id} has {beats.Count} contacts");
        edges += beats.Count;
        folds += beats.Count(b => b.Fold);
        duration += score.End;
        if (beats.Count > 0) span += beats[^1].At - beats[0].At;
        red = score.Slam >= 0;
        Check(red == (id is 82 or 90) && score.ReturnsShield == (id is 83 or 91), $"Colour {id}");
        for (var i = 1; i < beats.Count; i++)
        {
            if (beats[i].Side == beats[i - 1].Side) continue;
            changes++;
            if (beats[i].At - beats[i - 1].At <= 12) fast++;
        }
    }
    Check((edges, changes, fast, folds, span, duration) == (132, 96, 86, 21, 1269, 2502),
        $"Green pressure changed. {edges}, {changes}, {fast}, {folds}, {span}, {duration}");
}

foreach (var side in new[] { KinSide.Left, KinSide.Right })
foreach (var blocked in new[] { false, true })
{
    var lead = KinScore.Create(KinCast.Preview(84), 0, false, false, 0);
    lead.Lock(side);
    Check(lead.Beats[0].Side == side && lead.Beats[^1].Side == side, "Wrong cue side");
    lead.AnswerPalm(blocked);
    var highFive = blocked && side == KinSide.Left;
    Check(lead.Clap == (highFive ? 177 : -1) && lead.End == (highFive ? 212 : 177),
        "High five without a matching deflection, or missing recoil");
    var score = KinScore.Create(KinCast.Preview(88), 1, false, false, 0);
    score.Lock(side);
    score.Catch(blocked);
    var caught = side == KinSide.Right && blocked;
    Check(score.Intercepted == caught && score.Beats.Count == (caught ? 13 : 16)
        && score.End == (caught ? 211 : 230), "Wrong return path");
    Check(score.Beats[7].At - score.ChooseAt >= 18, "Too late to see A");
    var lostHook = KinScore.Create(KinCast.Preview(88), 1, false, false, 0);
    lostHook.Lock(side);
    lostHook.Catch(blocked, hookPresent: false);
    Check(!lostHook.Intercepted && lostHook.Beats.Count == 13 && lostHook.End == 188, "Ghost hook after thorns");
}

foreach (var side in Enum.GetValues<KinSide>())
{
    var reverse = KinScore.Create(KinCast.Preview(66), 2, false, false, 0);
    reverse.Lock(side);
    var first = reverse.Beats.First(b => b.Group.Part == KinPart.Back);
    Check(first.Side == KinScore.Opposite(side) && first.At - reverse.ChooseAt >= 18, "Return lock");
}

// Cover both possible incoming colours even when a peer died during the card turn.
for (var id = 81; id <= 92; id++)
for (var mask = 0; mask < 4; mask++)
foreach (var red in new[] { false, true })
foreach (var difficulty in new[] { 0, 1 })
{
    var cast = KinCast.Preview(id);
    if ((mask & 1) != 0) cast = cast with { A = KinMove.None };
    if ((mask & 2) != 0) cast = cast with { B = KinMove.None };
    var score = KinScore.Create(cast, difficulty, red, id == 81, 0);
    if (score.Id == 88) score.Catch(false);
    if (score.Id == 84) score.AnswerPalm(true);
    if (mask != 0) Check(score.Clap < 0, "A lone follower clapped");
    if (cast.A == 0) Check(score.GiantHand == null, "The hand caught a dead thrower's hook");
    var key = $"{id} mask={mask} red={red} d={difficulty}";
    Check(score.HasDamage == KinScore.Roles.Any(r => cast[r] >= KinMove.Slash), $"Empty turn {key}");
    Check(score.Slam < 0 || (cast.A == KinMove.Slash || cast.B == KinMove.Slash), $"Ghost slam {key}");
    var last = score.Start - 1;
    foreach (var beat in score.Beats)
    {
        Check(beat.At - last >= 8 && beat.At < score.End, $"Contact spacing {key}");
        last = beat.At;
    }
    foreach (var group in score.Beats.GroupBy(b => b.Group))
        Check(group.Count(b => b.Last) == 1 && group.Last().Last, $"Damage budget {key}");
    var groups = score.Beats.Select(b => b.Group)
        .Concat(score.Sweeps.Select(s => s.Group))
        .Concat(score.Shades.Select(s => new KinGroup(KinRole.Priest, s.Part))).Distinct().ToArray();
    foreach (var group in groups) Check(group.Move == cast[group.Role], $"Ghost {group} {key}");
    foreach (var role in KinScore.Roles)
    {
        var expected = cast[role] switch
        {
            KinMove.Throw when id == 82 && cast.A == KinMove.None => 1,
            KinMove.Throw => 2, KinMove.Beam => 3, KinMove.Slash or KinMove.Frail or KinMove.Weak => 1, _ => 0
        };
        Check(groups.Count(g => g.Role == role) == expected, $"Missing contact for {role} {key}");
    }
}

// A forced action can dephase the native moves. Neither throw may
// depend on a later lock when two missing turns align the followers.
var fallbackCount = 0;
foreach (var a in new[] { KinMove.None, KinMove.Dance, KinMove.Throw, KinMove.Slash })
foreach (var b in new[] { KinMove.None, KinMove.Dance, KinMove.Throw, KinMove.Slash })
foreach (var p in new[] { KinMove.None, KinMove.Frail, KinMove.Weak, KinMove.Beam, KinMove.Ritual })
foreach (var difficulty in new[] { 0, 1 })
foreach (var red in new[] { false, true })
{
    var cast = new KinCast(a, b, p);
    if (cast.Scene() != 0) continue;
    var scene = KinScore.Create(cast, difficulty, red, false, 0);
    var key = $"{cast} red={red} d={difficulty}";
    Check(scene.HasDamage == KinScore.Roles.Any(r => cast[r] >= KinMove.Slash), $"Fallback {key}");
    if (scene.Id == 66 && scene.ChooseAt >= 0)
        Check(scene.Beats.Where(x => x.Group.Part == KinPart.Back).All(x => x.At - scene.ChooseAt >= 18),
            $"Back edge announced after contact in {key}");
    foreach (var pair in scene.Beats.Zip(scene.Beats.Skip(1)))
        Check(pair.Second.At - pair.First.At >= 8, $"Overlapping fallback contacts {key}");
    Check(scene.Beats.All(x => x.Group.Move == cast[x.Group.Role] && x.At < scene.End), $"Unowned beat {key}");
    fallbackCount++;
}

// At 30 Hz the standard 16 x 16 SOUL can move 10 px per tick or 5 when focused.
// Use actual keyboard directions, including normalized diagonals. Never teleport
// onto a safe interval and never see beyond the 24-tick warning.
static Vector2 Walk(Vector2 at, Vector2 to, float speed)
{
    var dx = Math.Sign(to.X - at.X) * speed;
    var dy = Math.Sign(to.Y - at.Y) * speed;
    var best = at;
    void Try(Vector2 delta)
    {
        var p = at + delta;
        if (Vector2.DistanceSquared(p, to) < Vector2.DistanceSquared(best, to)) best = p;
    }
    Try(new Vector2(dx, 0));
    Try(new Vector2(0, dy));
    Try(new Vector2(dx, dy) / MathF.Sqrt(2));
    return best;
}

static int Follow(KinScore score, Vector2 at, float speed, int delay)
{
    var target = new Vector2();
    for (var t = 1; t <= score.Shades[^1].End; ++t)
    {
        foreach (var shade in score.Shades)
            if (t >= shade.Start - 24 + delay) target.X = shade.Center(t + 7);
        var clear = 0;
        foreach (var sweep in score.Sweeps)
        {
            // The first sweep is visible at entry. Let a previous sweep finish
            // before crossing its edge, even when a second hint is already lit.
            if (clear == 0 || t >= Math.Max(clear, sweep.Start - 24 + delay))
                target.Y = (sweep.Below ? 1 : -1) * (speed == 5 ? 24 : 28);
            clear = sweep.Start + 6;
        }

        if (t > delay) at = Walk(at, target, speed);
        foreach (var shade in score.Shades)
            if (shade.Lit(t) && !shade.Covers(t, at.X, 8)) return t;
        foreach (var sweep in score.Sweeps)
            if (sweep.Active(t) && !sweep.Safe(at.X, at.Y, 8, 8)) return t;
    }
    return -1;
}

var routes = 0;
foreach (var id in new[] { 83, 91 })
foreach (var speed in new[] { 5, 10 })
foreach (var delay in new[] { 6, 9 })
{
    var score = KinScore.Create(KinCast.Preview(id), 0, true, false, 0);
    for (var x = -184; x <= 184; x += 16)
    for (var y = -136; y <= 136; y += 16)
    {
        var failed = Follow(score, new Vector2(x, y), speed, delay);
        Check(failed == -1, $"Red {id} failed at {failed} from ({x}, {y}) at {speed} px/frame, {delay} frames delay");
        routes++;
    }
}
var knock = KinScore.Create(KinCast.Preview(82), 0, false, false, 0);
var lower = knock.Sweeps[0];
var upper = knock.Sweeps[1];
Check(knock.Slam == 161 && lower.Active(198) && lower.Active(203.9f) && !lower.Active(204)
    && lower.Safe(-56, 18, 8, 8) && !lower.Safe(-57, 18, 8, 8) && !lower.Safe(0, 17, 8, 8)
    && upper.Active(222) && upper.Active(227.9f) && !upper.Active(228)
    && upper.Safe(60, -18, 8, 8) && !upper.Safe(61, -18, 8, 8) && !upper.Safe(0, -17, 8, 8),
    "Returning boomerang boundary");

// Include the first landing. Check the position before each step so the
// first damaging frame cannot contribute an extra frame of movement.
var landings = 0;
foreach (var speed in new[] { 5, 10 })
foreach (var delay in new[] { 6, 9 })
{
    var heart = new Vector2(-120, 0);
    for (var t = knock.Slam + 12; t < upper.Start + 6; ++t)
    {
        foreach (var sweep in knock.Sweeps)
            if (sweep.Active(t))
                Check(sweep.Safe(heart.X, heart.Y, 8, 8), $"Unsafe landing at {t}, speed {speed}, delay {delay}");
        if (t < lower.Start - 24 + delay) continue;
        // Start diagonally until clear of the first lip, then finish the
        // horizontal correction. Cross upwards only once that cut is over.
        var up = t >= Math.Max(lower.Start + 6, upper.Start - 24 + delay);
        var dx = Math.Abs(heart.X + 40) > speed / 2f ? Math.Sign(-40 - heart.X) : 0;
        var dy = up ? heart.Y > -21 ? -1 : 0 : heart.Y < 21 ? 1 : 0;
        var key = new Vector2(dx, dy);
        if (key != Vector2.Zero) heart += Vector2.Normalize(key) * speed;
    }
    landings++;
}

foreach (var id in new[] { 82, 90 })
{
    var lost = KinScore.Create(KinCast.Preview(id), 1, false, false, 0);
    var impact = lost.Slam;
    Check(lost.WithdrawTail(lost.Beats.Count), $"Uncancelled slam in {id}");
    Check(lost.Slam == -1 && lost.Sweeps.Count == 0 && lost.End == impact + 15,
        $"A fallen striker still knocked the SOUL out of the shield in {id}");
}

foreach (var id in new[] { 81, 82, 84, 85, 86, 87, 88, 89, 90, 92 })
{
    var scene = KinScore.Create(KinCast.Preview(id), 1, false, id == 81, 0);
    for (var i = 1; i < scene.Beats.Count; ++i)
    {
        var interrupted = KinScore.Create(scene.Cast, 1, false, id == 81, 0);
        var gone = scene.Beats[i];
        var survivor = scene.Beats.Skip(i + 1).Any(b => b.Group.Role != gone.Group.Role)
            || id == 88 && gone.Group.Role == KinRole.A;
        Check(interrupted.WithdrawTail(i + 1) == !survivor, $"Wrong tail after {id} F{gone.At}");
        if (survivor)
            Check(interrupted.Beats.SequenceEqual(scene.Beats) && interrupted.End == scene.End,
                $"Living actor was retimed after {id} F{gone.At}");
        else
            Check(interrupted.End <= gone.At + 15 && interrupted.Beats.Count == i + 1
                && interrupted.Slam == -1 && interrupted.Sweeps.Count == 0
                && interrupted.GiantHand == null && interrupted.Clap == -1, $"Empty box after {id} F{gone.At}");
    }
}

foreach (var red in new[] { false, true })
foreach (var extra in new[] { KinMove.None, KinMove.Dance, KinMove.Slash, KinMove.Throw })
{
    var score = KinScore.Create(new KinCast(0, 0, KinMove.Ritual, extra), 1, red, false, 0);
    var third = score.ThirdFollower();
    Check(!score.HasDamage, "Dread invented a second attack");
    if (extra < KinMove.Slash)
    {
        Check(third == null, "Dread dance must stay native");
        continue;
    }
    var count = extra == KinMove.Slash ? 1 : 2;
    Check(third is { IsPrelude: true, Slam: -1, ReturnsShield: false }
        && third.Sweeps.Count == (red ? count : 0) && third.Beats.Count == (red ? 0 : count)
        && third.Beats.Select(b => b.Group).Concat(third.Sweeps.Select(s => s.Group))
            .All(g => g.Role == KinRole.C && g.Move == extra), "Dread attribution");
}

foreach (var hard in new[] { false, true })
{
    int[] expected = hard ? [10, 14, 10, 11, 12] : [6, 8, 7, 7, 9];
    for (var id = 65; id <= 69; ++id)
    {
        var single = KinScore.Create(KinCast.Preview(id), hard ? 1 : 0, false, false, 0);
        Check(single.Id == id && single.Beats.Count == expected[id - 65], $"Solo {id}");
    }
    var alone = KinScore.Create(KinCast.Preview(69), hard ? 1 : 0, true, false, 0);
    Check(alone.ReturnsShield && alone.Shades.Count == 3 && alone.Sweeps.Count == (hard ? 3 : 2)
        && alone.Sweeps.All(s => s.Group.Role == KinRole.Priest), "Last priest lost the shade");
}

Console.WriteLine($"Kin passed {routes} red routes, {landings} landings, {fallbackCount} fallback casts, mirrored cycles, solo moves, deaths, branches and Dread.");
