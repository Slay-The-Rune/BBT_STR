using BBT_STR.Patches;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Rooms;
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
    private float _progress, _elapsed, _dt, _clock, _merge, _spread, _opacity = 1;
    private StoneCuts _sample, _cuts;
    private bool _disposed, _oldLock;
    private Vector2 _tool, _hand;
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
    private static readonly string Sounds = Path.Combine(Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? "", "audios", "sounds");
    private static void Fx(string name, float gain, float pitch = 1) =>
        DanmakuCombatSounds.PlaySound(Path.Combine(Sounds, name + ".wav"), pitch, gain);

    internal DanmakuArenaOpenConfig Opening()
    {
        var students = enemy.CombatState!.Players.Where(p => p.Creature.IsAlive).ToArray();
        return DanmakuArenaOpenConfig.Custom(Frame, layoutOffset: Offset) with
        {
            SoulColor = DanmakuSoulColor.Red,
            SoulArrivals = students.Select((p, i) => (p.NetId, At: Seat(i, students.Length))).ToDictionary(t => t.NetId, t => t.At),
            Unfold = Open, Fold = Close, WaitingForPlayers = () => Paused || _beat == Beat.Wait
        };
    }

    private async Task Open(DanmakuArena arena)
    {
        _arena = arena;
        _oldLock = arena.SoulInputLocked;
        Lock(true);
        arena.ResetFrameVisualState();
        arena.SetDefaultChromeVisible(false);
        arena.Interior.AddChild(_back);
        arena.Interior.AddChild(_front);
        _back.Draw += DrawWorkshop;
        _front.Draw += DrawTools;
        _artist = SculptorPose.Bind(enemy, arena.Interior);
        await Play(Beat.Entry, .42f, () => _spread = Ease(_progress));
    }

    private void Lock(bool locked)
    {
        _arena.SoulInputLocked = locked;
        _arena.SetSoulsInputEnabled(!locked && !Paused);
    }

    private async Task Play(Beat beat, float seconds, Action? step = null)
    {
        _beat = beat;
        _elapsed = _dt = 0;
        int cursor = -2;
        var drawn = default(StoneCuts);
        while (Live)
        {
            _progress = Sat(_elapsed / seconds);
            step?.Invoke();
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
            if (_progress >= 1) return;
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
        var last = stand;
        for (int j = 0; j < strokes.Length && Live; j++)
        {
            var stroke = strokes[j];
            var average = stroke.Aggregate(Vector2.Zero, (sum, i) => sum + CellCenter(i)) / stroke.Length;
            var at = Other + CellCenter(stroke.MinBy(i => CellCenter(i).DistanceSquaredTo(average)));
            var to = at + new Vector2(115, 119);
            var cut = false;
            await Play(Beat.Demo, first ? .44f : .31f, () =>
            {
                var u = Sat(_progress / .65f);
                var feet = Arc(last, to, u, 22);
                _tool = feet - new Vector2(115, 119);
                _artist?.Move(feet, 1, .66f, -.10f * Mathf.Sin(Mathf.Pi * u));
                _artist?.Aim(_tool, Ease((_progress - .29f) * 3) * Ease((1 - _progress) * 5), u);
                if (cut || _progress < .65f) return;
                cut = true;
                foreach (int i in stroke)
                {
                    _sample |= StoneCuts.Cell(i);
                    Chip(Other + CellCenter(i), i);
                }
                Fx("cue_hit", .39f, 1.32f + .12f * (j % 3));
            });
            last = to;
        }
        if (!Live) return;
        _tool = default;
        await Play(Beat.Demo, .47f, () =>
            _artist?.Move(Arc(last, stand, _progress, 55), 1, .66f + .18f * Ease(_progress), 0));
        _sample = _rules.TargetCuts;
    }

    private async Task Compare()
    {
        _score = _rules.Score(_cuts);
        _hits = SculptureRules.Strikes(_score);
        var starts = _class.Select(s => Present(s) ? s.GetHitbox().GetCenter() : Mid).ToArray();
        var start = _artist?.Feet ?? Rest;
        Fx("snd_petrify", .46f);
        await Play(Beat.Compare, .91f, () =>
        {
            _merge = Ease((_progress - .10f) / .86f);
            _arena.ApplyLayoutOffset(Offset + Vector2.Right * (Gap * .5f * _merge));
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
        var speech = Ui("score") + "：" + string.Join(Ui("caw"), value.ToCharArray());
        var letters = 0;
        await Play(Beat.Speak, 1.86f, () =>
        {
            int n = (int)Mathf.Ceil(Sat(_elapsed / 1.04f) * speech.Length);
            if (n > letters)
            {
                if ((n & 1) == 1) Fx("cue_hit", .16f, 1.5f + .1f * (n % 4));
                letters = n;
            }
            _line = speech[..letters];
            _artist?.Think(Ease((1 - _progress) * 4), 0);
        });
        if (!Live) return;
        if (_hits == 3)
        {
            _line = Ui("shout");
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
        _line = "";
    }

    private async Task Close(DanmakuArena arena)
    {
        if (arena != _arena) return;
        await Play(Beat.Exit, .46f, () =>
        {
            _spread = _opacity = 1 - Ease(_progress);
            _artist?.Return(Ease(_progress));
        });
        if (DanmakuArenaHost.IsCurrentArena(arena)) arena.Node.Hide();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _artist?.Dispose();
        if (_arena != null && GodotObject.IsInstanceValid(_arena.Node) && DanmakuArenaHost.Arena == _arena)
        {
            _arena.SoulInputLocked = _oldLock;
            _arena.SetDefaultChromeVisible(true);
        }
        foreach (var layer in new[] { _back, _front })
        {
            if (!GodotObject.IsInstanceValid(layer)) continue;
            layer.Hide();
            layer.QueueFree();
        }
    }
}
