using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;

public static partial class LiveCombatProbe
{
    private static bool _sculpture;
    private static readonly Dictionary<ulong, int> StoneHealth = [];
    private static int[]? _route;
    private static int _cell, _verdictRound, _lastDesign = -1;
    private static bool _inTransit;
    private static readonly int[] Strikes = [0, 0, 0, 3, 2, 1];

    // Tap disjoint halves of the requested cells through the real surface.
    // The test never writes to the model, timer, score, or damage queue.
    private static void ObserveSculpture(bool host)
    {
        if (GetBulletField() is not { } field || ReadKin(field, "IsSimulationActive") is not true ||
            ReadFireField(field, "_attacker") is not DevotedSculptor enemy) return;
        var stage = _mod.GetType("BBT_STR.Patches.DevotedSculptorPatch")!.GetMethod("Active", Static)!.Invoke(null, [enemy])!;
        var beat = ReadFireField(stage, "_beat").ToString();
        if (beat == "Compare" && _verdictRound != _endedRound)
        {
            _verdictRound = _endedRound;
            int score = (int)ReadFireField(stage, "_score"), hits = (int)ReadFireField(stage, "_hits");
            GD.Print($"BBT_SMOKE Sculpture verdict {_endedRound} {score} strikes={hits}");
            Check(_cell == _route!.Length && hits == Strikes[_endedRound], "shared sculpture verdict");
            if (_endedRound == 2) Check(score == 1000, "combined cuts did not reproduce the model");
            return;
        }
        if (beat != "Carve") return;
        var rules = ReadFireField(stage, "_rules");
        if (_route == null)
        {
            int design = (int)ReadKin(stage, "Design");
            Check(_lastDesign != design, "repeated consecutive sculpture");
            _lastDesign = design;
            int tier = (int)ReadFireField(stage, "_tier");
            Check(tier == (_endedRound - 2) / 2 && (int)ReadKin(rules, "Seconds") == (tier == 0 ? 21 : 36), "tier and timer");
            Check((int)ReadFireField(stage, "_dressed") == 2, "one student left without tools");
            var demo = (int[])ReadKin(rules, "Demo");
            int count = _endedRound switch { 2 => demo.Length, 3 => 0, 4 => demo.Length / 3, _ => demo.Length * 3 / 5 };
            _route = host ? demo[..(count / 2)] : demo[(count / 2)..count];
        }
        if (_cell == _route.Length) return;
        var cuts = ReadFireField(stage, "_cuts");
        if ((bool)cuts.GetType().GetMethod("Has", Instance)!.Invoke(cuts, [_route[_cell]])!)
        {
            _inTransit = false;
            _cell++;
            return;
        }
        if (_inTransit) return;
        _inTransit = true;
        var at = (Vector2)stage.GetType().GetMethod("CellCenter", Instance)!.Invoke(stage, [_route[_cell]])!;
        var surface = ((Node2D)ReadFireField(stage, "_front")).GetNode<Control>("ChiselSurface");
        using var tap = new InputEventScreenTouch { Index = 1, Position = at - surface.Position, Pressed = true };
        surface.EmitSignal(Control.SignalName.GuiInput, tap);
        tap.Pressed = false;
        surface.EmitSignal(Control.SignalName.GuiInput, tap);
    }

    private static void CheckSculptureTurn(ICombatState state)
    {
        int round = _endedRound;
        Check(ModType("DanmakuArenaHost").GetProperty("IsVisible", Static)!.GetValue(null) is false, "frame survived the verdict");
        var enemy = state.Enemies.Single();
        Check(_phases == Math.Max(0, round - 2), "incantation or Savage opened the wrong number of frames");
        Check(enemy.Monster!.NextMove.Id == (round == 1 ? "FORBIDDEN_INCANTATION_MOVE" : "SAVAGE_MOVE"), "vanilla intent");
        if (round > 1)
        {
            Check(enemy.GetPowerAmount<RitualPower>() == 9, "missing ritual");
            Check(enemy.GetPowerAmount<StrengthPower>() == (round - 2) * 9, "wrong ritual timing");
        }
        if (round > 2) Check(_verdictRound == round - 1, "no verdict");
        foreach (var player in state.Players)
        {
            int hp = player.Creature.CurrentHp;
            if (round > 1)
                Check(StoneHealth[player.NetId] - hp == Strikes[round - 1] * (12 + 9 * (round - 3)), "wrong chisel damage");
            StoneHealth[player.NetId] = hp;
        }
        _route = null;
        _cell = 0;
        _inTransit = false;
    }
}
