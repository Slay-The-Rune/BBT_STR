using BBT_STR.Patches;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class SculptureStage(DevotedSculptor enemy, bool first, int previousDesign) : IDisposable
{
    internal static void Register()
    {
        for (int d = 0; d < 4; d++)
        {
            int tier = d;
            DanmakuPatternRegistry.Register(SculptureRules.PatternId, d, (monster, damage) =>
                monster is DevotedSculptor sculptor && DevotedSculptorPatch.Active(sculptor) is { } stage
                    ? stage.Perform(tier, damage) : Task.CompletedTask);
        }
    }

    private enum Beat { Entry, Fall, Dress, Demo, Carve, Wait, Compare, Inspect, Speak, React, Gather, Strike, Burst, Exit }
    private Beat _beat;
    private const float Gap = 558;
    private static readonly Vector2 Frame = new(484, 484), Offset = new(-Gap / 2, 63);
    private static readonly Vector2 Mid = (Frame - Vector2.One * 24) / 2;
    private static readonly Vector2 Stone = Mid + new Vector2(-9, 3);
    private static readonly Vector2 Rest = Mid + new Vector2(335, 156);
    private Vector2 Other => Vector2.Right * (Gap * (1 - _merge));
    private readonly Node2D _back = new() { Name = "StoneWorkshop", ZAsRelative = false, ZIndex = 1 };
    private readonly Node2D _front = new() { Name = "CarvingTools", ZAsRelative = false, ZIndex = 8 };
    private DanmakuArena _arena = null!;
    private DanmakuBulletField Field => _arena.BulletField;
    private SculptorPose? _artist;
    private DanmakuSoul[] _class = [];
    private SculptureRules _rules = null!;
    private DanmakuSculptureSync _sync = null!;
    private int _tier, _dressed, _student, _score, _hits;
    private float _progress, _elapsed, _dt, _clock, _merge;
    private StoneCuts _sample, _cuts;
    private SculptureRules.Verdict _verdict;
    private bool _disposed, _oldLock;
    private Vector2 _hand;
    private DanmakuArena? _modelFrame;
    private NSpeechBubbleVfx? _speech;
    internal bool Completed { get; private set; }
    internal int Design => _rules.Design;

    private static bool Paused => DanmakuArenaHost.IsOverlayBlocking() || RunManager.Instance?.IsPaused == true ||
        StrControlsPanel.IsOpen || DanmakuDeathPresentationGate.IsBlocking;
    private bool Live => !_disposed && _arena != null && enemy.Creature.IsAlive &&
        DanmakuPhase.IsCurrentCombat(enemy.CombatState) && DanmakuArenaHost.IsCurrentArena(_arena);
    private static bool Present(DanmakuSoul soul) =>
        soul.ParticipatesInDanmaku && GodotObject.IsInstanceValid(soul.Node) && !soul.Node.IsQueuedForDeletion();
    private static Vector2 Seat(int i, int count) => new((i - (count - 1) * .5f) * 86, 204);
    private static float Sat(float u) => Mathf.Clamp(u, 0, 1);
    private static float Ease(float u) { u = Sat(u); return u * u * (3 - 2 * u); }
    private static Vector2 Arc(Vector2 from, Vector2 to, float t, float height) =>
        from.Lerp(to, Ease(t)) + Vector2.Up * (height * Mathf.Sin(Mathf.Pi * Sat(t)));
    private static string Ui(string key) => StrLocalization.Ui("UI.sculpture." + key, key);
    private const string SoulChisel = "sculpture_soul", MasterChisel = "sculpture_master";
    private static readonly string Sounds = Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    private static void Fx(string name, float gain, float pitch = 1) =>
        DanmakuCombatSounds.PlaySound(Path.Combine(Sounds, name + ".wav"), pitch, gain);

    internal DanmakuArenaOpenConfig Opening()
    {
        var students = enemy.CombatState!.Players.Where(p => p.Creature.IsAlive).ToArray();
        return DanmakuArenaOpenConfig.Custom(Frame, layoutOffset: Offset) with
        {
            SoulColor = DanmakuSoulColor.Red,
            // Extreme gives 108 seconds of input, excluding the demonstration and verdict.
            MoveTimeoutSeconds = 150f,
            SoulArrivals = students.Select((p, i) => (p.NetId, At: Seat(i, students.Length))).ToDictionary(t => t.NetId, t => t.At),
            Unfold = Open, Fold = Close, WaitingForPlayers = () => Paused || _beat == Beat.Wait
        };
    }

    private async Task Open(DanmakuArena arena)
    {
        _arena = arena;
        _oldLock = arena.SoulInputLocked;
        Lock(true);
        StrAudio.Preload(Path.Combine(Sounds, SoulChisel + ".wav"));
        StrAudio.Preload(Path.Combine(Sounds, MasterChisel + ".wav"));
        arena.ResetFrameVisualState();
        // Use the ordinary playable green frame and one display-only twin.
        // The twin never owns input, a bullet field or a second set of SOULs.
        _modelFrame = DanmakuArena.CreateFrame();
        _modelFrame.Node.Name = "SculptorModel";
        arena.Node.AddChild(_modelFrame.Node);
        arena.Node.MoveChild(_modelFrame.Node, 0);
        _modelFrame.SetOuterSize(Frame);
        _modelFrame.Node.Position = Other;
        arena.Interior.AddChild(_back);
        arena.Interior.AddChild(_front);
        _back.Draw += DrawWorkshop;
        _front.Draw += DrawTools;
        _artist = SculptorPose.Bind(enemy, arena.Interior);
        arena.Node.PivotOffset = Frame / 2 + Other / 2;
        await Play(Beat.Entry, .42f, () =>
        {
            var u = Ease(_progress);
            arena.Node.Scale = new Vector2(Mathf.Max(.001f, u), Mathf.Max(.001f, u * u));
            arena.Node.Modulate = Fade(Colors.White, Sat(u * 5));
        });
        if (Live) arena.ResetFrameVisualState();
    }

    private void Lock(bool locked)
    {
        _arena.SoulInputLocked = locked;
        _arena.SetSoulsInputEnabled(!locked && !Paused);
    }

    private async Task Play(Beat beat, float seconds, Action? step = null, Func<bool>? finished = null)
    {
        _beat = beat;
        _elapsed = _dt = 0;
        int cursor = -2;
        var drawn = default(StoneCuts);
        while (Live)
        {
            _progress = Sat(_elapsed / seconds);
            step?.Invoke();
            if (_beat != Beat.Exit && (_caps.Count != _dressed || _elapsed == 0)) FitCaps();
            // Up to 578 beveled tiles. Reuse the canvas draw list between
            // cuts, even as the SOUL, countdown and particles keep moving.
            int cell = beat == Beat.Carve && _arena.LocalSoul is { } soul && Present(soul)
                ? CellAt(soul.GetHitbox().GetCenter()) : -1;
            if (beat != Beat.Carve || cell != cursor || drawn != _cuts)
            {
                _back.QueueRedraw();
                cursor = cell;
                drawn = _cuts;
            }
            _front.QueueRedraw();
            if (_progress >= 1 || finished?.Invoke() == true) return;
            do
            {
                _dt = await DanmakuFrameWait.NextClampedDeltaAsync();
                if (!Live) return;
                if (Paused) CancelPointer();
                _artist?.Cover(Paused);
            } while (Paused);
            _elapsed += _dt;
            _clock += _dt;
        }
    }

    private async Task Perform(int tier, int damage)
    {
        if (!Live) return;
        _tier = tier;
        _rules = new SculptureRules(tier, SculptureRules.Pick(tier, previousDesign, DanmakuPatternRandom.Create("sculpture.model")));
        _sync = DanmakuSculptureSync.Begin();
        _class = enemy.CombatState!.Players.Select(_arena.TryGetSoulForPlayer).OfType<DanmakuSoul>().Where(Present).ToArray();
        Field.BeginSimulation(enemy, _arena.LocalSoul);
        var generation = Field.SimulationGeneration;
        Field.BlockSimulation = static () => Paused;
        try
        {
            Lock(true);
            var impact = 0;
            await Play(Beat.Fall, 1.05f, () =>
            {
                float shock = Impact(.48f);
                _arena.ApplyLayoutOffset(Offset + Y * shock);
                _modelFrame!.Node.Position = Other + Y * (Impact(.71f) - shock);
                if (impact < 2 && _elapsed >= .48f + .23f * impact)
                    Fx("heavier_impact", .74f, .9f + .15f * impact++);
            });
            if (!Live) return;
            if (first) await Dress();
            else _dressed = _class.Length;
            if (!Live) return;
            await Teach();
            if (!Live) return;
            await Carve();
            if (!Live) return;
            await Compare();
            if (!Live) return;
            if (_hits == 0) await Celebrate();
            else await Punish(damage);
            Completed = Live;
        }
        finally
        {
            RemoveCaps();
            if (generation == Field.SimulationGeneration) Field.EndSimulation();
        }
    }

    private async Task Dress()
    {
        for (int i = 0; i < _class.Length && Live; i++)
        {
            _student = i;
            var at = Mid + Seat(i, _class.Length);
            var start = _artist?.Feet ?? Rest;
            var end = at + new Vector2(12, 84);
            var puff = false;
            await Play(Beat.Dress, i == 0 ? 1.12f : .76f, () =>
            {
                float u = Ease(_progress / .49f);
                _artist?.Move(Arc(start, end, _progress / .49f, 64), u, .75f,
                    .14f * Mathf.Sin(u * 15) - .22f * Ease((_progress - .43f) * 4), coverSoul: true);
                if (!puff && _progress >= .48f)
                {
                    puff = true;
                    Fx("snd_smallswing", .46f, .9f);
                }
                if (_progress >= .66f && _dressed == i)
                {
                    _dressed++;
                    Fx("snd_bell_bounce_short", .28f, 1.35f + .1f * i);
                }
            });
        }
    }

    private async Task Teach()
    {
        var start = _artist?.Feet ?? Rest;
        var stand = Other + Rest;
        await Play(Beat.Demo, first ? .71f : .38f, () =>
            _artist?.Move(Arc(start, stand, _progress, 98), Ease(_progress), .87f, .10f * Mathf.Sin(_progress * 24)));
        if (!Live) return;
        // Break a rim or hollow with one strike. Walk with the chisel so even
        // the far edge stays within arm's reach. Keep the centre clear at rest.
        var strokes = _rules.Demo.GroupBy(i =>
        {
            var v = CellCenter(i) - Stone;
            return v.Length() < FaceSize.X * .26f ? 8 : Mathf.PosMod(Mathf.FloorToInt((v.Angle() + .39f) * 4 / Mathf.Pi), 8);
        }).OrderBy(g => g.Key).Select(g => g.ToArray()).ToArray();
        Say(Ui("watch"), stand + new Vector2(-60, -348));
        var last = stand;
        for (int j = 0; j < strokes.Length && Live; j++)
        {
            var stroke = strokes[j];
            var average = stroke.Aggregate(Vector2.Zero, (sum, i) => sum + CellCenter(i)) / stroke.Length;
            var at = Other + CellCenter(stroke.MinBy(i => CellCenter(i).DistanceSquaredTo(average)));
            const float size = .64f;
            // Put the body where the actual tip will contact this group of
            // cells. Neither arm is retargeted while the animation is playing.
            var to = at - SculptorPose.Tip * size;
            var speed = first ? 1.15f : 1.48f;
            var step = Mathf.Clamp(last.DistanceTo(to) / 1000, .13f, .34f);
            await Play(Beat.Demo, step, () =>
                _artist?.Move(Arc(last, to, _progress, 14), 1, Mathf.Lerp(j == 0 ? .87f : size, size, Ease(_progress)), 0));
            if (!Live) return;
            _artist?.BeginBlow();
            await Play(Beat.Demo, SculptorPose.Contact / speed, () =>
                _artist?.Swing(SculptorPose.Contact * _progress));
            if (!Live) return;
            foreach (int i in stroke)
            {
                _sample |= StoneCuts.Cell(i);
                Chip(Other + CellCenter(i), i);
            }
            Fx(MasterChisel, .6f, .96f + .04f * (j % 3));
            await FollowThrough(Beat.Demo, speed);
            if (j == 1) Dismiss();
            last = to;
        }
        if (!Live) return;
        Dismiss();
        await Play(Beat.Demo, .47f, () =>
            _artist?.Move(Arc(last, stand, _progress, 40), 1, .64f + .20f * Ease(_progress), 0));
        _sample = _rules.TargetCuts;
    }

    private async Task FollowThrough(Beat beat, float speed)
    {
        await Play(beat, (SculptorPose.Length - SculptorPose.Contact) / speed, () =>
            _artist?.Swing(Mathf.Lerp(SculptorPose.Contact, SculptorPose.Length, _progress)));
        _artist?.EndBlow();
    }

    private async Task Compare()
    {
        _verdict = _rules.Judge(_cuts);
        _score = _verdict.Tenths;
        _hits = SculptureRules.Strikes(_score);
        var starts = _class.Select(s => Present(s) ? s.GetHitbox().GetCenter() : Mid).ToArray();
        var start = _artist?.Feet ?? Rest;
        Fx("snd_petrify", .46f);
        await Play(Beat.Compare, .91f, () =>
        {
            _merge = Ease((_progress - .10f) / .86f);
            _arena.ApplyLayoutOffset(Offset + Vector2.Right * (Gap * .5f * _merge));
            _modelFrame!.Node.Position = Other;
            if (_merge >= .999f) _modelFrame.Node.Hide();
            for (int i = 0; i < _class.Length; i++)
                if (Present(_class[i])) _class[i].SetMovementCenter(Arc(starts[i], Mid + Seat(i, _class.Length), Sat(_progress * 2), 20));
            _artist?.Move(Arc(start, Rest, _progress, 44), 1, .94f, .07f * Mathf.Sin(_progress * 21));
        });
        if (!Live) return;
        Fx("impact", .54f, .75f);
        await Play(Beat.Inspect, 1.04f, () =>
        {
            float tilt = Mathf.Sin(_progress * Mathf.Pi);
            _artist?.Move(Rest - new Vector2(30 * tilt, 0), 1, .94f, -.15f * tilt);
            _artist?.Think(Ease(_progress * 3), tilt);
        });
        if (!Live) return;
        var value = FormattableString.Invariant($"{_score / 10}.{_score % 10}%");
        var speech = Ui("score") + "：\n" + string.Join(Ui("caw"), value.ToCharArray());
        Say(speech, Mid + new Vector2(280, -219));
        var letters = 0;
        await Play(Beat.Speak, 1.86f, () =>
        {
            int n = (int)Mathf.Ceil(Sat(_elapsed / 1.04f) * speech.Length);
            if (n > letters)
            {
                if ((n & 1) == 1) Fx("cue_hit", .16f, 1.5f + .1f * (n % 4));
                letters = n;
            }
            _artist?.Think(Ease((1 - _progress) * 4), 0);
        });
        if (!Live) return;
        if (_hits == 3)
        {
            Say("[jitter]" + Ui("shout") + "[/jitter]", Mid + new Vector2(289, -228));
            SfxCmd.Play("event:/sfx/enemy/enemy_attacks/devoted_sculptor/devoted_sculptor_cast");
            _ = CreatureCmd.TriggerAnim(enemy.Creature, "Cast", 0f);
        }
        if (_hits == 2) Fx("snd_power", .55f, .81f);
        await Play(Beat.React, _hits == 3 ? 1.29f : .77f, () =>
        {
            var nod = _hits == 0 ? Mathf.Pow(Mathf.Sin(Mathf.Tau * _progress), 2) : 0;
            _artist?.Move(Rest + Vector2.Down * (8 * nod), 1, .94f, -.045f * nod);
            _artist?.Think(0, nod);
        });
        Dismiss();
    }

    private void Say(string text, Vector2 at)
    {
        Dismiss();
        var location = _arena.Interior.GetGlobalTransform() * at;
        _speech = NSpeechBubbleVfx.Create(text, DialogueSide.Right, location, 30, VfxColor.Blue);
        if (_speech != null) _front.AddChild(_speech);
    }

    private void Dismiss()
    {
        if (GodotObject.IsInstanceValid(_speech) && !_speech!.IsQueuedForDeletion())
            _ = _speech.AnimOut();
        _speech = null;
    }

    private async Task Close(DanmakuArena arena)
    {
        if (arena != _arena) return;
        await Play(Beat.Exit, .46f, () =>
        {
            var u = 1 - Ease(_progress);
            arena.Node.PivotOffset = Frame / 2;
            arena.Node.Scale = Vector2.One * Mathf.Max(.001f, u);
            arena.Node.Modulate = Fade(Colors.White, u);
            _artist?.Return(Ease(_progress));
        });
        if (DanmakuArenaHost.IsCurrentArena(arena))
        {
            arena.Node.Hide();
            arena.ResetFrameVisualState();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RemoveCaps();
        _artist?.Dispose();
        if (_arena != null && GodotObject.IsInstanceValid(_arena.Node) && DanmakuArenaHost.Arena == _arena)
        {
            _arena.SoulInputLocked = _oldLock;
        }
        foreach (var layer in new CanvasItem?[] { _back, _front, _modelFrame?.Node })
        {
            if (!GodotObject.IsInstanceValid(layer)) continue;
            layer!.Hide();
            layer.QueueFree();
        }
    }
}
