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
    private static bool _birdDashing, _birdRebounded, _birdWallChecked, _birdWallShot;
    private static int _movementStep;
    private static bool _crumbleGone, _crumbleBlocked, _crumbleBack;
    private static ulong _oneEggAt;
    private static bool _eggsSpaced, _exitEggSpaced;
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
        void Capture(string name)
        {
            using var image = _tree.Root.GetTexture().GetImage();
            Check(image.SavePng($"user://Byrdonis-{name}.png") == Error.Ok, "room screenshot");
            if (name == "grip")
            {
                // In C the camera scrolls past the room origin. Check rendered droplets
                // in the center of the playfield, even if the particle list is nonempty.
                int cyan = 0, w = image.GetWidth(), h = image.GetHeight();
                for (int y = h * 2 / 5; y < h * 3 / 5; y++)
                for (int x = w * 2 / 5; x < w * 3 / 5; x++)
                {
                    var c = image.GetPixel(x, y);
                    if (c.B > 0.7f && c.G > 0.5f && c.R < 0.5f) cyan++;
                }
                Check(cyan >= 3, "grip particles clipped after scrolling");
            }
        }
        if (age >= 850 && !_birdShot && CommandLineHelper.HasArg("bbt-byrdonis-shots"))
        {
            _birdShot = true;
            Capture(_birdRound.ToString());
        }

        void Place(float x, float y) => Invoke(soul, "SetMovementCenter", new Vector2(x, y) * scale);
        void Stand(float x, float y) => Invoke(soul, "SetMovementFeet", new Vector2(x, y) * scale);
        int Followers() => ((System.Collections.ICollection)room.GetType().GetField("_followers", Instance)!
            .GetValue(room)!).Count;
        var players = _observed!.Players.OrderBy(p => p.NetId).ToArray();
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
            if (host && age is >= 2400 and < 2850) Place(128, 56);
            else if (age >= (host ? 3250UL : 1350UL)) Place(506, 96);
            else Stand(24, 112);
        }
        else if (_birdRound == 3)
        {
            if (age >= (host ? 3900UL : 4250UL))
            {
                Check(host ? _crumbleBack : _movementStep == 9, "missing C motion or platform observations");
                Place(474, 182);
                return;
            }
            if (host)
            {
                if (age < 900) Stand(152, 144);
                else if (age < 3200) Stand(152, 150);
                else Stand(24, 128);
                if (age is >= 350 and < 500) Check(WallSolid(61), "standing warning too short");
                if (age is >= 850 and < 2500) _crumbleGone |= !WallSolid(61);
                if (age is >= 3000 and < 3200) _crumbleBlocked = !WallSolid(61);
                if (age >= 3500 && !_crumbleBack)
                {
                    Check(_crumbleGone && _crumbleBlocked && WallSolid(61), "missing or obstructed crumble return");
                    _crumbleBack = true;
                    if (CommandLineHelper.HasArg("bbt-byrdonis-shots")) Capture("return");
                    GD.Print("BBT_SMOKE Byrdonis stepped, dropped, blocked and restored C platform");
                }
            }
            else
            {
                Check(WallSolid(61), "host removed the guest's temporary platform");
                if (age < 200 || age >= 1600) Stand(24, 128);
                else if (age is >= 550 and < 750) Stand(172, 249);
                CheckBirdMotion(age, Capture);
            }
        }
        else if (_birdRound == 4)
        {
            // The editor stores field 242 under E, but it covers the center island in D.
            if (age >= (host ? 2020UL : 1200UL)) Place(642, 160);
            else if (!host || age < 200) Stand(72, 152);
            else if (age < 400) Place(304, 64);
            else if (age < 1100)
            {
                Stand(304, 168);
                if (age > 930) Check(Followers() == 1 && players[0].Creature.MaxHp == _birdMax + 2,
                    "D island banked the egg inside field 242");
            }
            else Stand(550, 168);
        }
        else if (_birdRound == 5 && !_birdReachedGoal)
        {
            var finale = room.GetType().GetField("_finale", Instance)!.GetValue(room)!.ToString();
            if (age >= (host ? 4550UL : 5400UL))
            {
                if (!host && Followers() == 1) _exitEggSpaced = true;
                if (finale == "None") Place(800, 150);
                else
                {
                    Check(host || (_exitEggSpaced && Followers() == 0), "exit failed to drain two distinct eggs");
                    _birdReachedGoal = true;
                }
                return;
            }
            Check(finale == "None", "finale began without the local soul");
            var speed = (Vector2)ModType("DanmakuBlueSoulGameplay").GetProperty("PhysicsSpeed", Static)!.GetValue(null)!;
            if (host && age >= 2100) Check(speed.X >= 0, "guest rebound applied to host");
            if (age < 200) Stand(16, 120);
            // Pick these in opposite orders, so a map-order loop cannot pass.
            else if (age < 380) Place(host ? 410 : 430, 200);
            else if (age < 580) Place(host ? 430 : 410, 200);
            else if (age < 1300)
            {
                Stand(708, 280);
                if (age > 1120) Check(Followers() == 2 && players[host ? 0 : 1].Creature.MaxHp == _birdMax + (host ? 4 : 0),
                    "nest failed to hold both eggs in field 193");
            }
            else if (age < 2480)
            {
                if (Followers() == 1 && _oneEggAt == 0)
                {
                    var list = (System.Collections.IList)room.GetType().GetField("_followers", Instance)!.GetValue(room)!;
                    Check((int)ReadKin(list[0]!, "Id") == (host ? 243 : 241), "egg reward ignored pickup order");
                    _oneEggAt = age;
                }
                if (!host && _oneEggAt != 0 && age - _oneEggAt < 360)
                {
                    Check(Followers() == 1, "egg banked in midair");
                    Place(576, 141);
                }
                else Stand(576, 168);
                if (!_eggsSpaced && Followers() == 0)
                {
                    Check(_oneEggAt != 0 && age - _oneEggAt >= (host ? 230UL : 420UL), "eggs paid in a batch");
                    GD.Print($"BBT_SMOKE Byrdonis individual egg interval {age - _oneEggAt} ms");
                    _eggsSpaced = true;
                }
                Check(WallSolid(), "dash wall missing before impact");
                if (age >= 2300 && !_birdWallShot && CommandLineHelper.HasArg("bbt-byrdonis-shots"))
                {
                    _birdWallShot = true;
                    Capture("wall");
                }
            }
            else if (!host && age < 3210)
            {
                if (!_birdDashing)
                {
                    SetBirdDash(true);
                    _birdDashing = true;
                }
                if (!WallSolid() && speed.X < 0 && speed.Y < 0) _birdRebounded = true;
            }
            else
            {
                if (_birdDashing)
                {
                    SetBirdDash(false);
                    _birdDashing = false;
                }
                if (age >= 4100 && !_birdWallChecked)
                {
                    var progress = ModType("DanmakuCelesteSession").GetProperty("CurrentProgress", Static)!.GetValue(null)!;
                    Check(!WallSolid() && (bool)progress.GetType().GetMethod("IsWallBroken", Instance)!.Invoke(progress, [240])!,
                        "E wall collision or permanent flag out of sync");
                    Check(_eggsSpaced && (host || _birdRebounded), "missing egg spacing or guest rebound");
                    Check(players[0].Creature.MaxHp == _birdMax + 8 && players[1].Creature.MaxHp == _birdMax + 4,
                        "nest eggs were not awarded separately");
                    _birdWallChecked = true;
                    if (CommandLineHelper.HasArg("bbt-byrdonis-shots")) Capture("open");
                    GD.Print("BBT_SMOKE Byrdonis room wall=240 open eggs=2,2");
                }
                // Go directly from the airborne egg to the trigger, with no interim landing.
                if (!host && age >= 5180) Place(512, 88);
                else if (!host && age >= 4990) Place(459, 200);
                else Stand(576, 168);
            }
        }
    }

    private static bool WallSolid(int id = 240) => (bool)ModType("DanmakuParkourSolids")
        .GetMethod("TryGetDynamic", Static)!.Invoke(null, [id, default(Rect2)])!;

    private static void CheckBirdMotion(ulong age, Action<string> capture)
    {
        void CheckParticles(string kind, int minimum, string shot)
        {
            var fx = ModType("DanmakuBlueSoulMovementFx").GetProperty("Current", Static)!.GetValue(null)!;
            var particles = (Array)fx.GetType().GetField("_particles", Instance)!.GetValue(fx)!;
            int count = (int)fx.GetType().GetField("_count", Instance)!.GetValue(fx)!;
            Check(particles.Cast<object>().Take(count).Count(p => ReadKin(p, "Kind").ToString() == kind) >= minimum,
                $"missing {shot} particles");
            if (shot != "edge" && CommandLineHelper.HasArg("bbt-byrdonis-shots")) capture(shot);
        }
        switch (_movementStep)
        {
            case 0 when age >= 200: BirdKey(Key.Z, true); break;
            case 1 when age >= 310: CheckParticles("Dust", 3, "jump"); BirdKey(Key.Z, false); break;
            case 2 when age >= 750: BirdKey(Key.X, true); BirdKey(Key.Up, true); break;
            case 3 when age >= 980: CheckParticles("Sweat", 1, "climb"); break;
            case 4 when age >= 1090: BirdKey(Key.Z, true); break;
            case 5 when age >= 1180: BirdKey(Key.Z, false); break;
            case 6 when age >= 1260: BirdKey(Key.Z, true); break;
            case 7 when age >= 1400:
                var speed = (Vector2)ModType("DanmakuBlueSoulGameplay").GetProperty("PhysicsSpeed", Static)!.GetValue(null)!;
                Check(Math.Abs(speed.X) < 0.1f && speed.Y < 0f, "second grab jump turned into a neutral kick");
                CheckParticles("Sweat", 3, "grip");
                CheckParticles("Dust", 3, "edge");
                BirdKey(Key.Z, false); BirdKey(Key.Up, false); BirdKey(Key.X, false);
                break;
            case 8 when age >= 2100:
                var fx = ModType("DanmakuBlueSoulMovementFx").GetProperty("Current", Static)!.GetValue(null)!;
                Check((int)fx.GetType().GetField("_count", Instance)!.GetValue(fx)! == 0, "stale particles");
                GD.Print("BBT_SMOKE Byrdonis jump dust, two vertical grip jumps and cleanup");
                break;
            default: return;
        }
        _movementStep++;
    }

    private static void BirdKey(Key key, bool down)
    {
        using var ev = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down };
        Input.ParseInputEvent(ev);
    }

    private static void SetBirdDash(bool down)
    {
        BirdKey(Key.Right, down);
        BirdKey(Key.C, down);
    }

    private static void CheckBirdRewards(ICombatState state)
    {
        var players = state.Players.OrderBy(p => p.NetId).ToArray();
        var host = players[0].Creature;
        var guest = players[1].Creature;
        GD.Print($"BBT_SMOKE Byrdonis room final max={host.MaxHp},{guest.MaxHp} hp={host.CurrentHp},{guest.CurrentHp}");
        Check(_birdWallChecked && host.MaxHp == _birdMax + 8 && guest.MaxHp == _birdMax + 8,
            "exit overtook the final egg action");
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
        var hostBonus = _endedRound >= 5 ? 4 : 2;
        Check(host.MaxHp == _birdMax + hostBonus && guest.CurrentHp == _birdGuestHp - (_birdDrop ? 0 : 4),
            "unexpected egg or fall settlement");
        Check(host.CurrentHp == _birdHostHp + hostBonus - (_endedRound >= 3 ? 5 : 0), "unexpected host health");
    }
}
