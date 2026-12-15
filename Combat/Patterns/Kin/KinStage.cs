using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using static BBT_STR.Combat.Patterns.KinMotion;
using static BBT_STR.Combat.Patterns.KinArt;
using Pose = BBT_STR.Combat.Patterns.KinRig.Pose;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage : IDisposable
{
    private enum Shot { Drawing, Play, Folding, Palm }
    private readonly DanmakuArena _arena;
    private readonly Dictionary<KinRole, KinSource> _sources;
    private readonly HashSet<KinGroup> _spent;
    private readonly Dictionary<KinRole, KinRig> _actors = [];
    private readonly Dictionary<KinRole, Pose> _entrances = [];
    private readonly Node2D _back = new() { Name = "KinStage" };
    private readonly Node2D _ink = new() { Name = "KinInk", ZIndex = 1 };
    private readonly Node2D _white = new() { Name = "KinHighlights", ZIndex = 1 };
    private readonly List<Strike> _strikes = [];
    private readonly HashSet<KinGroup> _sounded = [];
    private static Shader? _whiteShader;
    private readonly record struct Strike(KinBeat Beat, bool Blocked, bool Live, bool Perfect);
    private KinScore _score = null!;
    private Shot _shot;
    private float _f;
    private float _last, _calledSide;
    private float Step => _last < 0 ? 0 : Mathf.Clamp(_f - _last, 0, 3);
    private Vector2 Eye => Socket(KinRole.Priest, "face", FlameTip);
    private KinSide _command;
    private KinRole _palm;
    private bool _answered, _deflected, _lastReturnBlocked;
    private bool _disposed;
    private const string Minion = "event:/sfx/enemy/enemy_attacks/the_kin_minion/the_kin_minion_";
    private const string Priest = "event:/sfx/enemy/enemy_attacks/the_kin_priest/the_kin_priest_";

    internal KinStage(DanmakuArena arena, Dictionary<KinRole, KinSource> sources, HashSet<KinGroup> spent)
    {
        _arena = arena;
        _sources = sources;
        _spent = spent;
        arena.Interior.AddChild(_back);
        _back.Position = arena.PlayableBounds.GetCenter();
        _back.AddChild(_white);
        _back.AddChild(_ink);
        _white.Material = new ShaderMaterial
        {
            Shader = _whiteShader ??= new Shader { Code = """
                shader_type canvas_item;
                varying vec4 ink;
                void vertex() { ink = COLOR; }
                void fragment() { COLOR = vec4(ink.rgb, ink.a * texture(TEXTURE, UV).a); }
                """ }
        };
        try
        {
            foreach (var (role, source) in sources)
                if (KinRig.Create(_back, role, source) is { } rig) _actors.Add(role, rig);
            _back.Draw += Backdrop;
            _ink.Draw += Foreground;
            _white.Draw += Highlights;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private bool Present(KinRole role) => _sources.TryGetValue(role, out var source) && source.Monster.Creature.IsAlive;
    private Vector2 Socket(KinRole role, string bone, Vector2 fallback) =>
        _actors.TryGetValue(role, out var actor) && actor.Showing ? actor.Bone(bone) : fallback;
    private Vector2 FlameTip => Socket(KinRole.Priest, "staff_fire_attach", new Vector2(390, -150));
    private Vector2 Hand(KinRole role) => Socket(role, role == KinRole.Priest ? "hand_f" : "hand_back", Vector2.Zero);

    private void NextShot(Shot shot)
    {
        EndChase();
        _shot = shot;
        _last = -1;
        _strikes.Clear();
        _sounded.Clear();
        _launch.Clear();
        _kicks.Clear();
        _entrances.Clear();
        foreach (var (role, actor) in _actors)
            _entrances[role] = actor.Showing ? actor.Current : actor.Home;
    }

    // A thorns hit can end the combat half-way through a turn. Hand over the
    // live viewport before this layer gets removed with the closing box.
    internal KinRig? TakeRunner(KinRole role) =>
        !_disposed && _actors.Remove(role, out var actor) ? actor : null;

    internal void Begin(KinScore score)
    {
        _score = score;
        _plannedEnd = _coastEnd = score.End;
        _aloneAt = -1;
        _startAt = _arena.LocalSoul?.GetHitbox().GetCenter() - _arena.PlayableBounds.GetCenter() ?? Vector2.Zero;
        _deflected = _lastReturnBlocked = false;
        _calledSide = score.Id == 88 ? -1f : 1f;
        NextShot(Shot.Play);
        if (score.Id == 86 && Present(KinRole.A) && Present(KinRole.B)
            && NCombatRoom.Instance is { } room)
        {
            _chase = new KinChase(room, _arena.Node);
            _chase.Behind.Draw += Roadside;
        }
        _last = score.Start - 1;
    }

    internal void Render(float frame, KinSide command)
    {
        _command = command;
        _f = frame;
        if (_score.Id == 84 && _f >= 10 || _score.Id == 88 && _f >= _score.ChooseFrom)
            _calledSide = Mathf.MoveToward(_calledSide, _command == KinSide.Left ? -1 : 1, Step * 0.13f);
        if (_score.Id == 86) CheckCarriers();
        _strikes.RemoveAll(s => _f - s.Beat.At > 24);
        SoundCues();
        Update();
    }

    internal void Impact(KinBeat beat, bool blocked, bool live, bool perfect)
    {
        _strikes.Add(new Strike(beat, blocked, live, perfect));
        if (beat.Last && beat.Group.Part == KinPart.Back) _lastReturnBlocked = blocked;
        if (!beat.Last || beat.Group.Part != KinPart.Slash) return;
        _deflected = blocked;
        if (blocked) DanmakuCombatSounds.PlayKinImpact(beat.Side == KinSide.Left, 0.9f);
        else DanmakuCombatSounds.PlayWideSlashLow();
    }

    private bool _windUp;

    internal void Paint(float frame, bool windUp)
    {
        _windUp = windUp;
        if (frame == 0) NextShot(Shot.Drawing);
        _f = frame;
        if (Crossed(12)) DanmakuTutorialSounds.PlaySwing();
        if (Crossed(36)) DanmakuCombatSounds.PlayShieldTurn();
        if (Crossed(43)) DanmakuCombatSounds.PlayInkletCueHit();
        Update();
    }

    internal void Fold(float frame)
    {
        if (frame == 0) NextShot(Shot.Folding);
        _f = frame;
        if (Crossed(17)) DanmakuCombatSounds.PlayGreenBlock();
        Update();
    }

    internal void Offer(KinRole role, KinSide side, float f, bool answered)
    {
        if (f == 0) NextShot(Shot.Palm);
        _palm = role;
        _command = side;
        _answered = answered;
        _f = f;
        Update();
    }

    private bool Crossed(float time) => _last < time && _f >= time;

    private void SoundCues()
    {
        foreach (var beat in _score.Beats)
        {
            var group = beat.Group;
            if (!Present(group.Role)) continue;
            if (beat.Fold && Crossed(beat.At - 20)) DanmakuCombatSounds.PlayShieldTurn();
            if (group.Part == KinPart.Slash && beat.Last && Crossed(beat.At - 11))
                SfxCmd.Play(Minion + "quick_slash");
            if (!Crossed(beat.At - Lead(group.Part)) || !_sounded.Add(group)) continue;
            if (group.Part == KinPart.Out) SfxCmd.Play(Minion + "boomerang_slash");
            if (group.Part is KinPart.Frail or KinPart.Weak) SfxCmd.Play(Priest + "soul_grenade");
            if (group.Part == KinPart.Light1) SfxCmd.Play(Priest + "soul_beam");
        }
        foreach (var shade in _score.Shades)
        {
            if (Crossed(shade.Start - 8)) DanmakuCombatSounds.PlayAlert();
            if (Crossed(shade.Start)) SfxCmd.Play(Priest + "soul_beam");
        }
        foreach (var sweep in _score.Sweeps)
            if (Crossed(sweep.Start - 2) && Present(sweep.Group.Role))
                DanmakuTutorialSounds.PlaySwing();
        if (_score.ChooseAt >= 0 && Crossed(_score.ChooseAt)) DanmakuCombatSounds.PlayBoltStick();
        if (Following && Crossed(36)) DanmakuTutorialSounds.PlaySwing();
        if (Following && Crossed(_coastEnd - 15)) DanmakuCombatSounds.PlayColonImpact(0.42f);
        if (Theatre && Present(KinRole.B) && Crossed(108)) DanmakuTutorialSounds.PlaySwing();
        var finale = _score.Id == 92 && Present(KinRole.A);
        if (_score.GiantHand is { } hand && Present(hand.Outgoing.Group.Role))
        {
            if (Crossed(hand.Grab)) DanmakuCombatSounds.PlayFogmogHeartbeat();
            if (Crossed(hand.Release))
            {
                if (finale) DanmakuCombatSounds.PlayGreatShine(0.82f);
                else DanmakuTutorialSounds.PlaySwing();
            }
        }
        if (Clapping && Crossed(_score.Clap))
        {
            if (finale && _lastReturnBlocked) DanmakuGreenSoulGameplay.EchoOverheadClap();
            DanmakuCombatSounds.PlayKinImpact(true, 0.8f);
        }
        if (_score.Intercepted && Crossed(175) && Present(KinRole.A) && Present(KinRole.B))
            DanmakuCombatSounds.PlayKinImpact(true, 0.8f);
    }

    private void Update()
    {
        _back.Position = _arena.PlayableBounds.GetCenter();
        _chase?.Pan(Lap, _arena.Interior.Position + _back.Position);
        foreach (var (role, actor) in _actors)
        {
            var pose = PoseActor(role, actor);
            var released = role == KinRole.Priest && pose.Clip == "attack_grenade" && pose.Track >= 16;
            actor.Set(pose, released, Step / 30);
            Anchor(role, actor);
        }
        if (_shot == Shot.Play) LatchLaunches();
        _back.QueueRedraw();
        _ink.QueueRedraw();
        _white.QueueRedraw();
        _last = _f;
    }

    private void Backdrop()
    {
        if (_disposed) return;
        if (_shot == Shot.Play)
        {
            SetPiece();
            FeedShots();
            DrawRebounds();
            ClapBurst();
            if (_score.ReturnsShield || _score is { RedIn: true, IsPrelude: true }
                || (_score.Slam >= 0 && _f >= _score.Slam)) DrawRed();
        }
        if (_shot == Shot.Folding) RoofFold();
        foreach (var (role, actor) in _actors)
        {
            if (!actor.Showing || Following && role is KinRole.Priest or KinRole.C) continue;
            var pose = actor.Current;
            if (_shot == Shot.Play && _score.Id == 85 && role == KinRole.A)
                Reflections(actor);
            if (_shot == Shot.Play && role == KinRole.A && Theatre)
                HandTheatre(actor);
            if (actor.Velocity.LengthSquared() > 85)
                for (var i = 4; i > 0; i--)
                {
                    var shift = actor.Velocity.LimitLength(46) * (0.46f * i);
                    actor.Draw(_back, pose with { Center = pose.Center - shift, Tilt = pose.Tilt - i * 0.1f },
                        new Color(1, 0.88f, 0.60f, (5 - i) * 0.044f));
                }
            var color = _shot == Shot.Play && role == KinRole.B && Theatre
                ? Colors.White.Lerp(new Color("081610"), Ease(_f, 66, 73) * (1 - Ease(_f, 108, 113))) : Colors.White;
            actor.Draw(_back, pose, color);
        }
        if (_actors.TryGetValue(KinRole.Priest, out var priest) && priest.Showing && !priest.HasTorch) Torch();
    }

    private void Foreground()
    {
        if (_disposed) return;
        if (_shot == Shot.Drawing) PaintLines();
        if (_shot == Shot.Play)
        {
            if (Theatre) ProjectShots();
            if (_score.GiantHand is { } hand && Present(hand.Outgoing.Group.Role)) TossHook(hand);
            if (_score.Beats.Count > 0 && (_score.Slam < 0 || _f < _score.Slam)) DrawGreen();
            if (_score.Id is 84 or 88 && _f >= _score.ChooseFrom && _f <= _score.ChooseAt + 6) Footprints();
            Props();
            foreach (var strike in _strikes) Sparks(strike);
        }
        if (_shot == Shot.Palm) Palm();
    }

    private void Highlights()
    {
        if (_disposed) return;
        foreach (var (role, actor) in _actors)
        {
            if (Following && role is KinRole.Priest or KinRole.C) continue;
            var pose = actor.Current;
            if (pose.Light > 0) actor.Draw(_white, pose, new Color(1, 1, 1, pose.Light));
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var actor in _actors.Values) actor.Dispose();
        EndChase();
        if (!GodotObject.IsInstanceValid(_back)) return;
        _back.Hide();
        _back.Draw -= Backdrop;
        _ink.Draw -= Foreground;
        _white.Draw -= Highlights;
        _back.QueueFree();
    }
}
