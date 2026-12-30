using System.Runtime.CompilerServices;
using BBT_STR.Patches;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed class BoxingStage(PunchConstruct enemy, DanmakuArena arena, Player pilot, BoxingMove move, int damage)
{
    private const string Script = "res://BBT_STR/spine/punch_construct/ring.gd";
    private static readonly Vector2 FrameSize = new(1048, 664);
    private static readonly ConditionalWeakTable<ICombatState, ConditionalWeakTable<PunchConstruct, BoxingMemory>> Memories = new();
    private static readonly string Sounds = Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    private BoxingRound _round;
    private readonly BoxingSync _sync = BoxingSync.Begin();
    private readonly bool _control = !DanmakuBulletResolveAction.UsesActionQueue || LocalContext.IsMe(pilot);
    private readonly Control _clip = new() { Name = "BoxingRing", ClipContents = true, ZIndex = 7, MouseFilter = Control.MouseFilterEnum.Ignore };
    private Node2D _view = null!;
    private BoxingKey _held, _edge, _directions;
    private int _hints, _waitingForDamage, _waitingForInput;
    private float _bank;
    private Vector4 _interrupted;
    private Task _damage = Task.CompletedTask;
    internal static bool Paused => DanmakuArenaHost.IsOverlayBlocking() || RunManager.Instance?.IsPaused == true ||
        StrControlsPanel.IsOpen || DanmakuDeathPresentationGate.IsBlocking;
    private bool Live => DanmakuPhase.IsCurrentCombat(enemy.CombatState) && DanmakuArenaHost.IsCurrentArena(arena)
        && enemy.Creature.IsAlive && pilot.Creature.IsAlive;
    internal static bool Available => ResourceLoader.Exists(Script) && ResourceLoader.Exists(BoxingLeap.Script)
        && ResourceLoader.Exists("res://animations/monsters/punch_construct/punch_construct_skel_data.tres");

    internal static void Register()
    {
        foreach (var kind in Enum.GetValues<BoxingMove>())
        {
            DanmakuPatternRegistry.Register((int)kind, 0, (monster, amount) =>
                monster is PunchConstruct boxer && DanmakuArenaHost.Arena is { } arena &&
                boxer.CombatState?.Players.FirstOrDefault(p => p.NetId == DanmakuGreenSoulTurn.SoloNetId && p.Creature.IsAlive) is { } pilot
                    ? new BoxingStage(boxer, arena, pilot, kind, amount).Run()
                    : Task.CompletedTask);
        }
    }

    internal static DanmakuArenaOpenConfig Opening(PunchConstruct enemy) =>
        DanmakuArenaOpenConfig.Custom(FrameSize, layoutOffset: new Vector2(0, 28)) with
        {
            SoulColor = DanmakuSoulColor.Red, Boxing = true,
            TransitionSpeed = BoxingRound.EntrySpeed,
            SoulArrivals = enemy.CombatState!.Players.ToDictionary(p => p.NetId, _ => new Vector2(0, 137))
        };

    private static string Ui(string key) => StrLocalization.Ui("UI.boxing." + key, key);
    private void CreateView()
    {
        _clip.Size = arena.Interior.Size;
        arena.Interior.AddChild(_clip);
        _view = new Node2D { Name = "OldBrass", Scale = _clip.Size / new Vector2(1280,800) };
        _view.SetScript(GD.Load<GDScript>(Script));
        _clip.AddChild(_view);
        var settings = DanmakuInput.GetSettings();
        var touch = DanmakuArenaHost.TouchPad != null;
        string Key(TouchAction action, List<string> keys) =>
            touch ? TouchPadView.Label(action) : DanmakuKeycap.Caption(keys);
        var labels = new Godot.Collections.Dictionary<string,string>();
        foreach (var label in new[] { "ready", "fast", "heavy", "left", "right", "slipL", "slipR", "lean",
                     "guard", "counter", "hurt", "dodge", "evaded", "chain", "wait", "practice", "jab", "sweep",
                     "study", "pressure", "cover", "switchHand" })
            labels[label] = Ui(label);
        labels["z"] = Key(TouchAction.Shoot, settings.Shoot);
        labels["x"] = Key(TouchAction.Slow, settings.SlowMove);
        labels["l"] = touch ? "←" : DanmakuKeycap.Caption(settings.MoveLeft);
        labels["r"] = touch ? "→" : DanmakuKeycap.Caption(settings.MoveRight);
        labels["d"] = touch ? "↓" : DanmakuKeycap.Caption(settings.MoveDown);
        _view.Call("setup", labels, (int)move, _control).Dispose();
    }

    // A separate clock keeps the landing out of the input tape. The bell
    // and the first possible input follow the same recovery on every peer.
    private async Task Land()
    {
        const float contact = 12f, end = 23f;
        float elapsed = 0;
        _view.Call("land", -contact).Dispose();
        while (Live && elapsed < end)
        {
            float dt = await DanmakuFrameWait.NextClampedDeltaAsync();
            if (!Live) return;
            if (Paused) continue;
            float next = Math.Min(end, elapsed + BoxingRound.EntryHz * dt);
            if (elapsed < contact && next >= contact)
            {
                Fx("heavier_impact", .58f, .86f);
                Fx("snd_splash", .38f, 1.09f);
            }
            elapsed = next;
            _view.Call("land", elapsed - contact).Dispose();
        }
    }

    private async Task Run()
    {
        if (!Live) return;
        var field = arena.BulletField;
        var oldLock = arena.SoulInputLocked;
        var began = false;
        var soul = arena.TryGetSoulForPlayer(pilot);
        var generation = field.SimulationGeneration;
        int startHp = enemy.Creature.CurrentHp;
        try
        {
            arena.SoulInputLocked = true;
            arena.SetSoulsInputEnabled(false);
            CreateView();
            soul?.SetSoulVisible(false);
            await Land();
            if (!Live) return;
            field.BeginSimulation(enemy, null);
            began = true;
            generation = field.SimulationGeneration;
            field.BlockSimulation = () => Paused;
            // Draw the combination once, never in a hint prediction. A missing
            // cast context must not fall through to local randomness on a peer.
            int hands = DanmakuBulletResolveAction.UsesActionQueue && DanmakuBulletNetworkState.PatternEmission == null
                ? 0b0101 : DanmakuPatternRandom.Create("boxing.hands").Next(1 << BoxingRound.HitCount(move));
            var combat = enemy.CombatState!;
            int turn = combat.RoundNumber;
            var memory = Memories.GetValue(combat, static _ => new()).GetValue(enemy, static _ => new());
            if (move == BoxingMove.Ready && turn == 1) hands |= 1;
            var plan = memory.Prepare(pilot.NetId, move, hands);
            _round = new BoxingRound(move, plan);
            ReadInput(true);
            Fx("snd_bell", .44f);
            while (Live && !_round.Finished)
            {
                float dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Live) break;
                if (Paused)
                {
                    ReadInput(true);
                    continue;
                }

                ReadInput(false);
                _bank += BoxingRound.ActionHz * dt;
                while (!_round.Finished && Live)
                {
                    if (_bank < 1f) break;
                    // Only one native damage transaction at a time, even for
                    // rapid alternating punches or a counter into retaliation.
                    if (!_damage.IsCompleted && _round.MayHitNext)
                    {
                        _waitingForDamage++;
                        _bank = 1;
                        break;
                    }
                    if (!_sync.Take(pilot.NetId, _round.Frame + 1, _edge | _directions, out var command))
                    {
                        _waitingForInput++;
                        _bank = 1;
                        break;
                    }
                    if (_damage.IsCompleted) await _damage;
                    _bank--;
                    _edge = BoxingKey.None;
                    var before = Pose(_round.Pilot);
                    var impact = _round.Step(command);
                    if (impact == BoxingImpact.Hurt) _interrupted = before;
                    _hints = _round.Hints();
                    PlayBeat();
                    if (impact != BoxingImpact.None)
                    {
                        Draw(0);
                        _damage = Apply(impact);
                    }
                }
                if (Live && _round.Frame >= 0) Draw(Math.Min(_bank, 1));
            }
            await _damage;
            if (Live && generation == field.SimulationGeneration && !_sync.Substituted &&
                _round.State == BoxerState.Exit && _round.Pilot.Action == PilotAction.Idle)
                memory.Learn(turn, pilot.NetId, _round.Report);
            MainFile.Logger.Info($"Boxing {(int)move} seat={pilot.NetId} punches={_round.Connected} taken={_round.Taken} " +
                $"weaves={_round.EvadeAttempts} style={plan.Style} guard={plan.CoverSide} follow={plan.FollowPattern} " +
                $"delayed={plan.DelayedPunch} feint={plan.FeintPunch} hands={plan.Hands} advantage={_round.Report.Advantage} " +
                $"opponent={startHp}->{enemy.Creature.CurrentHp} player={pilot.Creature.CurrentHp} frame={_round.Frame} " +
                $"damageWait={_waitingForDamage} netWait={_waitingForInput}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(_clip))
            {
                _clip.Hide();
                _clip.QueueFree();
            }
            if (DanmakuArenaHost.IsCurrentArena(arena) && generation == field.SimulationGeneration)
            {
                if (began) field.EndSimulation();
                arena.SoulInputLocked = oldLock;
                if (pilot.Creature.IsAlive && soul != null && GodotObject.IsInstanceValid(soul.Node)) soul.SetSoulVisible(true);
            }
        }
    }

    private void ReadInput(bool reset)
    {
        if (!_control) return;
        var (left, right, _, down) = DanmakuInput.ReadMoveKeys();
        var held = (left ? BoxingKey.SlipLeft : 0) | (right ? BoxingKey.SlipRight : 0) |
            (down ? BoxingKey.Lean : 0) | (DanmakuInput.IsShootHeld() ? BoxingKey.Left : 0) |
            (DanmakuInput.IsSlowMoveHeld() ? BoxingKey.Right : 0);
        _edge = reset ? BoxingKey.None : _edge | (held & ~_held);
        _held = held;
        _directions = (left ? BoxingKey.HoldLeft : 0) | (right ? BoxingKey.HoldRight : 0) |
            (down ? BoxingKey.HoldDown : 0);
    }

    internal static void Fx(string name, float volume, float pitch = 1) =>
        DanmakuCombatSounds.PlaySound(Path.Combine(Sounds, name + ".wav"), pitch, volume);

    private void PlayBeat()
    {
        int f = _round.Frame;
        var p = _round.Pilot;
        if (p.Age == 0 && p.Action == PilotAction.Punch) Fx("snd_smallswing", .45f, p.Hand < 0 ? 1.15f : .94f);
        if (p.Age == 0 && p.Action is PilotAction.Slip or PilotAction.Duck) Fx("snd_swing", .39f);
        if (f == _round.EvadeStart) Fx("snd_swing", .35f, 1.28f);
        if (_round.IsFlash)
            Fx("cue_hit", .39f, _round.IsSweep ? .74f : 1.23f);
        if (_round.IsDrive)
            Fx("snd_heavyswing", .47f, _round.IsSweep ? .77f : 1.12f);
    }

    private async Task Apply(BoxingImpact result)
    {
        switch (result)
        {
            case BoxingImpact.Guard:
                Fx("kin_leftblock", .44f, 1.14f);
                break;
            case BoxingImpact.Dodge:
            case BoxingImpact.Evaded:
                Fx("snd_smallswing", .55f, .77f);
                break;
            case BoxingImpact.Clean:
            case BoxingImpact.Counter:
                Fx(result == BoxingImpact.Counter || _round.Combo == 3 ? "snd_punchheavythunder" : "snd_punchmed",
                    .62f, 1f + .3f * Math.Max(0, _round.Combo - 1));
                await BoxingDamage.Punch(pilot.Creature, enemy.Creature);
                break;
            case BoxingImpact.Hurt:
                Fx("heavier_impact", .56f);
                if (DanmakuBulletResolveAction.UsesActionQueue &&
                    DanmakuBulletNetworkState.PatternEmission is { } cast && enemy.Creature.CombatId is uint source)
                {
                    // Peers replay the pilot's numbered inputs inside the ordered enemy move.
                    // Apply its unique contact once through the normal hit ledger, with no second enqueue.
                    var combat = enemy.CombatState!;
                    await DanmakuBulletResolveAction.ApplyAsync(combat, pilot, new DanmakuBulletResolveNetAction(
                        cast.Contact("boxing.glove", (uint)_round.Exchange), combat.RoundNumber, source,
                        damage, 0, DanmakuHitEffect.None, true, false));
                }
                else await DanmakuBulletHit.TryApplyHitAsync(pilot.Creature, enemy, damage, ignoreInvulnerability: true);
                break;
        }
    }

    private static Vector4 Pose(BoxingPilot p) => new(p.Hand * p.Reach, p.Lift, p.Slip, p.Duck);

    private void Draw(float fraction)
    {
        var r = _round;
        var p = r.Pilot;
        var pose = Pose(p).Lerp(Pose(r.NextPose()), fraction);
        if (p.Action == PilotAction.Hurt)
            pose = _interrupted * (1f - Mathf.SmoothStep(0, 4, p.Age + fraction));
        var motion = new Vector4((int)p.Action, p.Age + fraction, (int)p.Result, p.DamageSide);
        var cue = new Vector4(r.Side, r.ImpactHand, (int)r.LastImpact, r.ContactAge + fraction);
        var attack = new Vector4(r.AttackAge + fraction, r.Launch, r.Flash, r.StoppedAt);
        var series = new Vector4(r.Exchange, BoxingRound.HitCount(move), r.Connected, r.Combo);
        int flags = (r.Telegraph ? 1 : 0) | (r.State == BoxerState.Attack ? 2 : 0) |
            (r.State == BoxerState.Block ? 4 : 0) | (r.IsSweep ? 8 : 0) | (r.Vulnerable ? 16 : 0) |
            (r.State == BoxerState.Knockback ? 32 : 0) | (r.State == BoxerState.Feint ? 64 : 0);
        _view.Call("show_frame", r.Frame + fraction, pose, motion, cue, flags, series, _hints, r.ImpactSide,
            new Vector4(pilot.Creature.CurrentHp, pilot.Creature.Block, enemy.Creature.CurrentHp, enemy.Creature.Block),
            attack, new Vector3(r.EvadeStart, r.EvadeSide, r.EvadeCaught),
            new Vector2((int)r.Style, r.GuardSide)).Dispose();
    }
}
