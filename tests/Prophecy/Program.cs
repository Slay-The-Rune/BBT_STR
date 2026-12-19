using static BBT_STR.Events.ProphecyRules;

int checks = 0;
void Check(bool ok, string context)
{
    if (!ok)
        throw new InvalidOperationException(context);
    checks++;
}

Check(MeetsHealthThreshold(30, 90) && !MeetsHealthThreshold(29, 90), "Exactly one third qualifies");
Check(MeetsHealthThreshold(27, 80) && !MeetsHealthThreshold(26, 80), "Round a fractional threshold up");
Check(MeetsHealthThreshold(27, 79) && !MeetsHealthThreshold(26, 79), "One HP past a multiple of three");
Check(MeetsHealthThreshold(int.MaxValue, int.MaxValue), "Large HP values do not overflow");
Check(!MeetsHealthThreshold(0, 90) && !MeetsHealthThreshold(0, 0), "Zero HP cannot qualify");

Check(Cost == 10 && MinimumMaxHp == 11, "Heeding the prophecy must leave at least one Max HP");
Check(!MeetsHealthThreshold(1, 1) && !MeetsHealthThreshold(10, 10), "Full HP cannot bypass the Max HP gate");
Check(!MeetsHealthThreshold(11, 10), "Temporary excess HP cannot substitute for Max HP");
Check(!MeetsHealthThreshold(3, 11) && MeetsHealthThreshold(4, 11), "Both gates apply at the minimum Max HP");
Check(MeetsHealthThreshold(11, 11), "A full 11 HP qualifies");
Check(!CanShatter(10, true) && !CanShatter(50, false) && CanShatter(11, true), "Payable HP and legal target");

string[] rooms = ["A", "B", "C", "D"];
Check(Peek(rooms, 3).SequenceEqual(["D", "A", "B"]), "Wrap at the end of this act");
Check(Peek(rooms, int.MaxValue).SequenceEqual(["D", "A", "B"]), "Visited count does not overflow");
Check(Peek(new[] { "X" }, 2).SequenceEqual(["X", "X", "X"]), "One eligible encounter");
Check(Peek<int>([], 0).Length == 0 && Peek(rooms, -1).Length == 0, "No valid queue");
Check(rooms.SequenceEqual(["A", "B", "C", "D"]), "Room list untouched");

static Card<char> Make(char c) => new(c, c is 'I' or 'J' or 'K', c is 'K' or 'B', c == 'E' ? 3 : 0);
static string Trace(IEnumerable<Draw<char>> draws) =>
    new(draws.Select(d => d.Extra ? char.ToLowerInvariant(d.Value) : d.Value).ToArray());
static string Draws(string deck, int n, int occupied = 0, bool fiddle = false) =>
    Trace(Opening(deck.Select(Make).ToList(), n, 10, occupied, fiddle));

Check(Draws("AIKJBC", 1) == "JI", "More innates than base draws");
Check(Draws("AIKJBC", 7) == "JIACKB", "Innate reversal and bottom enchantment priority");
Check(Draws("AABCAA", 4) == "AACA", "Duplicate draws stay in order");
Check(Draws("EAACDFG", 3) == "EaacDF", "Egg draws then exhausts");
Check(Draws("EEACDFGHL", 2) == "EeacdfgH", "Nested draws resolve before the outer draw continues");
Check(Draws("EACDF", 3, 8) == "EaC", "Egg occupies a slot until its trigger resolves");
Check(Draws("EEACDF", 3, 7) == "EeacD", "Nested eggs release both slots");
Check(Draws("EAACDF", 3, 0, true) == "EAA", "Fiddle prevents triggered draws");
Check(Draws("EACDF", 3, 9, true) == "EA", "Fiddle still allows Egg to exhaust");
Check(Draws("ACDFGHLMNOP", 12, 1) == "ACDFGHLMN", "Generated ACT counts toward hand capacity");
Check(Draws("ACD", 5, 10) == "" && Draws("", 5) == "", "Full hand and empty pile");
var cards = "ACIJKB".Select(Make).ToArray();
var copy = cards.ToArray();
Check(Trace(Opening(cards, 4, 10)) == Trace(Opening(cards, 4, 10)) && cards.SequenceEqual(copy), "Review is read-only");
Console.WriteLine($"Prophecy: {checks} checks passed");
