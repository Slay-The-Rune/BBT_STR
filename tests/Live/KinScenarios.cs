using System.Collections;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes.Rooms;

public static partial class LiveCombatProbe
{
    // Localhost probe only. Delay delivery to each game's normal handlers, not
    // ProcessFrame or input. Copy the transport buffers and preserve FIFO order.
    private readonly record struct Delivery(INetHandler Peer, ulong Sender, byte[] Bytes,
        NetTransferMode Mode, int Channel, ulong EnqueuedAt, ulong DueAt);

    private static readonly Queue<Delivery> KinQueue = [];
    private static readonly List<int> DeliveryDelays = [];
    private static readonly Random Jitter = new(8388);
    private static int _oneWay, _variation;
    private static bool _delivering, _wrongSide;
    private static int _contacts;
    private static readonly Dictionary<int, int> Defended = [];
    private static Key _held;
    private static ulong _sceneStart;
    private static int _sceneIndex;

    // Both test processes run from the same fresh game directory. The host
    // can otherwise enqueue "fight" before the guest has entered its first room.
    private static bool GuestRoomReady(bool host)
    {
        const string ready = "guest-room.ready";
        if (host) return File.Exists(ready);
        File.WriteAllText(ready, "ready");
        _entered = true;
        return false;
    }

    private static void PrepareKin(bool delayOnly = false)
    {
        _oneWay = int.Parse(CommandLineHelper.GetValue("bbt-kin-delay") ?? "0");
        _variation = int.Parse(CommandLineHelper.GetValue("bbt-kin-jitter") ?? "0");
        _wrongSide = CommandLineHelper.HasArg("bbt-kin-return");
        var hooks = new Harmony("BBT_STR.Live.Kin");
        HarmonyMethod Probe(string name) => new(typeof(LiveCombatProbe).GetMethod(name, Static)!);
        if (_oneWay > 0 || _variation > 0)
        {
            foreach (var peer in new[] { typeof(NetHostGameService), typeof(NetClientGameService) })
                hooks.Patch(peer.GetMethod(nameof(INetHandler.OnPacketReceived))!, prefix: Probe(nameof(HoldPacket)));
            _tree.ProcessFrame += DeliverKin;
        }

        if (delayOnly) return;
        var stage = ModType("Patterns.KinStage");
        hooks.Patch(stage.GetMethod("Render", Instance)!, postfix: Probe(nameof(DriveKin)));
        hooks.Patch(stage.GetMethod("Impact", Instance)!, postfix: Probe(nameof(RecordKin)));
    }

    private static bool HoldPacket(INetHandler __instance, ulong senderId, byte[] packetBytes,
        NetTransferMode mode, int channel)
    {
        if (_observed == null || _delivering) return true;
        var now = Time.GetTicksMsec();
        var delay = Math.Max(0, _oneWay + Jitter.Next(-_variation, _variation + 1));
        KinQueue.Enqueue(new(__instance, senderId, packetBytes.ToArray(), mode, channel, now, now + (uint)delay));
        return false;
    }

    private static void DeliverKin()
    {
        var now = Time.GetTicksMsec();
        _delivering = true;
        try
        {
            while (KinQueue.TryPeek(out var packet) && now >= packet.DueAt)
            {
                KinQueue.Dequeue();
                DeliveryDelays.Add((int)(now - packet.EnqueuedAt));
                packet.Peer.OnPacketReceived(packet.Sender, packet.Bytes, packet.Mode, packet.Channel);
            }
        }
        finally { _delivering = false; }
    }

    private static object ReadKin(object target, string property) =>
        target.GetType().GetProperty(property, Instance | BindingFlags.Public)!.GetValue(target)!;

    // Sample the real scene on both peers, independently of which player is
    // holding the shield. A moving box alone must not pass the chase check.
    private static readonly Dictionary<Control, (Vector2 Position, Color Light)> Forest = [];
    private static bool _leftScreen, _parallax;
    private static readonly HashSet<int> PalmContacts = [];

    private static void ObserveKinActing(object stage, float frame)
    {
        if (_endedRound == 6 && NCombatRoom.Instance is { } room)
        {
            var allies = room.SceneContainer.GetNode<Control>("AllyContainer");
            var enemies = room.SceneContainer.GetNode<Control>("EnemyContainer");
            if (Forest.Count == 0)
            {
                foreach (var layer in room.Background.GetChildren().OfType<Control>()
                    .Append(allies).Append(enemies).Append(room.BackCombatVfxContainer))
                    Forest.Add(layer, (layer.Position, layer.Modulate));
            }
            if (frame is > 78 and < 111)
            {
                var width = room.SceneContainer.Size.X;
                _leftScreen |= width > 0 && Mathf.Abs(allies.Position.X - Forest[allies].Position.X) > width
                    && Mathf.Abs(enemies.Position.X - Forest[enemies].Position.X) > width;
                var far = room.Background.GetNode<Control>("Layer_01");
                var near = room.Background.GetNode<Control>("Layer_04");
                var trees = Mathf.Abs(far.Position.X - Forest[far].Position.X);
                var wall = Mathf.Abs(near.Position.X - Forest[near].Position.X);
                _parallax |= trees > 0 && wall > trees;
            }
        }
        if (_endedRound is not (4 or 12) || frame < 165 || PalmContacts.Contains(_endedRound)) return;
        var score = stage.GetType().GetField("_score", Instance)!.GetValue(stage)!;
        var at = (int)ReadKin(score, "Clap");
        if (at < 0 || frame < at || frame > at + 7) return;
        var actors = (IDictionary)stage.GetType().GetField("_actors", Instance)!.GetValue(stage)!;
        var pair = actors.Keys.Cast<object>().Where(key => key.ToString() is "A" or "B")
            .Select(key => actors[key]!).ToArray();
        if (pair.Length != 2) return;
        Vector2 Center(object rig) => (Vector2)ReadKin(ReadKin(rig, "Current"), "Center");
        Vector2 Wrist(object rig) => (Vector2)rig.GetType().GetMethod("Bone", Instance)!.Invoke(rig, ["hand_back"])!;
        var separation = Center(pair[0]).DistanceTo(Center(pair[1]));
        var palms = Wrist(pair[0]).DistanceTo(Wrist(pair[1]));
        if (separation < 180 || palms > 22) return;
        PalmContacts.Add(_endedRound);
        GD.Print($"BBT_SMOKE Kin clap {_endedRound} centers={separation:F1} wrists={palms:F1}");
    }

    private static void DriveKin(object __instance, float frame)
    {
        ObserveKinActing(__instance, frame);
        if (_sceneIndex != _endedRound)
        {
            _sceneIndex = _endedRound;
            _sceneStart = Time.GetTicksMsec();
        }
        // Let the other turns take real damage. Only the seated player supplies
        // direction keys. The spectator never gets the answer through local input.
        var key = Key.None;
        if (_endedRound is 4 or 7 or 8 or 9 && KinShields.TryGetValue(_endedRound, out var seat) && seat == LocalContext.NetId)
        {
            var score = __instance.GetType().GetField("_score", Instance)!.GetValue(__instance)!;
            if (frame >= (int)ReadKin(score, "ChooseFrom") && frame < (int)ReadKin(score, "ChooseAt"))
                key = _endedRound == 4 || _wrongSide ? Key.Left : Key.Right;
            else
                foreach (var beat in (IEnumerable)ReadKin(score, "Beats"))
                {
                    var remaining = (int)ReadKin(beat, "At") - frame;
                    if (remaining <= 0) continue;
                    // The guest drives the two densest strings. Withhold
                    // the next key until five ticks before impact.
                    if (_endedRound is 7 or 9 && remaining > 5) break;
                    key = Enum.Parse<Key>(ReadKin(beat, "Side").ToString()!);
                    break;
                }
        }
        if (key == _held) return;
        void Press(Key side, bool down)
        {
            if (side == Key.None) return;
            using var ev = new InputEventKey { Keycode = side, PhysicalKeycode = side, Pressed = down };
            Input.ParseInputEvent(ev);
        }
        Press(_held, false);
        Press(key, true);
        _held = key;
    }

    private static void RecordKin(object __0, bool __1, bool __2, bool __3)
    {
        _contacts++;
        if (__1) Defended[_endedRound] = Defended.GetValueOrDefault(_endedRound) + 1;
        var f = (int)ReadKin(__0, "At");
        var edge = ReadKin(__0, "Side");
        GD.Print($"BBT_SMOKE Kin contact {_endedRound} {f} {edge} blocked={__1} live={__2} perfect={__3}");
        var controls = KinShields.TryGetValue(_endedRound, out var seat) && seat == LocalContext.NetId;
        GD.Print($"BBT_SMOKE Kin time {_endedRound} {f} {Time.GetTicksMsec() - _sceneStart} controls={controls}");
    }

    private static void CheckKin()
    {
        Check(_leftScreen && _parallax, "Kin: the combatants or forest did not leave the original view");
        Check(Forest.All(p => p.Key.Position.IsEqualApprox(p.Value.Position)
            && p.Key.Modulate.IsEqualApprox(p.Value.Light)), "Kin: camera or room lighting failed to reset");
        Check(PalmContacts.SetEquals([4, 12]), "Kin: the two high fives did not meet with clear body separation");
        GD.Print($"BBT_SMOKE Kin forest departed, parallax and restoration verified on {Forest.Count} nodes");
        Check(_contacts == (_wrongSide ? 135 : 132), $"Unexpected Kin return branch, {_contacts} contacts");
        foreach (var (round, expected) in new[] { (4, 10), (7, 16), (8, _wrongSide ? 16 : 13), (9, 16) })
            Check(Defended.GetValueOrDefault(round) == expected,
                $"Kin turn {round} blocked {Defended.GetValueOrDefault(round)}/{expected} contacts");
        if (_oneWay == 0 && _variation == 0) return;
        Check(DeliveryDelays.Count > _contacts, "Kin delay queue was bypassed");
        DeliveryDelays.Sort();
        GD.Print($"BBT_SMOKE Kin delivery count={DeliveryDelays.Count} median={DeliveryDelays[DeliveryDelays.Count / 2]}ms p95={DeliveryDelays[DeliveryDelays.Count * 95 / 100]}ms");
    }
}
