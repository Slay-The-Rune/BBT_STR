using System.Collections;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;

public static partial class LiveCombatProbe
{
    private static bool _cyan, _cyanSolo, _cyanSampled, _thawSampled, _cyanStarted, _cyanDrop, _cyanPreview;
    private static int _cyanPeak;
    private static float _cyanTp;
    private static string _gear = "";
    private static Key[] _cyanHeld = [];
    private static object? Cyan(string property, string model = "DanmakuCyanSoulGameplay") =>
        ModType(model).GetProperty(property, Static)!.GetValue(null);
    private static object? Cuts => Cyan("Cuts");
    private static int CueCount(object cuts) =>
        ((IList)cuts.GetType().GetField("_voices", Instance)!.GetValue(cuts)!).Count;
    private static float TimeLeft => (float)Cyan("SecondsLeft", "DanmakuTimeStopController")!;
    private static bool Frozen => (bool)Cyan("IsActive", "DanmakuTimeStopController")!;
    private static int Chain => ((Array)ReadKin(Cyan("Blade")!, "Preview")).Length;
    private static int Knives => (int)ReadKin(Cuts!, "Knives");
    private static float LocalTp => (float)Cyan("Internal", "DanmakuTensionPoints")!;
    private static float PearlTime => GetBulletField() is { } field && ReadKin(field, "PracticeTargets") is { } stage
        ? (float)ReadKin(stage, "Frame") : -1;
    private static Vector2 SoulPoint()
    {
        var soul = ReadKin(_arena.GetValue(null)!, "LocalSoul");
        return ((Rect2)soul.GetType().GetMethod("GetHitbox", Instance)!.Invoke(soul, null)!).GetCenter();
    }

    private static void CyanKeys(params Key[] next)
    {
        foreach (var key in _cyanHeld.Union(next))
        {
            if (next.Contains(key) == _cyanHeld.Contains(key)) continue;
            using var input = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = next.Contains(key) };
            Input.ParseInputEvent(input);
        }
        _cyanHeld = next;
    }

    private static string Inventory(RunState run) => JsonSerializer.Serialize(DataOf(Equipment, run)) + "/" +
        string.Join(",", run.Players.OrderBy(p => p.NetId).Select(p =>
            p.NetId + "=" + p.Relics.Count(r => r.GetType().Name == "ToyKnife")));

    private static void CyanShot(string name)
    {
        if (!CommandLineHelper.HasArg("bbt-cyan-shots")) return;
        using var image = _tree.Root.GetTexture().GetImage();
        Check(image.SavePng("user://Cyan-" + name + ".png") == Error.Ok, "cyan screenshot");
    }

    private static async Task PrepareCyan(RunState run)
    {
        await RelicCmd.Obtain(Model<RelicModel>("ToyKnife").ToMutable(), run.Players.Single(p => p.NetId == 1));
        _gear = Inventory(run);
        Check(_gear.EndsWith("/1=1,1000=0"), "only host should hold the toy knife");
        GD.Print("BBT_SMOKE Cyan collection " + _gear);
    }

    private static void CheckCyanTurn(RunState run)
    {
        CyanKeys();
        Check(!Frozen && !_tree.Paused && Cuts == null && Chain == 0 && (int)Cyan("Charges")! == 1,
            "time stop leaked into card play");
        Check(Inventory(run) == _gear, "cyan changed collection");
        if (_endedRound is 2 or 3 or 5) Check(_cyanSampled && _thawSampled, "missing freeze or post-thaw impacts");
        if (_endedRound == 4) Check(_phases == 2, "rest turn opened an arena");
        _cyanSampled = _thawSampled = _cyanStarted = _cyanPreview = false;
        _cyanPeak = 0;
    }

    private static void ObserveCyan(bool host)
    {
        if (PearlTime < 0) return;
        Check(Cyan("IsActive") is true, "Cyan dummy failed to select cyan");
        if (!_cyanStarted)
        {
            if (_endedRound == 4 && !Frozen)
            {
                // Reach the inner ring from its safe centre. The guest sends the
                // longest possible route through the real reliable transport.
                var pos = SoulPoint();
                if (pos.Y > 136) CyanKeys(Key.Up);
                else if (pos.X < 167) CyanKeys(Key.Right);
                else if (!host && PearlTime >= 46) CyanKeys(Key.Z);
                else CyanKeys();
            }
            else if (_endedRound != 4 && PearlTime >= 48 && (_endedRound == 1 || !host)) CyanKeys(Key.Z);
            if (!Frozen) return;
            _cyanStarted = true;
            _cyanTp = LocalTp;
            Check(Knives == 2 && Chain == 0 && (int)Cyan("Charges")! == 0, "initial stop state");
        }
        if (!Frozen)
        {
            if (!_thawSampled && Cuts is { } resolved && (int)ReadKin(resolved,"Reserved") == 0)
            {
                var hits = (int)ReadKin(resolved,"Broken");
                Check(!_tree.Paused && hits == (_endedRound == 4 ? 20 : _endedRound == 1 ? 4 : 6),
                    "post-thaw routes did not settle");
                _thawSampled = true;
                GD.Print($"BBT_SMOKE Cyan thawed {_endedRound} broken={hits}");
                CyanShot("impact-" + _endedRound);
            }
            return;
        }
        if (_cyanSampled) return;
        Check(LocalTp == _cyanTp, "a frozen projectile or its shards granted TP");
        var left = TimeLeft;
        if (left <= 0) return;
        _cyanPeak = Math.Max(_cyanPeak, Chain);
        if (!_cyanPreview && left < 2.45f && Chain > 0)
        {
            _cyanPreview = true;
            CyanShot("preview-" + _endedRound);
        }

        if (_cyanDrop && !host && Chain == 4)
        {
            RunManager.Instance.NetService.Disconnect(NetError.Quit, now: true);
            CyanKeys();
            Check(!Frozen && !_tree.Paused && Chain == 0 && Cuts == null, "dropped client still frozen");
            GD.Print("BBT_SMOKE Cyan guest released mid-aim");
            Finish();
            return;
        }

        if (left > 2.70f) CyanKeys();
        else if (_endedRound == 4)
        {
            // Under jitter the ring can rotate into the next sector before the
            // stop is acknowledged. Use the player's preview to pick the shot.
            if (host || left <= 1.76f) CyanKeys();
            else if (Chain == 20) CyanKeys(Key.Z);
            else
            {
                var sector = (int)((2.70f - left) / 0.11f) % 8;
                CyanKeys(sector switch
                {
                    0 => [Key.Z,Key.Up], 1 => [Key.Z,Key.Right], 2 => [Key.Z,Key.Down],
                    3 => [Key.Z,Key.Left], 4 => [Key.Z,Key.Up,Key.Left],
                    5 => [Key.Z,Key.Up,Key.Right], 6 => [Key.Z,Key.Down,Key.Right],
                    _ => [Key.Z,Key.Down,Key.Left],
                });
            }
        }
        else if (_endedRound == 1)
        {
            // Both clients lock the same four, then release on the same beat.
            if (left > 2.00f) CyanKeys(Key.Z, Key.Up);
            else CyanKeys();
        }
        else
        {
            // Guest takes the four on the right while the host is holding the eight.
            // Releasing the stale host preview must not spend a knife.
            if (left > 2.1f || (host && left > 1.64f)) CyanKeys(Key.Z, host ? Key.Up : Key.Right);
            else if (left > 1.51f) CyanKeys();
            else if (left > 0.90f)
            {
                Check(Knives == (host ? 2 : 1), "stale path was charged or guest cut was lost");
                var point = SoulPoint();
                if (host && point.Y > 151) CyanKeys(Key.Up);
                else if (!host && point.X > 80) CyanKeys(Key.Left);
                else CyanKeys();
            }
            else if (left > 0.65f) CyanKeys(Key.Z, host ? Key.Down : Key.Left);
            else CyanKeys();
        }
        if (left > 0.16f) return;
        _cyanSampled = true;
        var cuts = Cuts!;
        int Left(ulong id) => (int)cuts.GetType().GetMethod("Remaining", Instance)!.Invoke(cuts,[id])!;
        var replicas = (IDictionary)GetBulletField()!.GetType().GetField("_networkReplicas", Instance)!.GetValue(GetBulletField())!;
        var ordinals = replicas.Keys.Cast<object>().Where(k => ReadKin(replicas[k]!,"CyanReserved") is false)
            .Select(k => (uint)ReadKin(k,"Ordinal")).Order().ToArray();
        Check(replicas.Count == (_endedRound == 4 ? 21 : _endedRound == 1 ? 4 : 13)
            && (int)ReadKin(cuts,"Reserved") == replicas.Count - ordinals.Length && (int)ReadKin(cuts,"Broken") == 0,
            "frozen route lost a projectile before impact");
        GD.Print($"BBT_SMOKE Cyan frozen {_endedRound} host={Left(1)} guest={Left(1000)} alive={string.Join(",",ordinals)}");
        var expected = _endedRound == 4 ? (host ? 0 : 20) : (_endedRound == 1 || !host ? 4 : 8);
        Check(_cyanPeak == expected, "missing predicted route " + _cyanPeak);
        if (_endedRound == 4)
            Check(Left(1) == 2 && Left(1000) == 1 && ordinals.Length == 1, "20-hit guest cut did not settle");
        else if (_endedRound == 1)
            Check(Left(1) + Left(1000) == 3 && ordinals.Length == 0, "competing starters charged twice");
        else
            Check(Left(1) == 1 && Left(1000) == 0 && ordinals.SequenceEqual<uint>([2,3,4,5,6,7,12]),
                "independent routes failed to converge");
        Check((int)ReadKin(cuts,"Pending") == 0, "unresolved blade");
        var view = ReadKin(cuts,"View");
        Check(((IList)view.GetType().GetField("_cuts",Instance)!.GetValue(view)!).Count == 4 - Left(1) - Left(1000),
            "a peer missed a confirmed strike or animated a refused one");
        Check(CueCount(cuts) == 4 - Left(1) - Left(1000) + 1, "wrong cut or intake count before thaw");
        if (_cyanDrop)
        {
            Check(host && RunManager.Instance.RunLobby?.PlayerIds.Contains(1000UL) == false, "missing disconnect");
            GD.Print("BBT_SMOKE Cyan host cleared wave after disconnect");
        }
        CyanShot("result-" + _endedRound);
    }

    private static async Task CyanFrames(int count)
    {
        for (var i = 0; i < count; i++) await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
    }

    private static void TouchCyan(bool down)
    {
        var layout = ReadKin(TouchPad!, "Layout");
        var buttons = (IList)ReadKin(ReadKin(layout, "Scheme"), "Buttons");
        var center = (Vector2)layout.GetType().GetMethod("Center", Instance)!.Invoke(layout, [buttons[0]])!;
        using var ev = new InputEventScreenTouch { Index = 2, Position = center, Pressed = down };
        _tree.Root.PushInput(ev, true);
    }

    private static async Task CheckSoloCyan()
    {
        var game = NGame.Instance!;
        var manager = RunManager.Instance;
        var saves = SaveManager.Instance;
        Check(!saves.HasRunSave && !manager.IsInProgress, "not an isolated test");
        saves.MarkFtueAsComplete("combat_rules_ftue");
        saves.MarkFtueAsComplete("shuffle_ftue");
        var player = Player.CreateForNewRun<Ironclad>(UnlockState.all, NetSingleplayerGameService.defaultNetId);
        var acts = ModelDb.ActsByIndex.Select(a => a.First(x => x.IsDefault)).ToArray();
        acts[0] = ModelDb.Act<MegaCrit.Sts2.Core.Models.Acts.Underdocks>();
        game.ReactionContainer.InitializeNetworking(new NetSingleplayerGameService());
        var run = await game.StartNewSingleplayerRun(player, true, acts, [], "AQUALAB", GameMode.Standard, false);
        var combat = CombatManager.Instance!;
        await CheckVanillaSeapunk(player);
        CheckCyanFilters();
        var gear = DataOf(Equipment,run);
        var settings = Poll("GetSettings");
        var mode = settings.GetType().GetProperty("TouchControls")!;
        foreach (var variant in new[] { "unassigned", "skipped", "owned" })
        {
            var touch = variant == "owned";
            var key = variant == "unassigned" ? Key.Z : Key.J;
            mode.SetValue(settings, Enum.Parse(mode.PropertyType, touch ? "On" : "Off"));
            settings.GetType().GetProperty("TimeStop")!.SetValue(settings, new List<string> { key.ToString() });
            ModType("DanmakuInput").GetMethod("UseSettings", Static)!.Invoke(null, [settings]);
            gear.GetType().GetProperty("EliteKind")!.SetValue(gear, variant == "unassigned" ? "Green" : "Cyan");
            gear.GetType().GetProperty("RestKind")!.SetValue(gear, "Blue");
            gear.GetType().GetProperty("ChestKind")!.SetValue(gear, "Orange");
            if (touch) await RelicCmd.Obtain(Model<RelicModel>("ToyKnife").ToMutable(), player);
            var prior = Inventory(run);
            NMapScreen.Instance?.Close(false);
            var enemy = Model<EncounterModel>("TestDanmakuEncounter").ToMutable();
            enemy.DebugSetRng(20261222);
            await manager.EnterRoomDebug(RoomType.Monster, model: enemy);
            await Until(() => combat.IsInProgress && !combat.PlayerActionsDisabled && player.PlayerCombatState != null, "no first turn");
            var round = player.PlayerCombatState!.TurnNumber;
            manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
            await Until(() => PearlTime >= 45, "missing four-target lesson");
            Check(Cyan("IsActive") is true && !Frozen && (int)Cyan("Charges")! == 1, "cyan trial missing");
            var lesson = (Control)ReadKin(GetBulletField()!, "Node");
            var tap = lesson.GetNode<Node2D>("CyanLesson/ZTapPrompt");
            var legend = tap.GetNode<Node2D>("Keycap/Legend");
            Check(tap.IsVisibleInTree() && tap.GetNode<Node2D>("ZArrow").IsVisibleInTree()
                && !tap.GetChildren().OfType<ColorRect>().Any(r => r.Visible), "expected tap cue without charge ring");
            await Until(() => legend.Position.Y > -10, "time-stop tutorial key did not depress");
            CyanShot(variant + "-press");
            await Until(() => legend.Position.Y < -14, "time-stop tutorial key did not rebound");
            Check(PearlTime < 95 && !Frozen && (int)Cyan("Charges")! == 1, "tutorial fired a real action");
            CyanShot(variant + "-start");
            void Button(bool down)
            {
                if (touch) TouchCyan(down);
                else if (down) CyanKeys(key);
                else CyanKeys();
            }
            Button(true);
            await Until(() => TimeLeft > 0, "time stop did not open");
            Check(!tap.IsVisibleInTree(), "time-stop tap cue overlapped the aiming tutorial");
            GD.Print($"BBT_SMOKE Cyan tap, rebound and dismissal passed {variant} key={key} touch={touch}");
            Check(TimeLeft is > 3.9f and <= 4.0f, "expected four seconds of control after the reveal");
            var when = PearlTime;
            var tp = LocalTp;
            Button(false);
            await CyanFrames(5);
            Check(Knives == 2 && Chain == 0, "activation release spent a knife");
            if (!touch)
            {
                CyanKeys(Key.X);
                await CyanFrames(3);
                CyanKeys(Key.X, key);
                await CyanFrames(4);
                Check(Chain == 4, "slow walk cancelled the lock");
                CyanKeys(key);
                await CyanFrames(3);
                CyanKeys(Key.X, key);
                await CyanFrames(3);
                CyanKeys();
                await CyanFrames(3);
                Check(Knives == 2 && Chain == 0, "cancel failed");
            }
            Button(true);
            await CyanFrames(5);
            Check(Chain == 4 && Knives == 2, "expected four-hit preview for " + variant);
            var audioOwner = Cuts!;
            Check(CueCount(audioOwner) == 0, "preview or cancellation played a slash");
            CyanShot(variant + "-aim");
            Button(false);
            await CyanFrames(6);
            Check(Knives == 1 && Chain == 0 && PearlTime == when && LocalTp == tp
                && ReadKin(GetBulletField()!, "HasActiveBullets") is true
                && (int)ReadKin(Cuts!,"Reserved") == 4 && (int)ReadKin(Cuts!,"Broken") == 0,
                "cut did not reserve four intact pearls");
            Button(true);
            await CyanFrames(4);
            Button(false);
            await CyanFrames(4);
            Check(Knives == 1 && Chain == 0, "empty tap lost a knife");
            Check(CueCount(audioOwner) == 1, "missing slash or empty tap sounded");
            CyanShot(variant + "-parked");
            var field = GetBulletField()!;
            var pending = ((IList)field.GetType().GetField("_entries",Instance)!.GetValue(field)!)
                .Cast<System.Runtime.CompilerServices.ITuple>()
                .Select(p => (Bullet: p[0]!, Sprite: (Control)p[1]!, Home: ((Control)p[1]!).Position)).ToArray();
            await Until(() => !Frozen, "time stop did not release");
            Check(CueCount(audioOwner) == 3, "missing intake or release");
            Check(!_tree.Paused && (int)ReadKin(Cuts!,"Reserved") == 4 && (int)ReadKin(Cuts!,"Broken") == 0,
                "no flight time after thaw");
            await Until(() => PearlTime > when + 1, "pearl clock did not restart");
            Check(pending.Length == 4 && (int)ReadKin(Cuts!,"Broken") == 0 && pending.All(p =>
                p.Sprite.Position.DistanceTo(p.Home) > 0.01f &&
                p.Sprite.Position.IsEqualApprox((Vector2)ReadKin(p.Bullet,"Position"))),
                "starter or pending pearl pinned before collision");
            GD.Print($"BBT_SMOKE Cyan thaw moving {pending.Length} before first impact");
            await Until(() => (int)ReadKin(Cuts!,"Broken") > 0, "missing first collision");
            var freeze = Cuts!.GetType().GetField("_hitstop",Instance)!.GetValue(Cuts)!;
            Check(ReadKin(freeze,"Active") is true && !_tree.Paused && !Frozen, "impact did not hold the arena");
            await Until(() => (int)ReadKin(Cuts!,"Broken") == 4, "rebound did not propagate");
            Check((int)ReadKin(Cuts!,"Reserved") == 0 && ReadKin(GetBulletField()!, "HasActiveBullets") is false,
                "impact left reserved projectiles behind");
            CyanShot(variant + "-impact");
            await Until(() => ReadKin(freeze,"Active") is false, "impact did not release");
            await Until(() => CueCount(audioOwner) == 6, "missing hit, finish or four-chain accent");
            Check(!_tree.Paused && !Frozen, "hitstop restarted time stop");
            await Until(() => !Frozen && !combat.PlayerActionsDisabled && player.PlayerCombatState!.TurnNumber > round,
                "could not leave four-target lesson");
            Check(Inventory(run) == prior && !_tree.Paused && Cuts == null, "equipment changed or freeze leaked");
            Check(CueCount(audioOwner) == 0, "cyan voices leaked into card play");
            GD.Print($"BBT_SMOKE Cyan solo {variant} 4/4 touch={touch} kit={prior}");
            if (variant == "skipped") await CheckCyanDeadline(player, key, late: true);
            if (variant == "unassigned")
            {
                await CheckCyanDeadline(player, key, late: false);
                await CheckCyanVolley(player);
            }
            Check(Inventory(run) == prior, "second stage changed equipment");
        }
        await CheckCyanExit(player);
        GD.Print("BBT_SMOKE Cyan solo passed");
    }

    private static async Task CheckVanillaSeapunk(Player player)
    {
        var manager = RunManager.Instance;
        var combat = CombatManager.Instance!;
        var registered = ModType("DanmakuPatternRegistry").GetMethod("IsIdRegistered", Static)!;
        foreach (var id in new[] { 93, 94 })
            Check(registered.Invoke(null, [id]) is false, $"obsolete pattern {id} still registered");

        NMapScreen.Instance?.Close(false);
        var encounter = ModelDb.Encounter<SeapunkWeak>().ToMutable();
        encounter.DebugSetRng(20261222);
        await manager.EnterRoomDebug(RoomType.Monster, model: encounter);
        await Until(() => combat.IsInProgress && !combat.PlayerActionsDisabled && player.PlayerCombatState != null,
            "missing Seapunk encounter");
        var state = combat.DebugOnlyGetState()!;
        var enemy = state.Enemies.Single();
        Check(ModType("DanmakuCombatGate").GetMethod("IsDanmakuCombat", Static)!.Invoke(null, [state]) is false,
            "Seapunk still activates the danmaku combat gate");
        var strength = (int)Cyan("Count", "DanmakuStrengthenCounter")!;
        foreach (var (move, damage) in new[] { ("SEA_KICK_MOVE", 11), ("SPINNING_KICK_MOVE", 8), ("BUBBLE_BURP_MOVE", 0) })
        {
            Check(enemy.Monster!.NextMove.Id == move, "wrong Seapunk move");
            var hp = player.Creature.CurrentHp;
            var turn = player.PlayerCombatState!.TurnNumber;
            manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, turn));
            await Until(() =>
            {
                Check(_active.GetValue(null) is false && !Frozen && Cuts == null, "unexpected Seapunk arena");
                return !combat.PlayerActionsDisabled && player.PlayerCombatState!.TurnNumber > turn;
            }, "Seapunk turn did not end");
            Check(hp - player.Creature.CurrentHp == damage, "wrong vanilla damage for " + move);
            GD.Print($"BBT_SMOKE vanilla Seapunk {move} damage={damage}");
        }
        Check(enemy.Block == 7 && enemy.GetPowerAmount<MegaCrit.Sts2.Core.Models.Powers.StrengthPower>() == 1 &&
            (int)Cyan("Count", "DanmakuStrengthenCounter")! == strength, "Bubble Burp modified the wrong counters");
        GD.Print("BBT_SMOKE vanilla Seapunk block=7 strength=1 no arena or mod scaling");
    }

    private static void CheckCyanFilters()
    {
        var type = ModType("DanmakuBullet");
        var canCut = ModType("DanmakuBulletParticipation").GetMethod("CanCut",Static)!;
        bool Allows(string id, string? flag = null)
        {
            var bullet = Activator.CreateInstance(type, true)!;
            type.GetProperty("TypeId", Instance)!.SetValue(bullet, id);
            type.GetProperty("Damage", Instance)!.SetValue(bullet, 10);
            if (flag != null) type.GetProperty(flag, Instance)!.SetValue(bullet, true);
            return (bool)canCut.Invoke(null,[bullet])!;
        }
        Check(Allows("cyan_practice_pearl") && Allows("knife_fan") && !Allows("knife_fan","GrayMasked")
            && !Allows("cyan_practice_pearl","Indestructible") && !Allows("cyan_practice_pearl","Consumed")
            && !Allows("cyan_practice_pearl","CyanReserved")
            && !Allows("cubex_laser") && !Allows("shrinker_eater_hit") && !Allows("hopper_contact")
            && !Allows("unknown_terrain"), "cuttable bullet participation");
        GD.Print("BBT_SMOKE Cyan excluded beams, contact, warnings, terrain and indestructibles");
    }

    private static async Task CheckCyanDeadline(Player player, Key key, bool late)
    {
        var round = player.PlayerCombatState!.TurnNumber;
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
        await Until(() => PearlTime >= 46, "missing fork");
        CyanKeys(key);
        await Until(() => TimeLeft > 0, "second charge missing");
        CyanKeys();
        await CyanFrames(4);
        var frame = PearlTime;
        var initialTp = LocalTp;
        var before = player.Creature.CurrentHp;
        var frozen = Cuts!;
        Check(Knives == 2 && Chain == 0, "did not replenish two knives");
        if (late)
        {
            CyanKeys(key, Key.Right);
            await CyanFrames(4);
            Check(Chain == 4, "free choice right");
            CyanKeys(key, Key.Up);
            await CyanFrames(4);
            Check(Chain == 8, "free choice up");
            CyanShot("eight");
            await Until(() => TimeLeft < 0.095f, "timer stopped while aiming");
            Check(Frozen && Chain == 8 && PearlTime == frame, "lost last-moment preview");
            CyanKeys();
            await Until(() => !Frozen, "final slash extended time stop");
            Check((int)ReadKin(frozen,"Knives") == 1 && Chain == 0, "lost final slash");
            Check(LocalTp == initialTp && player.Creature.CurrentHp == before, "last cut paid TP or damaged the player");
            var entries = (IList)GetBulletField()!.GetType().GetField("_entries",Instance)!.GetValue(GetBulletField())!;
            Check(entries.Count == 13 && (int)ReadKin(frozen,"Reserved") == 8 && (int)ReadKin(frozen,"Broken") == 0,
                "last slash bypassed the flight");
            await Until(() => entries.Count == 5, "last slash did not remove eight after thaw");
            Check((int)ReadKin(frozen,"Broken") == 8, "wrong final impact count");
            await CyanFrames(12);
            Check(PearlTime > frame && !_tree.Paused, "visual tail still owns timer");
            CyanShot("thaw");
        }
        else
        {
            CyanKeys(Key.Up);
            await Until(() => SoulPoint().Y <= 201, "cannot move through frozen pearls");
            CyanKeys(key, Key.Up);
            await CyanFrames(5);
            var view = ReadKin(frozen,"View");
            var overlaps = (IList)view.GetType().GetField("_danger",Instance)!.GetValue(view)!;
            Check(overlaps.Count == 1 && Chain == 8, "missing real landing warning");
            await Until(() => TimeLeft < 0.60f, "timer did not advance");
            Check(LocalTp == initialTp && PearlTime == frame && player.Creature.CurrentHp == before,
                "overlap settled before thaw");
            CyanShot("overlap");
            await Until(() => !Frozen, "did not time out");
            CyanKeys();
            Check((int)ReadKin(frozen,"Knives") == 2 && Chain == 0 && !_tree.Paused, "timeout fired held attack");
            Check(CueCount(frozen) == 0, "timeout played unearned cut effects");
            await Until(() => player.Creature.CurrentHp < before, "overlapping live pearl didn't resume");
            Check(player.Creature.CurrentHp == before - 2, "restored contact duplicated");
        }
        await Until(() => !CombatManager.Instance.PlayerActionsDisabled && player.PlayerCombatState!.TurnNumber > round,
            "fork did not settle");
        Check(Cuts == null && Chain == 0, "cuts survived phase change");
        GD.Print(late ? "BBT_SMOKE Cyan late eight settled after thaw" :
            "BBT_SMOKE Cyan timed out, warned overlap and dealt two on thaw");
    }

    private static async Task CheckCyanExit(Player player)
    {
        var round = player.PlayerCombatState!.TurnNumber;
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
        await Until(() => PearlTime >= 42, "no final trial");
        CyanKeys(Key.J);
        await Until(() => TimeLeft > 0, "no final freeze");
        CyanKeys();
        await CyanFrames(3);
        CyanKeys(Key.J,Key.Up);
        await CyanFrames(3);
        Check(Chain == 8, "no aim at cancellation");
        ModType("DanmakuPhase").GetMethod("CancelCurrentCombat",Static)!.Invoke(null,null);
        CyanKeys();
        await CyanFrames(2);
        Check(!Frozen && !_tree.Paused && Cuts == null && Chain == 0, "cancel left frozen scene");
        GD.Print("BBT_SMOKE Cyan early phase cancellation released clock and aim");
    }

    private static async Task CheckCyanVolley(Player player)
    {
        var manager = RunManager.Instance;
        var combat = CombatManager.Instance!;
        var encounter = ModelDb.Encounter<FuzzyWurmCrawlerWeak>().ToMutable();
        encounter.DebugSetRng(20261222);
        await manager.EnterRoomDebug(RoomType.Monster, model: encounter);
        await Until(() => combat.IsInProgress && !combat.PlayerActionsDisabled && player.PlayerCombatState != null,
            "no worm turn");
        ModType("DanmakuSoulColorOverride").GetMethod("TrySet",Static)!
            .Invoke(null,[Enum.Parse(ModType("DanmakuSoulColor"),"Cyan")]);
        var round = player.PlayerCombatState!.TurnNumber;
        manager.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(player, round));
        await Until(() => GetBulletField() is { } f && ReadKin(f,"HasActiveBullets") is true, "no acid");
        var field = GetBulletField()!;
        var entries = (IList)field.GetType().GetField("_entries",Instance)!.GetValue(field)!;
        var first = ((System.Runtime.CompilerServices.ITuple)entries[0]!)[0]!;
        Check(ReadKin(first,"TypeId") is "fuzzy_wurm_acid" && ReadKin(first,"NetworkKey") != null,
            "ordinary shot missing its cut identity");
        CyanKeys(Key.Z);
        await Until(() => TimeLeft > 0, "sc cyan did not work on ordinary attack");
        CyanKeys();
        var count = entries.Count;
        var at = (Vector2)ReadKin(first,"Position");
        var clock = (ulong)Cyan("WorldMsec","DanmakuTimeStopController")!;
        await Until(() => TimeLeft < 0.24f, "ordinary timer did not advance");
        Check(Frozen && (ulong)Cyan("WorldMsec","DanmakuTimeStopController")! == clock
            && (Vector2)ReadKin(first,"Position") == at && entries.Count == count && Knives == 2,
            "motion or emissions leaked through freeze");
        await Until(() => !Frozen, "ordinary freeze stuck");
        await CyanFrames(3);
        Check((Vector2)ReadKin(first,"Position") != at && !_tree.Paused, "acid trajectory did not resume");
        await Until(() => !combat.PlayerActionsDisabled && player.PlayerCombatState!.TurnNumber > round, "acid did not end");
        GD.Print("BBT_SMOKE Cyan ordinary attack paused and resumed");
    }
}
