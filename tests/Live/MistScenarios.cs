using System.Collections;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

public static partial class LiveCombatProbe
{
    private static readonly Encounter Mist = new("Mist", "LIVING_FOG_NORMAL", "LivingFog", 6, CheckReplicas: true);
    private static readonly HashSet<string> MistKeys = [];
    private static readonly HashSet<string> MistShots = [];
    private static readonly Dictionary<ulong, int> MistHp = [];
    private static Transform2D _mistHome;
    private static Vector4 _vent;
    private static bool _smallFill, _fullFill, _twoHoles, _joint;

    private static void ObserveMist(bool host)
    {
        if (GetBulletField() is not { } field || ReadKin(field, "IsSimulationActive") is not true) return;
        var arena = _arena.GetValue(null)!;
        var interior = (Control)ReadKin(arena, "Interior");
        var fog = interior.GetNodeOrNull<ColorRect>("LivingFogVeil");
        if (fog == null) return;
        Check(((Vector2)ReadKin(arena, "OuterSize")).IsEqualApprox(Vector2.One * 237.6f), "wrong mist box");
        Check(interior.GetChildren().Count(n => n is ColorRect { Material: ShaderMaterial }) == 1, "overlaid fog twice");
        var skin = (ShaderMaterial)fog.Material;
        Check(skin.Shader != null && skin.GetShaderParameter("light_radius").AsSingle() == 27f, "mist light radius");
        var t = skin.GetShaderParameter("time_s").AsSingle();
        var fill = skin.GetShaderParameter("fill").AsSingle();
        var center = interior.Size * .5f;
        if (_endedRound == 1)
        {
            _smallFill |= fill is > .2f and < .6f;
            _fullFill |= fill >= .99f;
        }
        else Check(fill >= .99f, "mist disappeared between turns");
        var soul = ReadKin(arena, "LocalSoul");
        var vent = skin.GetShaderParameter("vent").AsVector4();
        if (vent != Vector4.Zero) _vent = vent;
        if (_endedRound is 3 or 5)
        {
            _joint |= (int)field.GetType().GetField("_simulationLeaseCount", Instance)!.GetValue(field)! == 2;
            _twoHoles |= skin.GetShaderParameter("breach_a").AsVector4().Z > 0 &&
                         skin.GetShaderParameter("breach_b").AsVector4().Z > 0;
        }
        // Only move the local collider. Guest dodges the breath, takes the ram and dodges the blast.
        var pos = center;
        if (_endedRound == 1 && !host) pos += new Vector2(-40, 40);
        if (_endedRound is 3 or 5)
        {
            if (!host && t < 1.35f) pos.X = interior.Size.X - 18f;
            if ((!host || _endedRound == 5) && t > 1.92f)
                pos += new Vector2(-vent.W, vent.Z) * 53f;
        }
        Invoke(soul, "PlacePlayableClampCenter", pos);
        var replicas = (IDictionary)field.GetType().GetField("_networkReplicas", Instance)!.GetValue(field)!;
        foreach (DictionaryEntry pair in replicas)
        {
            var key = pair.Key;
            var id = ReadKin(ReadKin(key, "Cast"), "Pattern");
            MistKeys.Add($"{id}/{ReadKin(key, "Stream")}/{ReadKin(key, "Ordinal")}");
        }
        if (!CommandLineHelper.HasArg("bbt-mist-shots")) return;
        float[] times = _endedRound switch
        {
            1 => [.94f, 1.75f, 2.24f, 3.04f, 3.76f],
            2 => [.82f, 1.25f, 1.65f, 2.12f],
            3 => [.73f, 1.03f, 1.21f, 1.62f, 1.98f, 2.33f, 2.71f, 3.11f, 3.51f],
            5 => [2.78f, 3.32f, 3.84f],
            _ => []
        };
        foreach (var when in times)
        {
            var name = $"Mist-{_endedRound}-{(int)(when * 100):000}";
            if (t < when || !MistShots.Add(name)) continue;
            using var image = _tree.Root.GetTexture().GetImage();
            Check(image.SavePng($"user://{name}.png") == Error.Ok, "mist screenshot");
        }
    }

    private static void CheckMistTurn(ICombatState state)
    {
        var fog = state.Enemies.Single(e => e.Monster is LivingFog);
        var body = NCombatRoom.Instance!.GetCreatureNode(fog)!.Visuals.Body;
        var round = _endedRound - 1;
        Check(_phases == round, "expected one phase per turn");
        if (round == 0) _mistHome = body.Transform;
        else
        {
            Check(body.Transform.IsEqualApprox(_mistHome), "fog body not restored");
            Check(state.Players.All(p => p.Creature.HasPower<SmoggyPower>()), "missing Smoggy");
            var bombs = state.Enemies.Count(e => e.Monster is GasBomb && e.IsAlive);
            Check(bombs == (round % 2 == 0 ? 1 : 0), $"bomb count {bombs} after {round}");
            Check(_smallFill && _fullFill, "breath did not fill the arena");
            if (round is 3 or 5) Check(_joint && _twoHoles, "missing shared ram + blast");
            var ids = string.Join(",", MistKeys.Select(k => k.Split('/')[0]).Order());
            Check(ids == (round == 1 ? "95" : round % 2 == 0 ? "96,96,96,96" : "97,98"), $"unexpected volley {ids}");
            GD.Print($"BBT_SMOKE Mist volley {round} {_vent} " + string.Join(" ", MistKeys.Order()));
            if (_arena.GetValue(null) is { } arena)
                Check(((Control)ReadKin(arena, "Interior")).GetNodeOrNull("LivingFogVeil") == null, "mist survived closing");
            _joint = _twoHoles = false;
            MistKeys.Clear();
            _vent = default;
        }
        foreach (var p in state.Players)
        {
            if (round > 0)
            {
                var damage = MistHp[p.NetId] - p.Creature.CurrentHp;
                var expected = round switch { 1 => p.NetId == 1000 ? 0 : 8, 3 => 8, 5 => p.NetId == 1000 ? 8 : 0, _ => 0 };
                Check(damage == expected, $"round {round}, player {p.NetId} expected {expected}, took {damage}");
            }
            MistHp[p.NetId] = p.Creature.CurrentHp;
        }
    }
}
