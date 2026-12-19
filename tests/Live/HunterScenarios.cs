using System.Collections;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

public static partial class LiveCombatProbe
{
    private static int _expectedPlayers = 2;
    private static bool _hunterLethal, _hunterHostDied, _switchedPrey;
    private static int _afterDeathTicks;
    private static bool _holdingDown, _crouched;
    private static readonly HashSet<int> HuntMoves = [];
    private static readonly HashSet<(int, int)> Waypoints = [];
    private static readonly HashSet<string> HuntShots = [];
    private static readonly Dictionary<ulong, Vector2> Endpoints = [];
    private static bool _bridgeGone, _bridgeRestored, _split, _met, _shots, _stomped;
    private static int _landings, _huntRoomChecks;
    private static readonly HashSet<int> CheckedTurns = [];

    private static void PrepareHunter()
    {
        _expectedPlayers = int.Parse(CommandLineHelper.GetValue("bbt-hunter-players") ?? "2");
        _shots = CommandLineHelper.HasArg("bbt-hunter-shots");
        _hunterLethal = CommandLineHelper.HasArg("bbt-hunter-lethal");
        _oneWay = int.Parse(CommandLineHelper.GetValue("bbt-hunter-delay") ?? "0");
        _variation = int.Parse(CommandLineHelper.GetValue("bbt-hunter-jitter") ?? "0");
        var hooks = new Harmony("BBT_STR.Live.Hunter");
        HarmonyMethod Probe(string name) => new(typeof(LiveCombatProbe).GetMethod(name, Static)!);
        if (_oneWay > 0 || _variation > 0)
        {
            foreach (var peer in new[] { typeof(NetHostGameService), typeof(NetClientGameService) })
                hooks.Patch(peer.GetMethod(nameof(INetHandler.OnPacketReceived))!, prefix: Probe(nameof(HoldPacket)));
            _tree.ProcessFrame += DeliverKin;
        }
        var arena = ModType("HunterKillerArena");
        hooks.Patch(arena.GetMethod("Publish", Instance)!, prefix: Probe(nameof(HostHunterFrame)));
        hooks.Patch(arena.GetMethod("Accept", Instance)!, prefix: Probe(nameof(GuestHunterFrame)));
    }

    private static bool HunterRoomReady(bool host, ulong id)
    {
        if (host) return Directory.GetFiles(".", "hunt-*.ready").Length == _expectedPlayers - 1;
        File.WriteAllText($"hunt-{id}.ready", "ready");
        _entered = true;
        return false;
    }

    private static void HostHunterFrame(object __instance, bool commit)
    {
        var seats = (IDictionary)ReadKin(__instance, "Seats");
        RecordHunter(ReadKin(__instance, "Frame"), seats.Values.Cast<object>(), commit);
    }

    private static void GuestHunterFrame(object snapshot) => RecordHunter(ReadKin(snapshot, "Frame"),
        ((IEnumerable)ReadKin(snapshot, "Seats")).Cast<object>(), (bool)ReadKin(snapshot, "Commit"));

    private static void RecordHunter(object frame, IEnumerable<object> players, bool commit)
    {
        var tick = (int)ReadKin(frame, "Tick");
        var age = (int)ReadKin(frame, "BridgeAge");
        var seats = players.OrderBy(s => (ulong)ReadKin(s, "Player")).ToArray();
        var rooms = seats.Select(s => (byte)ReadKin(s, "Room")).Distinct().Count();
        if (ReadKin(frame, "Stage").ToString() == "Stunned") _stomped = true;
        if (_hunterLethal && _observed!.Players.Single(p => p.NetId == 1).Creature.IsDead)
        {
            _hunterHostDied = true;
            _afterDeathTicks++;
            if ((ulong)ReadKin(frame, "Target") is not (1UL or ulong.MaxValue)) _switchedPrey = true;
        }
        if (age >= 12) _bridgeGone = true;
        if (age < 0 && _bridgeGone) _bridgeRestored = true;
        if (rooms == _expectedPlayers) _split = true;
        if (_split && rooms == 1 && tick > 20) _met = true;
        if (commit)
        {
            foreach (var seat in seats)
                Endpoints[(ulong)ReadKin(seat, "Player")] = (Vector2)ReadKin(seat, "Center");
        }
        if (tick % 30 != 0 && !commit) return;
        var positions = string.Join(" ", seats.Select(s =>
            $"{ReadKin(s, "Player")}/{ReadKin(s, "Visit")}/{ReadKin(s, "Room")}/{ReadKin(s, "Local")}"));
        GD.Print($"BBT_SMOKE Hunter state {_endedRound}/{tick} commit={commit} {ReadKin(frame, "Stage")} " +
            $"{ReadKin(frame, "Position")} prey={ReadKin(frame, "Target")} bridge={age} {positions}");
    }

    // Reposition the local collider only. Movement, doors, player packets, hunter targeting,
    // bridge, camera, damage and all turn boundaries run in the installed game's normal loop.
    private static void ObserveHunter(ICombatState combat, ulong localId)
    {
        var host = ModType("DanmakuCelesteRoomHost").GetProperty("Active", Static)!.GetValue(null);
        if (host == null || ReadKin(host, "Hunt") is not { } hunt) return;
        var move = (int)hunt.GetType().GetField("_move", Instance)!.GetValue(hunt)!;
        if (move == 0) return;
        var frame = ReadKin(hunt, "Frame");
        var tick = (int)ReadKin(frame, "Tick");
        var room = (int)ReadKin(hunt, "CameraRoom");
        HuntMoves.Add(move);
        var arena = _arena.GetValue(null)!;
        if (combat.Players.Single(p => p.NetId == localId).Creature.IsDead) return;
        var soul = ReadKin(arena, "LocalSoul");
        var blue = ModType("DanmakuBlueSoulGameplay");
        var scale = (float)blue.GetProperty("WorldScale", Static)!.GetValue(null)!;
        var center = (Vector2)soul.GetType().GetMethod("GetTrailSampleCenter", Instance)!.Invoke(soul, null)! / scale;
        Check(room == Math.Clamp((int)(center.X / 320), 0, 2) + (center.Y >= 192 ? 3 : 0), "camera followed a teammate");
        _huntRoomChecks++;
        if (CheckedTurns.Add(_endedRound))
        {
            GD.Print($"BBT_SMOKE Hunter local {localId} round={_endedRound} move={move} spawn={center} " +
                $"room={room} scale={scale} resolution={_tree.Root.Size}");
            if (Endpoints.TryGetValue(localId, out var last))
            {
                Check(center.DistanceTo(last) < 0.25f, $"lost landing {last} -> {center}");
                if (_endedRound == 2 && localId == 1000)
                {
                    Check(_crouched, "the guest must end the first pursuit crouching");
                    GD.Print($"BBT_SMOKE Hunter crouch resumed {last} -> {center}");
                }
                _landings++;
            }
        }
        if (_shots && tick > 5)
        {
            var stage = (string)ReadKin(frame, "Stage").ToString()!;
            var shot = stage is "Locked" or "Strike" && room == (int)ReadKin(frame, "Room")
                ? $"{move}-{stage}" : $"room-{room}";
            if (HuntShots.Add(shot)) TakeHunterShot(localId, shot);
        }
        var seat = localId switch { 1000 => 1, 1001 => 2, 1002 => 3, _ => 0 };
        void Place(int at, float x, float feet)
        {
            if (tick < at || !Waypoints.Add((_endedRound, at))) return;
            Invoke(soul, "SetMovementFeet", new Vector2(x, feet) * scale);
            blue.GetProperty("PhysicsSpeed", Static)!.SetValue(null, Vector2.Zero);
        }
        if (_endedRound == 1)
        {
            switch (seat)
            {
                case 0:
                    Place(159, 360, 128);
                    Place(181, 288, 128);
                    Place(188, 360, 128);
                    Place(195, 288, 128);
                    Place(202, 360, 128);
                    Place(233, 476, 72);
                    break;
                case 1:
                    Place(7, 368, 128);
                    Place(64, 476, 72);
                    Place(159, 48, 128);
                    Place(181, 360, 128);
                    Place(188, 48, 128);
                    if (tick >= 212)
                    {
                        HoldDown(true);
                        var body = (Rect2)soul.GetType().GetMethod("GetMovementWorldRect", Instance)!.Invoke(soul, null)!;
                        _crouched |= body.Size.Y / scale < 7;
                    }
                    break;
                case 2: Place(7, 64, 360); break;
                case 3: Place(7, 64, 360); Place(20, 400, 360); break;
            }
        }
        if (_endedRound == 2)
        {
            if (seat == 0) Place(18, 480, 344);
            if (seat == 1) { Place(9, 64, 360); Place(30, 480, 344); }
            if (seat == 2) Place(19, 480, 344);
            if (seat == 3) Place(15, 480, 344);
            Place(100, 704, 336);
            Place(140, 712, 48);
            Place(175, 416, 72);
        }
        if (_endedRound == 3)
        {
            Place(5, 48, 128);
        }
        if (!_hunterLethal && _endedRound == 5 && seat == 1 && tick >= 15 && tick < 70)
        {
            var p = (Vector2)ReadKin(frame, "Position");
            // Start below any jump-through ledge above the hunter's back.
            if (room == (int)ReadKin(frame, "Room")) Place(15, p.X, p.Y - 11);
        }
    }

    private static void TakeHunterShot(ulong id, string shot)
    {
        using var image = _tree.Root.GetTexture().GetImage();
        var path = ProjectSettings.GlobalizePath($"user://Hunter-{id}-{shot}.png");
        Check(image != null && image.SavePng(path) == Error.Ok, "failed to capture " + path);
        GD.Print("BBT_SMOKE Hunter shot " + path);
    }

    private static void HoldDown(bool pressed)
    {
        if (_holdingDown == pressed) return;
        using var ev = new InputEventKey { Keycode = Key.Down, PhysicalKeycode = Key.Down, Pressed = pressed };
        Input.ParseInputEvent(ev);
        _holdingDown = pressed;
    }

    private static void CheckHunterTurn(ICombatState state)
    {
        HoldDown(false);
        var tender = state.Players.OrderBy(p => p.NetId).Select(p => p.Creature.GetPower<TenderPower>()?.Amount ?? 0).ToArray();
        Check(tender.All(amount => amount is >= 0 and <= 1), "goop stacked Tender");
        GD.Print($"BBT_SMOKE Hunter powers {_endedRound} {string.Join(',', tender)}");
        Check(ModType("DanmakuCelesteRoomHost").GetProperty("Active", Static)!.GetValue(null) == null,
            "hunter board leaked into a card turn");
        if (_endedRound == 2) Check(tender.Sum() == 1, "goop missed a stationary soul or crossed rooms");
    }

    private static void CheckHunter()
    {
        Check(_phases == Hunter.LastRound - 1 && HuntMoves.SetEquals([114, 115, 116]), "missing native hunter moves");
        Check(_bridgeGone && _bridgeRestored && _split && _met,
            $"split={_split} met={_met} collapse={_bridgeGone} restore={_bridgeRestored}");
        if (_hunterLethal)
        {
            Check(_hunterHostDied && _switchedPrey && _afterDeathTicks > 60,
                $"host death={_hunterHostDied} retarget={_switchedPrey} ticks={_afterDeathTicks}");
            GD.Print($"BBT_SMOKE Hunter dead host continued {_afterDeathTicks} frames and retargeted");
        }
        else
        {
            Check(_stomped, "a falling heart did not stun the shared hunter");
            Check(_landings == Hunter.LastRound - 2 && _huntRoomChecks > 100, "missing cross-turn or camera checks");
        }
        GD.Print($"BBT_SMOKE Hunter shared maze passed players={_expectedPlayers} landings={_landings} " +
            $"camera={_huntRoomChecks} delayed={DeliveryDelays.Count}");
    }
}
