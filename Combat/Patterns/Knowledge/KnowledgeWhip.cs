using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Runs;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly List<DanmakuBullet> _letters = [];
    private readonly List<string[]> _lexicon = [];
    private readonly Vector2[] _coil = new Vector2[181];
    private int _coils;
    private Texture2D? _outline;
    private float _tight, _squeeze, _nextGraze;
    private void WordGraze()
    {
        if (_clock < _nextGraze) return;
        _nextGraze = _clock + .143f;
        Fx("graze", .55f);
    }
    private Vector2 _brain;

    private void Words()
    {
        foreach (var key in new[] { "sacred", "letters", "history", "science", "unknown", "lexeme", "math", "physics" })
            _lexicon.Add(StrLocalization.Ui("UI.knowledge." + key, "∑|Δ|Ω|∫").Split('|'));
        var game = new List<string>();
        if (_me != null)
        {
            var player = _me;
            game.Add($"{player.Creature.CurrentHp}/{player.Creature.MaxHp}");
            game.Add($"{player.Gold} G");
            game.Add($"HP {player.Creature.CurrentHp}");
            game.Add($"×{player.Deck.Cards.Count}");
            game.Add($"ACT {_me.RunState.CurrentActIndex + 1}");
            game.Add($"F {_me.RunState.TotalFloor}");
        }
        game.Add($"HP {_enemy.Creature.CurrentHp}");
        game.Add($"×{_enemy.CombatState!.Players.Count}");
        _lexicon.Add(game.ToArray());
    }
    private string Word(int id)
    {
        var column = _lexicon[id % _lexicon.Count];
        return column[id / _lexicon.Count % column.Length];
    }

    private async Task Whip()
    {
        _ink.ZIndex = -3;
        Words();
        var held = Center;
        _brain = _rig?.Brain ?? held + Down * 286;
        // Keep the lanes centred on the play area. The gel's idle pose
        // varies a few pixels per machine and must never open a wall gap.
        _brain.X = held.X;
        _outline = GD.Load<Texture2D>(DanmakuHeartOutlineBurst.TexturePath);
        Fx("snd_heavyswing", .44f, .76f);
        await Act(KnowledgeRules.Wind, () =>
        {
            _tight = Ease(_t);
            Tie();
        });
        for (int burst = 0; burst < KnowledgeRules.Bursts && Live; burst++)
        {
            var shared = new HashSet<ulong>();
            var kicked = false;
            var next = 0;
            Fx("scratch", .29f, .78f);
            await Act(KnowledgeRules.Cycle, () =>
            {
                var lift = KnowledgeRules.Lift(_elapsed);
                SetCenter(held - Down * lift);
                _squeeze = Sat(lift / 105);
                Tie();
                if (!kicked && _elapsed >= .305f)
                {
                    kicked = true;
                    Fx("impact", .63f, 1.14f);
                    Fx("paper_rise", .38f, .8f);
                }
                while (next < 5 && _elapsed >= .31f + next * .133f)
                {
                    Erupt(burst, next++, shared);
                }
                Ascend();
            });
        }
        if (!Live) return;
        SetCenter(held);
        await Act(.98f, () =>
        {
            _tight = 1 - Ease((_t - .12f) / .82f);
            Ascend();
            Tie();
        });
        _coils = 0;
        _rig?.Unwrap();
        _rig?.Cradle(Center, 1, 1, 0);
        Field.RemoveByTypeId(KnowledgeWord.Kind);
    }

    private void Erupt(int wave, int row, HashSet<ulong> shared)
    {
        // Launch in room space and keep X fixed even when the frame rebounds.
        // The safe lane changes only between volleys, never while a row rises.
        for (int lane = -2; lane <= 2; lane++)
        {
            if (lane == KnowledgeRules.Gap(wave)) continue;
            var number = (wave * 5 + row) * 5 + lane + 2;
            var origin = new Vector2(_brain.X + lane * KnowledgeRules.Spacing, _brain.Y + 5 * Hash(number, 27));
            var size = new Vector2(KnowledgeRules.WordWidth, 24);
            var data = new DanmakuBullet
            {
                TypeId = KnowledgeWord.Kind,
                Position = origin - Corner - size / 2,
                HitboxSize = size,
                VisualSize = size,
                TexturePath = "",
                Velocity = Vector2.Up * (387 + wave * 21 + Hash(lane, 71) * 16),
                Damage = KnowledgeRules.Damage(_damage, wave),
                GrazePoints = .65f,
                SharedHitPlayers = shared,
                Indestructible = true,
                Knowledge = new KnowledgeWord(Word(number), origin, _clock, number, WordGraze)
            };
            if (Field.SpawnAt(data, _enemy, "knowledge.up", (uint)number) is { Consumed: false } bullet)
                _letters.Add(bullet);
        }
    }
    private void Ascend()
    {
        foreach (var b in _letters)
        {
            if (b.Consumed || b.Knowledge is not { } word) continue;
            var p = word.Origin + b.Velocity * (_clock - word.Birth);
            if (p.Y < -28) { b.Consumed = true; continue; }
            b.Position = p - Corner - b.HitboxSize / 2;
            if (word.Node is { } n && GodotObject.IsInstanceValid(n))
            {
                n.Position = b.Position;
                n.Modulate = new Color(1, 1, 1, Sat(p.Y / 130));
            }
        }
    }

    private Vector2 Winding(float u)
    {
        var theta = u * Mathf.Pi * 5;
        var x = Mathf.Cos(theta);
        var r = 223 + 13 * Mathf.Sin(_clock * 5 + u * 12) - _squeeze * 20;
        var wave = Mathf.Sin(_clock * 6 - u * 24) * 17 + Mathf.Sin(_clock * 3.7f + u * 37) * 6;
        // Bend up at both edges of every winding. Save the largest movements
        // for the length crossing the field, so the wrist never flips back.
        var y = 143 - u * 286 - 9 * Mathf.Sin(2 * theta) +
            wave * (1 - .81f * x * x) + Mathf.Sin(_clock * 2 + u * 11) * x * 12;
        return Mid + new Vector2(x * (r + 19 * x * x), y);
    }

    private void Tie()
    {
        var reach = Ease(_tight * 5);
        var from = (_rig?.Shoulder ?? Center + new Vector2(100, -160)) - Corner;
        var lower = (Mid + new Vector2(236, 108)).Lerp(Winding(0), reach);
        // Grow from the resting wrist rather than making it jump back to the shoulder.
        for (int i = 0; i < 20; i++)
            _coil[i] = from.BezierInterpolate(from + new Vector2(280, -65), lower + new Vector2(150, 41), lower, i / 19f);
        _coils = 20;
        var extent = Sat((_tight - .2f) * 1.25f);
        for (int i = 1; i <= 160 * extent; i++) _coil[_coils++] = Winding(i / 160f);
        var tip = _coil[_coils - 1];
        var tangent = (tip - _coil[_coils - Math.Min(5, _coils - 1)]).Normalized();
        _rig?.Wrap(Corner + tip, tangent, reach);
        _rig?.Cradle(Center, 1, 1, 0);
    }

    private void Coil(Node2D art, bool front)
    {
        if (_coils < 2) return;
        // Layer each whole stroke before its highlight. Painting an entire
        // circle per segment in one pass leaves a row of rings at every bend.
        for (int strand = front ? 0 : -1; strand < 5; strand += 2)
        {
            var start = strand < 0 ? 0 : 19 + strand * 32;
            var stop = Math.Min(strand < 0 ? 19 : start + 32, _coils - 1);
            if (start >= stop) break;
            var baseTone = front ? new Color("696667") : new Color("4c484c");
            var high = front ? new Color("827f7e") : new Color("666162");
            var low = front ? new Color("534f52") : new Color("3e393d");
            for (int pass = 0; pass < 5; pass++)
            {
                var color = pass switch { 0 => new Color("332e32"), 1 => baseTone, 2 => low, 3 => high, _ => new Color("575354") };
                var offset = pass switch { 2 => -.31f, 3 => .18f, 4 => .04f, _ => 0 };
                var previous = _coil[start];
                for (int i = start; i <= stop; i++)
                {
                    var d = (_coil[Math.Min(i + 1, _coils - 1)] - _coil[Math.Max(i - 1, 0)]).Normalized();
                    var ripple = Mathf.Sin(i * .27f - _clock * 6.1f);
                    var w = (front ? 24 : 22) + ripple * 3 + _squeeze * 3;
                    var width = pass switch { 0 => w + 2, 1 => w, 2 => w * .24f, 3 => w * .19f, _ => 1.4f };
                    var ridge = pass == 0 || pass == 1 ? 0 : offset + .05f * Mathf.Sin(i * .4f + _clock * 7);
                    var p = _coil[i] + d.Orthogonal() * (ridge * w);
                    if (i > start && p.DistanceSquaredTo(previous) > .001f)
                        art.DrawLine(previous, p, color, width);
                    art.DrawCircle(p, width * .5f, color);
                    previous = p;
                }
            }
        }
        if (front && Soul is { } soul && _outline != null)
        {
            var center = P;
            var d = 48f;
            for (int i = 20; i < _coils; i++)
                if (((i - 20) / 32) % 2 == 0) d = Mathf.Min(d, center.DistanceTo(_coil[i]));
            if (d < 39)
            {
                var size = soul.WholeSpriteTexture?.GetSize() ?? Vector2.One * 32;
                art.DrawTextureRect(_outline, new Rect2(center - size / 2, size), false,
                    new Color(1, .28f, .25f, .89f * (1 - Ease((d - 15) / 24))));
            }
        }
        if (front && _squeeze > 0)
        {
            Light(art, _brain - Corner, 130, A(Jade, .84f * _squeeze));
            for (int i = 0; i < 19; i++)
            {
                var pt = _brain - Corner + Right * (Hash(i, 7) - .5f) * 261 - Down * Hash(i, 18) * 71;
                Line(art, pt, pt - Down * (_squeeze * 54), A(Sea, .64f * _squeeze));
            }
        }
    }
}

internal sealed class KnowledgeWord(string label, Vector2 origin, float birth, int ordinal, Action grazeCue)
{
    internal const string Kind = "knowledge_word";
    internal readonly Vector2 Origin = origin;
    internal readonly Action GrazeCue = grazeCue;
    internal readonly float Birth = birth;
    internal Control? Node;
    internal Control Create(DanmakuBullet data)
    {
        var node = new Control { Name = "Term" + ordinal, Size = data.VisualSize, Position = data.Position, MouseFilter = Control.MouseFilterEnum.Ignore };
        Node = node;
        var c = (ordinal % 4) switch { 0 => new Color("afffc6"), 1 => new Color("fff5c1"), 2 => new Color("b3fff9"), _ => new Color("ffe2eb") };
        node.Draw += () =>
        {
            node.DrawRect(new Rect2(Vector2.Zero, node.Size), new Color("060d10b2"));
            KnowledgeStage.Text(node, node.Size / 2, label, 23, c, node.Size.X - 1, true);
        };
        return node;
    }
}
