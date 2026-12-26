using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;

public static partial class LiveCombatProbe
{
    private static bool _byrdonis, _birdShot, _birdHidden, _birdReachedGoal, _birdWon;
    private static bool _birdDrop;
    private static int _birdRound, _birdHostHp, _birdGuestHp, _birdMax;
    private static ulong _birdStart;

    // Move only the local soul. Let the actual room detect pickups, landings, hazards and exits.
    private static void ObserveByrdonis(bool host)
    {
        if (GetBulletField() is not { } field || ReadKin(field, "IsSimulationActive") is not true
            || ModType("DanmakuCelesteRoomHost").GetProperty("Active", Static)!.GetValue(null) is not { } room)
            return;

        var now = Time.GetTicksMsec();
        var arena = _arena.GetValue(null)!;
        var soul = ReadKin(arena, "LocalSoul");
        var scale = (float)ReadKin(room, "Scale");
        if (_birdRound != _endedRound)
        {
            _birdRound = _endedRound;
            _birdStart = now;
            _birdShot = false;
            var mapRoom = room.GetType().GetField("_room", Instance)!.GetValue(room)!;
            var name = (string)ReadKin(mapRoom, "Name");
            GD.Print($"BBT_SMOKE Byrdonis room {name} round {_birdRound}");
            Check(name == "ABCDE"[_birdRound - 1].ToString(), "wrong room at arena entry");
        }

        var age = now - _birdStart;
        var banner = ((Control)ReadKin(arena, "Node")).GetNodeOrNull<Node2D>("ByrdonisRebind");
        if (age < 1100)
            Check((banner?.Visible == true) == (_birdRound == 1), "rebind banner outside room A");
        if (age >= 850 && !_birdShot && CommandLineHelper.HasArg("bbt-byrdonis-shots"))
        {
            _birdShot = true;
            using var image = _tree.Root.GetTexture().GetImage();
            Check(image.SavePng($"user://Byrdonis-{_birdRound}.png") == Error.Ok, "room screenshot");
        }

        void Place(float x, float y) => Invoke(soul, "SetMovementCenter", new Vector2(x, y) * scale);
        if (_birdRound == 1)
        {
            if (!host && _birdDrop && age >= 2300)
            {
                _tree.ProcessFrame -= DeliverKin;
                KinQueue.Clear();
                RunManager.Instance.NetService.Disconnect(NetError.Quit, now: true);
                GD.Print("BBT_SMOKE Byrdonis guest left A");
                Finish();
                return;
            }
            // Same input and position-stream lifecycle as a blocking overlay during the host's exit.
            if (!host && _birdHidden != (age is >= 1300 and < 2800))
            {
                _birdHidden = !_birdHidden;
                Invoke(arena, "SetSoulsInputEnabled", !_birdHidden);
                GD.Print($"BBT_SMOKE Byrdonis guest overlay={_birdHidden}");
            }
            if (host && age is >= 1200 and < 1450) Place(368, 184);
            else if (host && age is >= 1450 and < 2000) Invoke(soul, "SetMovementFeet", new Vector2(40, 304) * scale);
            else if (!host && age is >= 2400 and < 2600) Place(-80, 300);
            else if (age >= (host ? 2200UL : 2900UL)) Place(572, host ? 186 : 182);
        }
        else if (_birdRound == 2)
        {
            if (host && age is >= 2400 and < 2600) Place(40, 176);
            else if (age >= (host ? 2850UL : 1350UL)) Place(628, 96);
        }
        else if (_birdRound == 3 && age >= (host ? 900UL : 1250UL)) Place(484, 272);
        else if (_birdRound == 4 && age >= (host ? 1250UL : 900UL)) Place(516, 144);
        else if (_birdRound == 5 && !_birdReachedGoal)
        {
            var finale = room.GetType().GetField("_finale", Instance)!.GetValue(room)!.ToString();
            if (age < (host ? 850UL : 1650UL))
                Check(finale == "None", "finale began without the local soul");
            else if (finale == "None") Place(710, 164);
            else _birdReachedGoal = true;
        }
    }

    private static void CheckByrdonisTurn(ICombatState state)
    {
        var players = state.Players.OrderBy(p => p.NetId).ToArray();
        var host = players[0].Creature;
        var guest = players[1].Creature;
        if (_endedRound == 1)
        {
            CombatManager.Instance!.CombatWon += room => _birdWon = ReferenceEquals(room.CombatState, state);
            _birdHostHp = host.CurrentHp;
            _birdGuestHp = guest.CurrentHp;
            _birdMax = host.MaxHp;
            return;
        }

        var progress = ModType("DanmakuCelesteSession").GetProperty("CurrentProgress", Static)!.GetValue(null)!;
        var next = (string)ReadKin(ReadKin(progress, "Room"), "Name");
        GD.Print($"BBT_SMOKE Byrdonis room next={next} max={host.MaxHp},{guest.MaxHp}");
        Check(next == "ABCDE"[_endedRound - 1].ToString(), "wrong room after exits");
        if (_birdDrop)
        {
            Check(RunManager.Instance.RunLobby?.PlayerIds.Contains(players[1].NetId) == false,
                "expected the guest to leave before exiting A");
            GD.Print("BBT_SMOKE Byrdonis host reached B after disconnect");
        }
        Check(host.MaxHp == _birdMax + 2 && guest.CurrentHp == _birdGuestHp - (_birdDrop ? 0 : 4),
            "unexpected egg or fall settlement");
        Check(host.CurrentHp == _birdHostHp + 2 - (_endedRound >= 3 ? 5 : 0), "unexpected host health");
    }
}
