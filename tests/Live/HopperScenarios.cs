using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

public static partial class LiveCombatProbe
{
    private static readonly Encounter[] HopperSuite = new[] { "Mixed", "Caught", "Safe" }
        .Select(name => new Encounter(name, "THIEVING_HOPPER_WEAK", "ThievingHopper", 2)).ToArray();
    private static readonly Dictionary<ulong, int> HopperHp = [];
    private static readonly HashSet<string> HopperShots = [];
    private static bool _sawFling, _sawPressure, _sawLeft, _sawRight, _sawFreeCard;
    private static int _turns;

    private static void PrepareHopper()
    {
        new Harmony("BBT_STR.Live.Hopper").Patch(ModType("Patterns.HopperCoilView").GetMethod("Update", Instance)!,
            postfix: new HarmonyMethod(typeof(LiveCombatProbe).GetMethod(nameof(DriveHopper), Static)!));
    }

    private static bool ExpectCatch(ulong id) => _index == 1 || _index == 0 && id == 1000;

    // Move only this peer's own collider. Observe the actual remote puppet, card powers and HP.
    private static void DriveHopper(object __instance, object __0)
    {
        var arena = _arena.GetValue(null)!;
        var soul = ReadKin(arena, "LocalSoul");
        var turn = (int)ReadKin(__0, "Index");
        var time = (float)ReadKin(__0, "Time");
        var pressure = (float)ReadKin(__0, "Pressure");
        var release = (float)ReadKin(__0, "Release");
        var skin = (ShaderMaterial)__instance.GetType().GetField("_skin", Instance)!.GetValue(__instance)!;
        var left = skin.GetShaderParameter("extend_left").AsBool();
        var right = skin.GetShaderParameter("extend_right").AsBool();
        _sawLeft |= left && !right;
        var card = __instance.GetType().GetField("_catcher", Instance)!.GetValue(__instance);
        var reach = card == null ? 0f : (float)ReadKin(card, "Reach");
        _sawFreeCard |= card != null && !left && !right && reach == 0;
        _sawRight |= !left && right && reach > .95f && _sawFreeCard;
        var id = LocalContext.NetId!.Value;
        _turns = Math.Max(_turns, turn + 1);
        var target = (Vector2)ReadKin(__0, "GapCenter");
        var victim = ExpectCatch(id);
        if (victim)
        {
            var plan = ReadKin(__0, "Current");
            target.X = ((float)ReadKin(plan, "Start") + (float)ReadKin(plan, "End")) / 2;
        }
        if (time < 7.55f && release == 0 && (bool)ReadKin(soul, "ParticipatesInDanmaku"))
            Invoke(soul, "PlacePlayableClampCenter", target);

        if (_index == 0)
        {
            var guest = arena.GetType().GetMethod("TryGetSoulForNetId", Instance)!.Invoke(arena, [1000UL])!;
            var guestPos = (Vector2)guest.GetType().GetMethod("GetPlayableClampCenter", Instance)!.Invoke(guest, null)!;
            _sawFling |= !(bool)ReadKin(guest, "ParticipatesInDanmaku") && guestPos.X < 0;
        }
        var heart = (Rect2)soul.GetType().GetMethod("GetPlayableClampWorldRect", Instance)!.Invoke(soul, null)!;
        _sawPressure |= pressure > .8f && heart.Size.Y < 17;
        if (_index != 0 || !CommandLineHelper.HasArg("bbt-hopper-shots")) return;
        var shot = reach >= 1 ? "catch" : right ? "reach" : card != null && release >= 1 ? "free" :
            release is > .35f and < .8f ? "eject" : pressure > .88f ? "press" :
            time >= 7.55f ? "gap" : time > 6.28f ? "turn11" : time > 4.36f ? "turn8" :
            time > 2.66f ? "turn5" : time > 1.55f ? "turn3" :
            time > .77f ? "turn2" : time > .59f ? "fling" : time > .405f ? "wave" : time > .16f ? "warn" : null;
        if (shot == null || !HopperShots.Add(shot)) return;
        using var image = _tree.Root.GetTexture().GetImage();
        Check(image != null && image.SavePng($"user://Hopper-{id}-{shot}.png") == Error.Ok, "hopper screenshot");
    }

    private static void CheckHopperTurn(ICombatState state)
    {
        if (_endedRound == 1)
        {
            _turns = 0;
            _sawFling = _sawPressure = false;
            _sawLeft = _sawRight = _sawFreeCard = false;
            foreach (var p in state.Players) HopperHp[p.NetId] = p.Creature.CurrentHp;
            return;
        }
        var hopper = state.Enemies.Single();
        var cards = hopper.Powers.OfType<SwipePower>().Select(p => p.StolenCard!).ToArray();
        foreach (var p in state.Players)
        {
            var damage = HopperHp[p.NetId] - p.Creature.CurrentHp;
            Check(damage == (ExpectCatch(p.NetId) ? 17 : 0), $"Hopper {_index} damage {damage} for {p.NetId}");
            Check(cards.Count(c => c.Owner == p) == 1, $"Hopper {_index} missing or duplicate card for {p.NetId}");
        }
        Check(_index != 0 || _sawFling, "missed guest return");
        Check(ExpectCatch(LocalContext.NetId!.Value) || _sawPressure, "safe soul was not flattened");
        Check(_turns == (_index == 1 ? 1 : 12), $"Hopper {_index} saw {_turns} turns");
        var node = NCombatRoom.Instance!.GetCreatureNode(hopper)!;
        Check(_sawLeft && (_index == 1 ? !_sawRight : _sawRight), "missing wrap, free flight or delayed catch");
        Check(node.Visuals.SpineBody?.GetNormalMaterial() is ShaderMaterial skin
            && !skin.GetShaderParameter("extend_left").AsBool() && !skin.GetShaderParameter("extend_right").AsBool(),
            "native antennae did not return to idle");
        GD.Print($"BBT_SMOKE Hopper result {_index} turns={_turns} cards=" +
            string.Join(",", cards.OrderBy(c => c.Owner.NetId).Select(c => $"{c.Owner.NetId}/{c.Id}")));
    }
}
