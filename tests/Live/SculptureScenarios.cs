using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;

public static partial class LiveCombatProbe
{
    private static object ReadSculptureField(object target, string field) =>
        target.GetType().GetField(field, Instance)!.GetValue(target)!;

    private static bool _sculpture;
    private static readonly Dictionary<ulong, int> StoneHealth = [];
    private static int[]? _route;
    private static int _cell, _verdictRound, _lastDesign = -1;
    private static bool _inTransit;
    private static bool _aimedAtSubmit, _steppedAway, _resetDwell, _waitedForPartner;
    private static bool _demoAttack, _saidScore, _sawBurst, _sawPin, _hammerOnly;
    private static readonly int[] Strikes = [0, 0, 0, 3, 2, 1];

    // Tap disjoint halves of the requested cells through the real surface.
    // The test never writes to the model, timer, score, or damage queue.
    private static void ObserveSculpture(bool host)
    {
        if (GetBulletField() is not { } field || ReadKin(field, "IsSimulationActive") is not true ||
            ReadSculptureField(field, "_attacker") is not DevotedSculptor enemy) return;
        var stage = _mod.GetType("BBT_STR.Patches.DevotedSculptorPatch")!.GetMethod("Active", Static)!.Invoke(null, [enemy])!;
        var beat = ReadSculptureField(stage, "_beat").ToString();
        if (beat == "Wait" && ReadKin(ReadSculptureField(stage, "_submission"), "Complete") is true)
            _waitedForPartner = true;
        if (beat is "Strike" or "Demo" && NCombatRoom.Instance?.GetCreatureNode(enemy.Creature) is { } actor &&
            actor.SpineAnimation.GetCurrentAnimationName() == "attack")
        {
            if (beat == "Demo") _demoAttack = true;
            else if (ReadSculptureField(stage, "_pinned") is true)
            {
                var artist = ReadSculptureField(stage, "_artist");
                Check(ReadSculptureField(artist, "_hiddenPick") is true, "second chisel in hand after pinning");
                _sawPin = true;
                using var track = actor.SpineAnimation.GetCurrentTrack();
                if (track?.GetTrackTime() is > .04f and < .23f) _hammerOnly = true;
            }
        }
        if (beat == "Speak" && ReadSculptureField(stage, "_speech") is NSpeechBubbleVfx bubble && bubble.IsInsideTree())
            _saidScore = true;
        if (beat == "Burst" && !_sawBurst)
        {
            Check(ReadSculptureField(stage, "_burst") is Texture2D sheet && sheet.GetSize() == new Vector2(2560, 2560),
                "explosion frames missing from resource pack");
            _sawBurst = true;
        }
        if (beat == "Compare" && _verdictRound != _endedRound)
        {
            _verdictRound = _endedRound;
            int score = (int)ReadSculptureField(stage, "_score"), hits = (int)ReadSculptureField(stage, "_hits");
            GD.Print($"BBT_SMOKE Sculpture verdict {_endedRound} {score} strikes={hits}");
            Check(_cell == _route!.Length && hits == Strikes[_endedRound], "shared sculpture verdict");
            bool submitted = (bool)ReadKin(ReadSculptureField(stage, "_submission"), "Complete");
            Check(submitted == (_endedRound != 3), "early submission and deadline must both reach grading");
            if (host && _endedRound == 2) Check(_waitedForPartner, "host graded before the guest finished");
            if (_endedRound == 4) Check(_resetDwell, "leaving the submit label did not reset progress");
            if (_endedRound == 2) Check(score == 1000, "combined cuts did not reproduce the model");
            return;
        }
        if (beat != "Carve") return;
        var rules = ReadSculptureField(stage, "_rules");
        if (_route == null)
        {
            foreach (var frame in new[] { "_arena", "_modelFrame" })
            {
                var node = (Control)ReadKin(ReadSculptureField(stage, frame), "Node");
                var border = node.GetNode<Control>("Border");
                Check(border.Visible && border.GetChild<ColorRect>(0).Color == new Color("00ff00"), "missing native green border");
            }
            Check(ReadSculptureField(stage, "_atlas") is Texture2D atlas && atlas.GetWidth() >= 1490, "missing soul tools");
            Check(ReadSculptureField(stage, "_caps") is List<Node2D> { Count: 2 } caps &&
                caps.All(cap => cap.GetParent() is Control && cap.IsInsideTree()), "caps did not follow both SOULs");
            int design = (int)ReadKin(stage, "Design");
            Check(_lastDesign != design, "repeated consecutive sculpture");
            _lastDesign = design;
            int tier = (int)ReadSculptureField(stage, "_tier");
            Check(tier == (_endedRound - 2) / 2 && (int)ReadKin(rules, "Seconds") == (tier == 0 ? 24 : 60), "tier and timer");
            Check((bool)ReadKin(rules, "ShowModelCursor") == (tier == 0), "model cursor beyond the easy tier");
            Check((int)ReadSculptureField(stage, "_dressed") == 2, "one student left without tools");
            var demo = (int[])ReadKin(rules, "Demo");
            int count = _endedRound switch { 2 => demo.Length, 3 => 0, 4 => demo.Length * 55 / 100, _ => demo.Length * 84 / 100 };
            _route = host ? demo[..(count / 2)] : demo[(count / 2)..count];
        }
        // Let the host seal its half before the guest contributes the rest.
        if (!host && _endedRound == 2 && (float)ReadSculptureField(stage, "_elapsed") < 10) return;
        var front = (Node2D)ReadSculptureField(stage, "_front");
        if (_cell == _route.Length)
        {
            if (_endedRound == 3) return; // Exercise the normal deadline.
            var submit = front.GetNode<Control>("SubmitSurface");
            var hold = ReadSculptureField(stage, "_submission");
            float progress = (float)ReadKin(hold, "Progress");
            if (!_aimedAtSubmit)
            {
                TapStone(submit, submit.Size / 2);
                _aimedAtSubmit = true;
            }
            else if (_endedRound == 4 && !_steppedAway && progress >= .4f)
            {
                var last = (Vector2)stage.GetType().GetMethod("CellCenter", Instance)!.Invoke(stage, [_route[^1]])!;
                var stone = front.GetNode<Control>("ChiselSurface");
                TapStone(stone, last - stone.Position);
                _steppedAway = true;
            }
            else if (_steppedAway && !_resetDwell && progress == 0 && ReadKin(hold, "Inside") is false)
            {
                _resetDwell = true;
                TapStone(submit, submit.Size / 2);
            }
            return;
        }
        var cuts = ReadSculptureField(stage, "_cuts");
        if ((bool)cuts.GetType().GetMethod("Has", Instance)!.Invoke(cuts, [_route[_cell]])!)
        {
            _inTransit = false;
            _cell++;
            return;
        }
        if (_inTransit) return;
        _inTransit = true;
        var at = (Vector2)stage.GetType().GetMethod("CellCenter", Instance)!.Invoke(stage, [_route[_cell]])!;
        var surface = front.GetNode<Control>("ChiselSurface");
        TapStone(surface, at - surface.Position);
    }

    private static void TapStone(Control surface, Vector2 position)
    {
        using var tap = new InputEventScreenTouch { Index = 1, Position = position, Pressed = true };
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
        if (round > 2)
        {
            Check(_verdictRound == round - 1 && _demoAttack && _saidScore, "missing Spine demo or score bubble");
            int strikes = Strikes[round - 1];
            Check(_sawBurst == (strikes == 0) && _sawPin == (strikes > 0) && _hammerOnly == (strikes > 1),
                "wrong explosion or pin and hammer sequence");
        }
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
        _aimedAtSubmit = _steppedAway = _resetDwell = _waitedForPartner = false;
        _demoAttack = _saidScore = _sawBurst = _sawPin = _hammerOnly = false;
    }
}
